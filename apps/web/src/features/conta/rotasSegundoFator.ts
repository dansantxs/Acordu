import { api } from '@/shared/api/cliente'
import type { components } from '@/shared/api/interno'

/**
 * Segundo fator da conta (F20g; contrato §2, `/auth/conta/segundo-fator/*`; ADR 0021). As mesmas rotas para a equipe e
 * para o contato do portal (D13 do F20). A chave e os códigos de recuperação chegam uma vez e ficam só na memória da
 * tela: nunca em cache, armazenamento, endereço nem log.
 */
export type AtivacaoSegundoFator = components['schemas']['AtivacaoSegundoFatorDto']

/** Pede a chave do aplicativo; o segundo fator ainda não liga (F20-42). */
export async function pedirAtivacao(senha: string): Promise<AtivacaoSegundoFator> {
    return (await api.POST('/api/v1/auth/conta/segundo-fator/ativacao', { body: { senha } })).data!
}

/** Liga com o código do aplicativo e devolve os códigos de recuperação (F20-43). */
export async function confirmarAtivacao(codigo: string): Promise<string[]> {
    return (await api.POST('/api/v1/auth/conta/segundo-fator/confirmacao', { body: { codigo } })).data!
        .codigosRecuperacao
}

/** Códigos de recuperação novos; os anteriores deixam de valer (F20-53). */
export async function gerarCodigos(senha: string, codigo: string): Promise<string[]> {
    return (await api.POST('/api/v1/auth/conta/segundo-fator/codigos', { body: { senha, codigo } })).data!
        .codigosRecuperacao
}

/** Desliga: a próxima entrada é só com a senha (F20-54). */
export async function desligarSegundoFator(senha: string, codigo: string): Promise<void> {
    await api.POST('/api/v1/auth/conta/segundo-fator/desligamento', { body: { senha, codigo } })
}

/** A chave em grupos de quatro, para ler e digitar. */
export function emGrupos(chave: string): string {
    return chave.match(/.{1,4}/g)?.join(' ') ?? ''
}

/** O `.txt` dos códigos: sem a chave, a senha, o e-mail nem o nome do fornecedor. */
export function textoDosCodigos(codigos: string[]): string {
    return [
        'Códigos de recuperação do Acordu',
        '',
        ...codigos,
        '',
        'Cada código vale uma vez, no lugar do código do aplicativo autenticador.',
        'Gerar códigos novos ou desligar o segundo fator invalida estes.',
        '',
    ].join('\r\n')
}

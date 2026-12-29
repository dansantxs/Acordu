import { ehFalhaDeRede, mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { ARQUIVO_GRANDE, ErroDoArquivo, type Previa, type Resultado, type TipoImportacao } from './consultas'

const numero = (n: number) => n.toLocaleString('pt-BR')

/** "1 cliente", "1.000 contatos". */
export const quantos = (n: number, singular: string, plural: string) => `${numero(n)} ${n === 1 ? singular : plural}`

export const quantosDoTipo = (tipo: TipoImportacao, n: number) =>
    tipo === 'clientes' ? quantos(n, 'cliente', 'clientes') : quantos(n, 'contato', 'contatos')

/** Os totais do arquivo numa frase, a mesma que o leitor de tela ouve (F21-67). */
export function resumoDaPrevia(tipo: TipoImportacao, p: Previa): string {
    return `${quantos(p.linhasDoArquivo, 'linha', 'linhas')} no arquivo: ${quantosDoTipo(tipo, p.novas)} ${
        p.novas === 1 ? 'novo' : 'novos'
    }, ${quantos(p.jaExistem, 'já existe', 'já existem')} e ${numero(p.comErro)} com erro.`
}

export function resumoDoResultado(tipo: TipoImportacao, r: Resultado): string {
    return `${quantosDoTipo(tipo, r.gravadas)} ${r.gravadas === 1 ? 'importado' : 'importados'}, ${quantos(
        r.puladas,
        'já existia',
        'já existiam',
    )} e ${quantos(r.recusadas, 'linha recusada', 'linhas recusadas')}.`
}

/** Por que não dá para confirmar uma prévia sem linha nova (F21-63). */
export function motivoSemNovas(tipo: TipoImportacao, p: Previa): string {
    if (p.jaExistem + p.comErro === 1)
        return p.comErro === 1
            ? 'Não há nada para importar: a única linha do arquivo tem erro. Corrija a linha e envie o arquivo de novo.'
            : `Não há nada para importar: ${
                  tipo === 'clientes'
                      ? 'o cliente do arquivo já está cadastrado'
                      : 'o contato do arquivo já está cadastrado no cliente'
              }.`
    const existem = tipo === 'clientes' ? 'já estão cadastrados' : 'já estão cadastrados nos clientes'
    const porque =
        p.comErro === 0
            ? `todos os ${tipo} do arquivo ${existem}`
            : p.jaExistem === 0
              ? 'todas as linhas têm erro'
              : `as linhas ou têm erro ou são de ${tipo} que ${existem}`
    const saida = p.comErro === 0 ? '' : ' Corrija as linhas com erro e envie o arquivo de novo.'
    return `Não há nada para importar: ${porque}.${saida}`
}

/** A mensagem da API para o arquivo (`errors.arquivo`) ou a geral. */
function mensagem(erro: unknown): string {
    if (erro instanceof ErroDoArquivo) return erro.message
    if (erro instanceof ErroApi) {
        const doCampo = erro.doCampo('arquivo') ?? Object.values(erro.campos)[0]?.[0]
        if (doCampo) return doCampo
        // A borda também pode recusar pelo tamanho, sem o texto da API.
        if (erro.status === 413) return erro.detalhe ?? ARQUIVO_GRANDE
        if (erro.status === 401) return SESSAO_ACABOU
        if (erro.tipo === 'empresa-trocada') return EMPRESA_MUDOU
    }
    return mensagemDeErro(erro) ?? 'Não deu para concluir. Tente de novo.'
}

/** O `401` sai antes de a API ler o arquivo (convenções §4), então nada foi gravado. */
export const SESSAO_ACABOU = 'Sua sessão acabou e nada foi importado. Entre de novo e escolha o arquivo outra vez.'

/** O arquivo não saiu, ou o `401` da empresa anterior veio antes de a ação rodar: nada foi gravado em nenhuma das duas. */
const EMPRESA_MUDOU = 'A empresa ativa mudou antes do envio, e nada foi importado.'

export const mensagemDaPrevia = mensagem

/** Falha de passagem: o mesmo arquivo pode dar certo de novo. A recusa do arquivo, não. */
export const daParaRepetir = (erro: unknown) =>
    ehFalhaDeRede(erro) || (erro instanceof ErroApi && (erro.status >= 500 || erro.status === 429))

/**
 * Sem a resposta da confirmação não se sabe se ela gravou: dizer "não deu" faria a pessoa cadastrar tudo à mão ou achar
 * que se perdeu. Confirmar de novo é seguro, porque a API confere outra vez e pula quem já entrou (F21-40).
 */
export function mensagemDaConfirmacao(erro: unknown): string {
    if (ehFalhaDeRede(erro) || (erro instanceof ErroApi && erro.status >= 500))
        return 'A resposta não chegou, e não dá para saber se a importação terminou. Importe o mesmo arquivo de novo: o que já entrou é pulado, sem repetir.'
    return mensagem(erro)
}

/** O fim de uma importação que começou em outra empresa: diz qual, e não leva o arquivo nem nomes dela. */
export const terminouEmOutraEmpresa = (empresa: string, tipo: TipoImportacao, r: Resultado) =>
    `Importação na empresa ${empresa} terminada: ${resumoDoResultado(tipo, r)}`

export const falhouEmOutraEmpresa = (empresa: string, erro: unknown) =>
    `Importação na empresa ${empresa}: ${mensagemDaConfirmacao(erro)} Volte para essa empresa antes de tentar de novo.`

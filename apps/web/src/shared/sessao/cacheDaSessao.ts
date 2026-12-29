import type { QueryClient } from '@tanstack/react-query'
import { avisar, fecharAvisos } from '../avisos/avisos'
import { consultaPerfil, type Perfil } from './perfil'
import { assinar, estadoSessao, identidadeDoToken, tokenAtual } from './sessao'

/**
 * Outra empresa, outro usuário ou fim de uma sessão que existia (nesta aba ou em outra): nada do cache vale mais, e as
 * guardas das rotas decidem de novo para onde ir. Renovação comum e a primeira carga (com ou sem sessão) não mexem em
 * nada: limpar ali derrubaria as consultas que as telas públicas já fizeram (#222).
 *
 * Os avisos na tela falam da sessão anterior, e o "Desfazer" deles iria com a nova: saem também (#403). A tela recomeça
 * nas guardas do app e do portal (`useEhDaSessao`).
 */
export function limparCacheAoTrocarSessao(
    consultas: QueryClient,
    invalidarRotas: () => Promise<unknown> | void,
): () => void {
    let ultima = identidadeDoToken(tokenAtual())
    return assinar(() => {
        const { motivo, deOutraAba } = estadoSessao()
        const atual = identidadeDoToken(tokenAtual())
        const anterior = ultima
        // Depois do fim da sessão, a referência continua a de quem saiu: outra pessoa pode entrar em seguida.
        ultima = atual ?? anterior
        if (motivo !== 'troca' && motivo !== 'encerramento') return
        const mudou = anterior !== null && atual !== null && atual !== anterior
        if (mudou || motivo === 'encerramento') fecharAvisos()
        consultas.clear()
        void Promise.resolve(invalidarRotas()).then(() => {
            if (mudou && deOutraAba) avisarTroca(consultas, anterior, atual)
        })
    })
}

/** Quem estava nesta aba não viu a troca: sem o aviso, o que foi digitado teria sumido sem explicação. */
function avisarTroca(consultas: QueryClient, anterior: string, atual: string): void {
    const perfil = consultas.getQueryData<Perfil>(consultaPerfil.queryKey)
    // Outra troca (ou a saída) chegou enquanto o perfil carregava: o aviso é o dela.
    if (!perfil || identidadeDoToken(tokenAtual()) !== atual) return
    const mesmaPessoa = anterior.split('|')[0] === atual.split('|')[0]
    avisar(
        mesmaPessoa
            ? `Você passou para a empresa ${perfil.tenant.nome} em outra aba. O que não foi salvo nesta se perdeu.`
            : 'Outra conta entrou em outra aba. O que não foi salvo nesta se perdeu.',
        // A pessoa está na outra aba agora: o aviso espera por ela.
        { ateFechar: true },
    )
}

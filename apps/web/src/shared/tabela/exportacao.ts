import { useMutation } from '@tanstack/react-query'
import { ErroApi } from '../api/problema'
import { avisarErro, avisarFalha } from '../avisos/avisos'
import { hojeNoFuso } from '../format/datas'

/**
 * "Exportar CSV" das listagens (design do F19, §1.2 "Exportar no front"; convenções §4, "baixar arquivo gerado pela
 * API"). A rota `.csv` da listagem recebe os mesmos filtros e a ordem da tela e as colunas da escolha da pessoa; o
 * arquivo inteiro chega como `blob` antes de baixar, então erro de rede ou da API não deixa arquivo parcial (F19-37).
 */

/** Mesma regra do `Content-Disposition` da API (F19-33): `clientes-2026-12-17.csv`, com a data no fuso da empresa. */
export function nomeDoCsv(listagem: string, fuso: string, agora = new Date()): string {
    return `${listagem}-${hojeNoFuso(fuso, agora)}.csv`
}

/** Baixa o arquivo por um `<a download>` temporário, revogando a URL depois. */
export function baixarArquivo(arquivo: Blob, nome: string): void {
    const url = URL.createObjectURL(arquivo)
    const link = document.createElement('a')
    link.href = url
    link.download = nome
    link.hidden = true
    document.body.append(link)
    try {
        link.click()
    } finally {
        link.remove()
        // O Firefox e o Safari ainda leem a URL logo depois do clique: revoga um pouco depois.
        setTimeout(() => URL.revokeObjectURL(url), 1_000)
    }
}

/**
 * Exportação de uma listagem: `buscar` pede o `blob` à rota `.csv`. A lista acima do limite (`422`, F19-35) e os demais
 * erros aparecem pelo `avisarErro`, com a mensagem da API. O `400` num dos `camposDoFiltro` da tela (o período da
 * auditoria com `de` depois de `até`, F19-64) avisa a mensagem desse campo; o de outro campo (`coluna`, `ordem`), que
 * a pessoa não escolheu, fica no aviso genérico. A sessão encerrada no meio (refresh recusado, `401`) não avisa nada:
 * o cliente HTTP encerra a sessão e o app vai ao login, como nas demais telas (F19-48).
 */
export function useExportacao(
    listagem: string,
    fuso: string,
    buscar: () => Promise<Blob>,
    camposDoFiltro: readonly string[] = [],
) {
    const exportacao = useMutation({
        mutationFn: async () => baixarArquivo(await buscar(), nomeDoCsv(listagem, fuso)),
        onError: (erro) => {
            if (erro instanceof ErroApi && erro.status === 401) return
            const doFiltro =
                erro instanceof ErroApi ? camposDoFiltro.map((campo) => erro.doCampo(campo)).find(Boolean) : undefined
            if (doFiltro) avisarFalha(doFiltro)
            else avisarErro(erro)
        },
    })
    return { aoExportar: () => exportacao.mutate(), exportando: exportacao.isPending }
}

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

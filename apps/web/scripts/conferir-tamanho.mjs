// Confere o tamanho do app depois do build (RNF-DES-04; F19, D8 do design; ADR 0019, item 6; convenções §4, "Tamanho
// do app"). Lê o manifesto do Vite (`dist/.vite/manifest.json`) e:
// - mede em gzip (zlib do Node, nível 6) o arquivo de entrada e os arquivos de nome fixo do agrupamento do build
//   (`tabela` e `graficos`), escreve os números no console e no resumo do job (GITHUB_STEP_SUMMARY), e falha se a
//   entrada passar do teto de `tamanho.json` (F19-95, F19-99);
// - pelo grafo de importação, falha se a entrada (o que toda tela baixa), o portal, a área de operação ou as rotas
//   Hoje e Tarefas alcançarem a tabela ou os gráficos, ou se uma listagem alcançar os gráficos (listas em
//   `tamanho.json`). A entrada vale pelas importações estáticas; as rotas, pelas estáticas e pelas sob demanda (o que
//   a tela pode baixar), sem seguir as rotas que a entrada importa sob demanda;
// - falha se a tabela ou os gráficos saírem em mais de um arquivo, ou se uma tela de `comTabela` ou `comGraficos`
//   (as listagens e a importação; o Panorama e a página do contrato) não alcançar o seu (F19-97, no conjunto no F19n).
// Uso: `node scripts/conferir-tamanho.mjs [pasta] [tamanho.json]` (padrão `dist` e `tamanho.json` de apps/web).
import { appendFileSync, existsSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { gzipSync } from 'node:zlib'

const web = fileURLToPath(new URL('..', import.meta.url))
const dist = resolve(web, process.argv[2] ?? 'dist')
const limites = JSON.parse(readFileSync(resolve(web, process.argv[3] ?? 'tamanho.json'), 'utf8'))
const arquivoManifesto = resolve(dist, '.vite', 'manifest.json')

const erros = []
const falhar = () => {
    for (const erro of new Set(erros)) console.error(`::error::Tamanho do app: ${erro}`)
    process.exit(1)
}

if (!existsSync(arquivoManifesto)) {
    erros.push(`sem ${arquivoManifesto}: rode o pnpm build antes (o vite.config.ts liga o build.manifest)`)
    falhar()
}
const manifesto = JSON.parse(readFileSync(arquivoManifesto, 'utf8'))
const chaves = Object.keys(manifesto)

const kb = (bytes) => bytes / 1000
const formatar = (valor) => valor.toFixed(2).replace('.', ',')
function medir(arquivos) {
    let bruto = 0
    let gzip = 0
    for (const arquivo of arquivos) {
        const conteudo = readFileSync(resolve(dist, arquivo))
        bruto += conteudo.length
        gzip += gzipSync(conteudo, { level: 6 }).length
    }
    return { bruto: kb(bruto), gzip: kb(gzip) }
}

// Tamanhos (F19-95, F19-99).
const entradas = chaves.filter((c) => manifesto[c].isEntry)
if (entradas.length !== 1) {
    erros.push(`o manifesto tem ${entradas.length} entradas, e a conferência espera uma (index.html)`)
    falhar()
}
const entrada = entradas[0]
const linhas = []
const medidaEntrada = medir([manifesto[entrada].file])
const { base, teto } = limites.entrada
linhas.push({
    nome: `entrada (${manifesto[entrada].file})`,
    ...medidaEntrada,
    obs: `base ${formatar(base)}, teto ${formatar(teto)} (${formatar(medidaEntrada.gzip - base)} sobre a base)`,
})
if (medidaEntrada.gzip > teto)
    erros.push(
        `a entrada tem ${formatar(medidaEntrada.gzip)} kB gzip, acima do teto de ${formatar(teto)} kB do tamanho.json ` +
            `(base ${formatar(base)}). Leve o código novo para a tela que o usa (lazy) ou, se for decisão, suba o teto no PR, com motivo`,
    )

const porNome = (nome) => chaves.filter((c) => manifesto[c].name === nome && !manifesto[c].isEntry)
for (const nome of limites.arquivos) {
    const doNome = porNome(nome)
    if (doNome.length === 0) linhas.push({ nome, obs: 'não está no build (nenhuma tela o usa ainda)' })
    else
        linhas.push({
            nome: `${nome} (${doNome.map((c) => manifesto[c].file).join(', ')})`,
            ...medir(doNome.map((c) => manifesto[c].file)),
        })
}

// Grafo de importação (F19-96 a F19-98, conferidos no conjunto no F19n).
const semQuery = (c) => (manifesto[c].src ?? c).split('?')[0]
const daOrigem = (origem) =>
    origem === 'index.html'
        ? [entrada]
        : chaves.filter((c) => {
              const src = semQuery(c)
              return origem.endsWith('/') ? src.startsWith(origem) : src === origem
          })

function caminhoAte(origem, alvos) {
    const inicio = daOrigem(origem)
    if (inicio.length === 0) {
        erros.push(`${origem} (tamanho.json) não está no manifesto: o arquivo mudou de nome? Atualize a lista`)
        return []
    }
    const achados = []
    const anterior = new Map(inicio.map((c) => [c, null]))
    const fila = [...inicio]
    while (fila.length > 0) {
        const atual = fila.shift()
        const parte = manifesto[atual]
        if (alvos.includes(atual)) {
            const caminho = []
            for (let c = atual; c !== null; c = anterior.get(c)) caminho.unshift(manifesto[c].src ?? manifesto[c].file)
            achados.push(caminho.join(' → '))
            continue
        }
        // A entrada vale pelo que baixa ao abrir: as importações sob demanda dela são as rotas.
        const proximos = [...(parte.imports ?? []), ...(parte.isEntry ? [] : (parte.dynamicImports ?? []))]
        for (const p of proximos)
            if (manifesto[p] && !anterior.has(p)) {
                anterior.set(p, atual)
                fila.push(p)
            }
    }
    return achados
}

const regras = [
    { origens: limites.semTabelaNemGraficos, nomes: ['tabela', 'graficos'] },
    { origens: limites.semGraficos, nomes: ['graficos'] },
]
for (const { origens, nomes } of regras)
    for (const origem of origens)
        for (const nome of nomes)
            for (const caminho of caminhoAte(origem, porNome(nome)))
                erros.push(`${origem} alcança o arquivo ${nome}, que só a tela que o usa pode baixar: ${caminho}`)

// Tudo no lugar (F19-97, conferido no conjunto no F19n): a tabela e os gráficos são um arquivo só cada um, que toda
// tela que os usa baixa (o mesmo arquivo serve às seis listagens), e as telas de `comTabela` e `comGraficos` alcançam
// o deles (uma listagem que parasse de usar a `Tabela`, ou uma tabela partida em dois, não passaria calada).
for (const nome of limites.arquivos) {
    const partes = porNome(nome)
    if (partes.length > 1)
        erros.push(
            `o arquivo ${nome} saiu em ${partes.length} partes (${partes.map((c) => manifesto[c].file).join(', ')}); ` +
                'as telas que o usam baixariam mais de um. Confira o agrupamento do vite.config.ts',
        )
}
for (const [chave, nome] of [
    ['comTabela', 'tabela'],
    ['comGraficos', 'graficos'],
])
    for (const origem of limites[chave] ?? [])
        if (daOrigem(origem).length > 0 && caminhoAte(origem, porNome(nome)).length === 0)
            erros.push(`${origem} (${chave} do tamanho.json) não alcança o arquivo ${nome}: a tela deixou de usá-lo?`)

// Registro (console e resumo do job).
const celula = (v) => (v === undefined ? '—' : `${formatar(v)} kB`)
console.log('Tamanho do app (gzip do zlib, nível 6):')
for (const l of linhas) {
    const medida = l.gzip === undefined ? [] : [`${celula(l.bruto)}, ${celula(l.gzip)} gzip`]
    console.log(`  ${l.nome}: ${[...medida, ...(l.obs ? [l.obs] : [])].join('; ')}`)
}
if (process.env.GITHUB_STEP_SUMMARY)
    appendFileSync(
        process.env.GITHUB_STEP_SUMMARY,
        [
            '### Tamanho do app',
            '',
            '| Arquivo | Tamanho | Gzip | Observação |',
            '|---|---|---|---|',
            ...linhas.map((l) => `| ${l.nome} | ${celula(l.bruto)} | ${celula(l.gzip)} | ${l.obs ?? ''} |`),
            '',
            erros.length === 0
                ? 'Dentro do teto, e nenhuma tela alcança o que não deve.'
                : `**${new Set(erros).size} problema(s)**: veja o log.`,
            '',
        ].join('\n'),
    )

if (erros.length > 0) falhar()
console.log('Tamanho ok: a entrada está dentro do teto, e nenhuma tela alcança a tabela ou os gráficos sem usá-los.')

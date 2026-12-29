// @vitest-environment node
// Testes do conferir-tamanho.mjs (F19-95, F19-99; D8 do design do F19): um build de mentira (manifesto do Vite e os
// arquivos) com a entrada dentro do teto passa e registra os tamanhos; entrada acima do teto, ou a entrada, o portal ou
// uma listagem alcançando o que não deve, falham e dizem o quê. O último confere o teto gravado no tamanho.json.
import { randomBytes } from 'node:crypto'
import { execFileSync } from 'node:child_process'
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterEach, describe, expect, it } from 'vitest'

const web = fileURLToPath(new URL('..', import.meta.url))
const script = join(web, 'scripts', 'conferir-tamanho.mjs')

const LIMITES = {
    entrada: { base: 1, teto: 6, data: '2026-12-18', motivo: 'teste' },
    arquivos: ['tabela', 'graficos'],
    semTabelaNemGraficos: ['index.html', 'src/routes/portal/', 'src/routes/_app/index.tsx'],
    semGraficos: ['src/routes/_app/clientes/index.tsx'],
}
/** Com as telas que usam a tabela e os gráficos (F19n). */
const COM_AS_TELAS = {
    ...LIMITES,
    comTabela: ['src/routes/_app/clientes/index.tsx'],
    comGraficos: ['src/routes/_app/panorama.tsx'],
}

// Manifesto como o do Vite: rotas sob demanda a partir da entrada, que importam peças comuns e a própria entrada.
function manifestoBase() {
    return {
        'index.html': {
            file: 'assets/index-a.js',
            name: 'index',
            src: 'index.html',
            isEntry: true,
            imports: ['_comum-a.js'],
            dynamicImports: [
                'src/routes/portal/_contato.tsx?tsr-split=component',
                'src/routes/_app/index.tsx?tsr-split=component',
                'src/routes/_app/clientes/index.tsx?tsr-split=component',
                'src/routes/_app/panorama.tsx?tsr-split=component',
            ],
        },
        '_comum-a.js': { file: 'assets/comum-a.js', name: 'comum' },
        '_tabela-a.js': { file: 'assets/tabela-a.js', name: 'tabela', imports: ['index.html'] },
        '_graficos-a.js': { file: 'assets/graficos-a.js', name: 'graficos', imports: ['index.html'] },
        'src/routes/portal/_contato.tsx?tsr-split=component': {
            file: 'assets/_contato-a.js',
            src: 'src/routes/portal/_contato.tsx?tsr-split=component',
            isDynamicEntry: true,
            imports: ['index.html', '_comum-a.js'],
        },
        'src/routes/_app/index.tsx?tsr-split=component': {
            file: 'assets/_app-a.js',
            src: 'src/routes/_app/index.tsx?tsr-split=component',
            isDynamicEntry: true,
            imports: ['index.html'],
        },
        'src/routes/_app/clientes/index.tsx?tsr-split=component': {
            file: 'assets/clientes-a.js',
            src: 'src/routes/_app/clientes/index.tsx?tsr-split=component',
            isDynamicEntry: true,
            imports: ['index.html', '_tabela-a.js'],
        },
        'src/routes/_app/panorama.tsx?tsr-split=component': {
            file: 'assets/panorama-a.js',
            src: 'src/routes/_app/panorama.tsx?tsr-split=component',
            isDynamicEntry: true,
            imports: ['index.html', '_graficos-a.js'],
        },
    }
}

let pasta
function conferir({ manifesto = manifestoBase(), limites = LIMITES, entrada = 2000, ambiente = {} } = {}) {
    pasta = mkdtempSync(join(tmpdir(), 'conferir-tamanho-'))
    mkdirSync(join(pasta, 'dist', '.vite'), { recursive: true })
    mkdirSync(join(pasta, 'dist', 'assets'))
    writeFileSync(join(pasta, 'dist', '.vite', 'manifest.json'), JSON.stringify(manifesto))
    // Bytes aleatórios não comprimem: o gzip fica um pouco acima do tamanho, o que deixa o teto previsível.
    for (const parte of Object.values(manifesto))
        writeFileSync(join(pasta, 'dist', parte.file), parte.isEntry ? randomBytes(entrada) : 'export const x = 1')
    writeFileSync(join(pasta, 'tamanho.json'), JSON.stringify(limites))
    try {
        const texto = execFileSync('node', [script, join(pasta, 'dist'), join(pasta, 'tamanho.json')], {
            encoding: 'utf8',
            stdio: 'pipe',
            env: { ...process.env, GITHUB_STEP_SUMMARY: '', ...ambiente },
        })
        return { saida: 0, texto }
    } catch (e) {
        return { saida: e.status, texto: `${e.stdout}${e.stderr}` }
    }
}

afterEach(() => {
    if (pasta) rmSync(pasta, { recursive: true, force: true })
    pasta = undefined
})

describe('conferir-tamanho', () => {
    it('ConferirTamanho_EntradaDentroDoTeto_PassaERegistraEntradaTabelaEGraficos', () => {
        const { saida, texto } = conferir()
        expect(texto).toMatch(/entrada \(assets\/index-a\.js\): 2,00 kB, 2,\d\d kB gzip; base 1,00, teto 6,00/)
        expect(texto).toMatch(/tabela \(assets\/tabela-a\.js\): 0,02 kB, 0,\d\d kB gzip/)
        expect(texto).toMatch(/graficos \(assets\/graficos-a\.js\): 0,02 kB, 0,\d\d kB gzip/)
        expect(texto).toContain('Tamanho ok')
        expect(saida).toBe(0)
    })

    it('ConferirTamanho_EntradaAcimaDoTeto_FalhaComOTamanhoEOTeto', () => {
        const { saida, texto } = conferir({ entrada: 7000 })
        expect(saida).toBe(1)
        expect(texto).toMatch(/::error::Tamanho do app: a entrada tem 7,\d\d kB gzip, acima do teto de 6,00 kB/)
    })

    it('ConferirTamanho_ResumoDoJob_RecebeATabelaDosTamanhos', () => {
        const resumo = join(tmpdir(), `resumo-tamanho-${process.pid}.md`)
        writeFileSync(resumo, '')
        try {
            const { saida } = conferir({ ambiente: { GITHUB_STEP_SUMMARY: resumo } })
            expect(saida).toBe(0)
            const md = readFileSync(resumo, 'utf8')
            expect(md).toContain('### Tamanho do app')
            expect(md).toMatch(/\| entrada \(assets\/index-a\.js\) \| 2,00 kB \| 2,\d\d kB \|/)
            expect(md).toMatch(/\| tabela \(assets\/tabela-a\.js\) \|/)
            expect(md).toMatch(/\| graficos \(assets\/graficos-a\.js\) \|/)
        } finally {
            rmSync(resumo, { force: true })
        }
    })

    it('ConferirTamanho_TabelaEGraficosAindaForaDoBuild_PassaEDizQueNenhumaTelaUsa', () => {
        const manifesto = manifestoBase()
        delete manifesto['_tabela-a.js']
        delete manifesto['_graficos-a.js']
        manifesto['src/routes/_app/clientes/index.tsx?tsr-split=component'].imports = ['index.html']
        manifesto['src/routes/_app/panorama.tsx?tsr-split=component'].imports = ['index.html']
        const { saida, texto } = conferir({ manifesto })
        expect(texto).toContain('tabela: não está no build (nenhuma tela o usa ainda)')
        expect(saida).toBe(0)
    })

    it('ConferirTamanho_EntradaImportaATabelaSemLazy_Falha', () => {
        const manifesto = manifestoBase()
        manifesto['index.html'].imports.push('_tabela-a.js')
        const { saida, texto } = conferir({ manifesto })
        expect(saida).toBe(1)
        expect(texto).toContain('index.html alcança o arquivo tabela')
    })

    it('ConferirTamanho_PortalAlcancaOsGraficos_FalhaComOCaminho', () => {
        const manifesto = manifestoBase()
        manifesto['src/routes/portal/_contato.tsx?tsr-split=component'].dynamicImports = ['_graficos-a.js']
        const { saida, texto } = conferir({ manifesto })
        expect(saida).toBe(1)
        expect(texto).toContain(
            'src/routes/portal/ alcança o arquivo graficos, que só a tela que o usa pode baixar: ' +
                'src/routes/portal/_contato.tsx?tsr-split=component → assets/graficos-a.js',
        )
    })

    it('ConferirTamanho_ListagemAlcancaOsGraficos_Falha', () => {
        const manifesto = manifestoBase()
        manifesto['src/routes/_app/clientes/index.tsx?tsr-split=component'].imports.push('_graficos-a.js')
        const { saida, texto } = conferir({ manifesto })
        expect(saida).toBe(1)
        expect(texto).toContain('src/routes/_app/clientes/index.tsx alcança o arquivo graficos')
    })

    it('ConferirTamanho_RotaDasListasSumiuDoManifesto_FalhaPedindoParaAtualizar', () => {
        const { saida, texto } = conferir({ limites: { ...LIMITES, semGraficos: ['src/routes/_app/sumiu.tsx'] } })
        expect(saida).toBe(1)
        expect(texto).toContain('src/routes/_app/sumiu.tsx (tamanho.json) não está no manifesto')
    })

    it('ConferirTamanho_SemManifesto_FalhaPedindoOBuild', () => {
        pasta = mkdtempSync(join(tmpdir(), 'conferir-tamanho-'))
        writeFileSync(join(pasta, 'tamanho.json'), JSON.stringify(LIMITES))
        let saida = 0
        let texto = ''
        try {
            execFileSync('node', [script, join(pasta, 'dist'), join(pasta, 'tamanho.json')], { stdio: 'pipe' })
        } catch (e) {
            saida = e.status
            texto = `${e.stderr}`
        }
        expect(saida).toBe(1)
        expect(texto).toContain('rode o pnpm build antes')
    })

    it('ConferirTamanho_TelasQueUsamATabelaEOsGraficosNumArquivoSoCada_Passa', () => {
        const { saida, texto } = conferir({ limites: COM_AS_TELAS })
        expect(texto).toContain('Tamanho ok')
        expect(saida).toBe(0)
    })

    // F19-97 (no conjunto, F19n): a tabela é um arquivo só, que serve a todas as listagens.
    it('ConferirTamanho_TabelaEmDoisArquivos_FalhaDizendoQueAsTelasBaixariamMaisDeUm', () => {
        const manifesto = manifestoBase()
        manifesto['_tabela-b.js'] = { file: 'assets/tabela-b.js', name: 'tabela', imports: ['index.html'] }
        const { saida, texto } = conferir({ manifesto, limites: COM_AS_TELAS })
        expect(saida).toBe(1)
        expect(texto).toContain('o arquivo tabela saiu em 2 partes (assets/tabela-a.js, assets/tabela-b.js)')
    })

    it('ConferirTamanho_ListagemQueDeixouDeUsarATabela_FalhaPeloComTabela', () => {
        const manifesto = manifestoBase()
        manifesto['src/routes/_app/clientes/index.tsx?tsr-split=component'].imports = ['index.html']
        const { saida, texto } = conferir({ manifesto, limites: COM_AS_TELAS })
        expect(saida).toBe(1)
        expect(texto).toContain(
            'src/routes/_app/clientes/index.tsx (comTabela do tamanho.json) não alcança o arquivo tabela',
        )
    })

    it('ConferirTamanho_GraficoForaDoPanorama_FalhaPeloComGraficos', () => {
        const manifesto = manifestoBase()
        manifesto['src/routes/_app/panorama.tsx?tsr-split=component'].imports = ['index.html']
        const { saida, texto } = conferir({ manifesto, limites: COM_AS_TELAS })
        expect(saida).toBe(1)
        expect(texto).toContain(
            'src/routes/_app/panorama.tsx (comGraficos do tamanho.json) não alcança o arquivo graficos',
        )
    })

    // F19-96 a F19-98 (no conjunto, F19n): as listas do tamanho.json cobrem as telas do marco, e cada caminho existe.
    it('TamanhoJson_Listas_CobremHojeTarefasPortalOperacaoAsSeisListagensEOsDoisGraficos', () => {
        const limites = JSON.parse(readFileSync(join(web, 'tamanho.json'), 'utf8'))
        const LISTAGENS = [
            'src/routes/_app/solicitacoes/route.tsx',
            'src/routes/_app/clientes/index.tsx',
            'src/routes/_app/contratos/index.tsx',
            'src/routes/_app/projetos/route.tsx',
            'src/routes/_app/recorrencias/route.tsx',
            'src/routes/_app/configuracoes/auditoria.tsx',
        ]
        expect(limites.semTabelaNemGraficos).toEqual(
            expect.arrayContaining([
                'index.html',
                'src/routes/portal/',
                'src/routes/operacao/',
                'src/routes/_app/index.tsx',
                'src/routes/_app/tarefas/',
            ]),
        )
        // As listagens e a prévia da importação de clientes (F21f), que usa a mesma tabela.
        const COM_TABELA = [...LISTAGENS, 'src/routes/_app/clientes/importar.tsx']
        expect(limites.semGraficos).toEqual(expect.arrayContaining(COM_TABELA))
        expect([...limites.comTabela].sort()).toEqual(COM_TABELA.sort())
        expect([...limites.comGraficos].sort()).toEqual(
            ['src/routes/_app/contratos/$id.tsx', 'src/routes/_app/panorama.tsx'].sort(),
        )
        expect(limites.arquivos).toEqual(['tabela', 'graficos'])
        for (const caminho of [
            ...limites.semTabelaNemGraficos,
            ...limites.semGraficos,
            ...limites.comTabela,
            ...limites.comGraficos,
        ])
            if (caminho !== 'index.html') expect(existsSync(join(web, caminho)), caminho).toBe(true)
    })

    it('TamanhoJson_TetoDaEntrada_EABaseMaisCincoKb', () => {
        const { entrada } = JSON.parse(readFileSync(join(web, 'tamanho.json'), 'utf8'))
        expect(entrada.base).toBeGreaterThan(90)
        expect(entrada.teto - entrada.base).toBeCloseTo(5, 5)
        expect(entrada.motivo).not.toBe('')
    })
})

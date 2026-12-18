// @vitest-environment node
// Fronteira da tabela e dos gráficos no lint (ADR 0019, item 4; design do F19, §1.2): o Chart.js só em shared/graficos,
// os componentes de tabela do React Aria só em shared/tabela, e os dois invólucros fora do portal, da área de operação
// e da entrada do app. Cada caso passa um trecho ao ESLint com o caminho de um arquivo do app.
import { fileURLToPath } from 'node:url'
import { ESLint } from 'eslint'
import { describe, expect, it } from 'vitest'

const eslint = new ESLint({ cwd: fileURLToPath(new URL('..', import.meta.url)) })

async function restricoes(caminho, codigo) {
    const [resultado] = await eslint.lintText(`${codigo}\nexport const usado = [x]\n`, { filePath: caminho })
    return resultado.messages.filter((m) => m.ruleId === 'no-restricted-imports').map((m) => m.message)
}

const CHART = "import { Chart as x } from 'chart.js'"
const TABLE = "import { Table as x } from 'react-aria-components'"
const TABELA = "import { Tabela as x } from '@/shared/tabela/Tabela'"
const GRAFICO = "import { Grafico as x } from '@/shared/graficos/Grafico'"

describe('fronteira do lint (ADR 0019)', () => {
    it('Lint_TelaImportaChartJs_Barra', async () => {
        expect(await restricoes('src/features/dashboard/TelaX.tsx', CHART)).toEqual([
            expect.stringContaining('Gráfico só pelo invólucro @/shared/graficos/Grafico'),
        ])
        expect(await restricoes('src/shared/ui/X.tsx', CHART)).toHaveLength(1)
    })

    it('Lint_TelaImportaTableDoReactAria_BarraEDeixaOsOutrosComponentes', async () => {
        expect(await restricoes('src/features/clientes/TelaX.tsx', TABLE)).toEqual([
            expect.stringContaining('Tabela de listagem só pelo invólucro @/shared/tabela/Tabela'),
        ])
        expect(
            await restricoes('src/features/clientes/TelaX.tsx', "import { Button as x } from 'react-aria-components'"),
        ).toEqual([])
    })

    it('Lint_InvolucrosEBancada_PodemImportarAsBibliotecas', async () => {
        expect(await restricoes('src/shared/graficos/X.tsx', CHART)).toEqual([])
        expect(await restricoes('src/shared/tabela/X.tsx', TABLE)).toEqual([])
        expect(await restricoes('src/bancada/X.tsx', CHART)).toEqual([])
        expect(await restricoes('src/bancada/X.tsx', TABLE)).toEqual([])
    })

    it('Lint_TelaDaEquipeImportaOsInvolucros_Passa', async () => {
        expect(await restricoes('src/features/clientes/TelaX.tsx', TABELA)).toEqual([])
        expect(await restricoes('src/routes/_app/panorama.tsx', GRAFICO)).toEqual([])
    })

    it('Lint_PortalOperacaoEEntradaImportamOsInvolucros_Barra', async () => {
        for (const caminho of [
            'src/features/portal/X.tsx',
            'src/routes/portal/_contato/x.tsx',
            'src/areaOperacao/X.tsx',
            'src/routes/operacao/_operacao/x.tsx',
            'src/main.tsx',
            'src/app/X.tsx',
            'src/routes/__root.tsx',
        ])
            for (const codigo of [TABELA, GRAFICO])
                expect(await restricoes(caminho, codigo), `${caminho}: ${codigo}`).toEqual([
                    expect.stringContaining('A tabela e os gráficos não entram no portal'),
                ])
    })

    it('Lint_RegrasDeAntes_ContinuamValendoComAFronteira', async () => {
        expect(
            await restricoes('src/features/clientes/TelaX.tsx', "import { x } from '@/areaOperacao/api'"),
        ).toHaveLength(1)
        expect(await restricoes('src/shared/ui/X.tsx', "import { x } from '@/features/clientes/api'")).toHaveLength(1)
        expect(await restricoes('src/shared/tabela/X.tsx', "import { x } from '@/features/clientes/api'")).toHaveLength(
            1,
        )
        expect(await restricoes('src/areaOperacao/X.tsx', "import { x } from '@/features/clientes/api'")).toHaveLength(
            1,
        )
    })
})

import js from '@eslint/js'
import reactHooks from 'eslint-plugin-react-hooks'
import globals from 'globals'
import tseslint from 'typescript-eslint'

const SEM_FEATURES = { group: ['@/features/*', '**/features/*'], message: 'Mova o que é comum para @/shared.' }
const SEM_AREA_OPERACAO = {
    group: ['@/areaOperacao/*', '**/areaOperacao/*'],
    message: 'A área de operação não entra no app da empresa nem no portal.',
}
const OPERACAO_SO_SHARED = {
    group: ['@/features/*', '**/features/*', '@/portal/*', '**/portal/*'],
    message: 'A área de operação só usa o @/shared.',
}

// Fronteira da tabela e dos gráficos (ADR 0019, item 4; design do F19, §1.2): o Chart.js só em shared/graficos e os
// componentes de tabela do React Aria só em shared/tabela (a bancada, src/bancada, pode importar os dois). As telas usam
// os invólucros; o portal, a área de operação e a entrada do app não os importam (importação estática a partir da
// entrada quebra a carga, notas do desenvolvedor do F19a, decisão 1; a importação sob demanda é conferida pelo grafo
// do `pnpm tamanho:conferir`).
const SEM_CHARTJS = {
    group: ['chart.js', 'chart.js/*'],
    message: 'Gráfico só pelo invólucro @/shared/graficos/Grafico (ADR 0019).',
}
const TABELA_DO_REACT_ARIA = {
    name: 'react-aria-components',
    importNames: ['Table', 'TableHeader', 'Column', 'TableBody', 'Row', 'Cell'],
    message: 'Tabela de listagem só pelo invólucro @/shared/tabela/Tabela (ADR 0019).',
}
const SEM_INVOLUCROS = {
    group: [
        '@/shared/tabela',
        '@/shared/graficos',
        '**/shared/tabela/*',
        '**/shared/graficos/*',
        '@/shared/tabela/*',
        '@/shared/graficos/*',
    ],
    message: 'A tabela e os gráficos não entram no portal, na área de operação nem na entrada do app (ADR 0019).',
}
// Cada bloco abaixo repete a fronteira: no ESLint, o último bloco que casa com o arquivo dá as opções da regra inteira.
const comFronteira = (...padroes) => ['error', { paths: [TABELA_DO_REACT_ARIA], patterns: [SEM_CHARTJS, ...padroes] }]
const INVOLUCROS = ['src/shared/tabela/**', 'src/shared/graficos/**']

export default tseslint.config(
    {
        ignores: [
            'dist',
            'dist-bancada',
            'node_modules',
            'playwright-report',
            'test-results',
            'src/routeTree.gen.ts',
            'src/shared/api/*.d.ts',
        ],
    },
    {
        files: ['**/*.{ts,tsx}'],
        extends: [js.configs.recommended, ...tseslint.configs.recommended],
        languageOptions: { ecmaVersion: 2023, globals: globals.browser },
        plugins: { 'react-hooks': reactHooks },
        rules: {
            ...reactHooks.configs.recommended.rules,
            // Tirar um campo de um objeto com o resto (`const { nova, ...filtros } = busca`) não é variável esquecida.
            '@typescript-eslint/no-unused-vars': ['error', { ignoreRestSiblings: true }],
        },
    },
    {
        // Um pedido por vez (#384; convenções §4): com o `mutate` direto no formulário, o segundo Enter manda de novo.
        files: ['src/**/*.tsx'],
        rules: {
            'no-restricted-syntax': [
                'error',
                {
                    selector:
                        'JSXAttribute[name.name="onSubmit"] CallExpression[callee.property.name=/^mutate(Async)?$/]',
                    message: 'Formulário envia pelo `enviar` do @/shared/ui/useEnvioUnico, não pelo `mutate`.',
                },
            ],
        },
    },
    {
        // Fronteira da tabela e dos gráficos em todo o app (ADR 0019, item 4).
        files: ['src/**/*.{ts,tsx}'],
        ignores: [...INVOLUCROS, 'src/bancada/**'],
        rules: { 'no-restricted-imports': comFronteira() },
    },
    {
        // O app da equipe e o portal não importam nada da área de operação (ADR 0014; convenções §4): nenhum link, nenhum
        // código dela nas telas da empresa.
        files: ['src/features/**/*.{ts,tsx}', 'src/routes/**/*.{ts,tsx}'],
        ignores: ['src/routes/operacao/**'],
        rules: { 'no-restricted-imports': comFronteira(SEM_AREA_OPERACAO) },
    },
    {
        // O portal e o shared não importam nada do app interno (convenções §4); o que for comum vai para shared.
        files: ['src/portal/**/*.{ts,tsx}', 'src/shared/**/*.{ts,tsx}'],
        ignores: INVOLUCROS,
        rules: { 'no-restricted-imports': comFronteira(SEM_FEATURES, SEM_AREA_OPERACAO) },
    },
    {
        // Os invólucros são os únicos que importam o Chart.js e os componentes de tabela do React Aria.
        files: INVOLUCROS.map((p) => `${p}/*.{ts,tsx}`),
        rules: { 'no-restricted-imports': ['error', { patterns: [SEM_FEATURES, SEM_AREA_OPERACAO] }] },
    },
    {
        // Portal (telas em features/portal, rotas em routes/portal): sem tabela nem gráficos (ADR 0019, item 4).
        files: ['src/features/portal/**/*.{ts,tsx}', 'src/routes/portal/**/*.{ts,tsx}'],
        rules: { 'no-restricted-imports': comFronteira(SEM_AREA_OPERACAO, SEM_INVOLUCROS) },
    },
    {
        files: ['src/portal/**/*.{ts,tsx}'],
        rules: { 'no-restricted-imports': comFronteira(SEM_FEATURES, SEM_AREA_OPERACAO, SEM_INVOLUCROS) },
    },
    {
        // Entrada do app (o que toda tela baixa): sem tabela nem gráficos (ADR 0019, itens 4 e 6).
        files: ['src/main.tsx', 'src/app/**/*.{ts,tsx}', 'src/routes/__root.tsx'],
        rules: { 'no-restricted-imports': comFronteira(SEM_AREA_OPERACAO, SEM_INVOLUCROS) },
    },
    {
        // A área de operação é separada do app da empresa e do portal: só usa o shared (ADR 0014; convenções §4), e sem
        // tabela nem gráficos (ADR 0019, item 4).
        files: ['src/areaOperacao/**/*.{ts,tsx}', 'src/routes/operacao/**/*.{ts,tsx}'],
        rules: { 'no-restricted-imports': comFronteira(OPERACAO_SO_SHARED, SEM_INVOLUCROS) },
    },
)

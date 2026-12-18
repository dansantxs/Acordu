import js from '@eslint/js'
import reactHooks from 'eslint-plugin-react-hooks'
import globals from 'globals'
import tseslint from 'typescript-eslint'

const SEM_FEATURES = { group: ['@/features/*', '**/features/*'], message: 'Mova o que é comum para @/shared.' }
const SEM_AREA_OPERACAO = {
    group: ['@/areaOperacao/*', '**/areaOperacao/*'],
    message: 'A área de operação não entra no app da empresa nem no portal.',
}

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
        // O app da equipe e o portal não importam nada da área de operação (ADR 0014; convenções §4): nenhum link, nenhum
        // código dela nas telas da empresa.
        files: ['src/features/**/*.{ts,tsx}', 'src/routes/**/*.{ts,tsx}'],
        ignores: ['src/routes/operacao/**'],
        rules: {
            'no-restricted-imports': ['error', { patterns: [SEM_AREA_OPERACAO] }],
        },
    },
    {
        // O portal e o shared não importam nada do app interno (convenções §4); o que for comum vai para shared.
        files: ['src/portal/**/*.{ts,tsx}', 'src/shared/**/*.{ts,tsx}'],
        rules: {
            'no-restricted-imports': ['error', { patterns: [SEM_FEATURES, SEM_AREA_OPERACAO] }],
        },
    },
    {
        // A área de operação é separada do app da empresa e do portal: só usa o shared (ADR 0014; convenções §4).
        files: ['src/areaOperacao/**/*.{ts,tsx}', 'src/routes/operacao/**/*.{ts,tsx}'],
        rules: {
            'no-restricted-imports': [
                'error',
                {
                    patterns: [
                        {
                            group: ['@/features/*', '**/features/*', '@/portal/*', '**/portal/*'],
                            message: 'A área de operação só usa o @/shared.',
                        },
                    ],
                },
            ],
        },
    },
)

/// <reference types="vitest/config" />
import { readFileSync } from 'node:fs'
import { fileURLToPath, URL } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import { tanstackRouter } from '@tanstack/router-plugin/vite'
import react from '@vitejs/plugin-react'
import { defineConfig, type Plugin } from 'vite'

/**
 * Cabeçalhos do bloco `/*` de `public/_headers` (os do Cloudflare Pages, com a CSP de produção) no `vite preview`, lidos
 * do arquivo, sem cópia (design do F19, D7; convenções §6, "Conferência no navegador"). Vale na bancada desde o F19a e
 * na fumaça (o `vite preview` do build de produção) desde o F19b.
 */
function cabecalhosDoPages(): Plugin {
    const linhas = readFileSync(new URL('./public/_headers', import.meta.url), 'utf8').split('\n')
    const cabecalhos: [string, string][] = []
    let noBloco = false
    for (const linha of linhas) {
        if (/^\S/.test(linha)) noBloco = linha.trim() === '/*'
        else if (noBloco && linha.includes(':')) {
            const [nome, ...valor] = linha.trim().split(':')
            cabecalhos.push([nome!, valor.join(':').trim()])
        }
    }
    return {
        name: 'acordu-cabecalhos-do-pages',
        configurePreviewServer(servidor) {
            servidor.middlewares.use((_req, res, next) => {
                for (const [nome, valor] of cabecalhos) res.setHeader(nome, valor)
                next()
            })
        },
    }
}

/**
 * O que vai para o arquivo `tabela` (ADR 0019, item 6): o invólucro e as peças do React Aria que só a tabela usa (o
 * `Table`, os ganchos e textos de tabela e as peças de grade em que eles se apoiam). As peças de grade que o `GridList`
 * e o `TagGroup` também usam ficam fora, senão as telas com essas listas baixariam a tabela. Peça que só a tabela usa e
 * fica fora daqui vai para o arquivo de quem importa a tabela, e o ciclo entre os dois quebra a carga (classe base
 * indefinida): a bancada (`pnpm e2e:bancada`) pega isso numa atualização do React Aria.
 */
const PECAS_DA_TABELA = [
    /src[\\/]shared[\\/]tabela[\\/]/,
    /react-aria-components[\\/]dist[\\/]private[\\/](Table|TreeDropTargetDelegate)\.mjs$/,
    /react-(aria|stately)[\\/]dist[\\/]private[\\/](table|intl[\\/]table)[\\/]/,
    /react-(aria|stately)[\\/]dist[\\/]private[\\/]grid[\\/](GridCollection|useGridState|GridKeyboardDelegate|utils|useGrid|useGridCell|useGridRow|useGridRowGroup)\.mjs$/,
]

// A API roda em http://localhost:5080 no desenvolvimento (proxy de /api); em produção fica em api.acordu.app.br, pela
// variável VITE_URL_API do build (ADR 0010, deploy-ci §4).
export default defineConfig(({ mode }) => {
    // Bancada dos componentes (design do F19, D1): entrada própria, construída só neste modo e em outra pasta; o build
    // de produção (`index.html`) nunca a inclui.
    const bancada = mode === 'bancada'
    return {
        plugins: [
            ...(bancada ? [] : [tanstackRouter({ target: 'react', autoCodeSplitting: true })]),
            // Só age no `vite preview`: a fumaça e a bancada rodam com a CSP de produção (F19a na bancada, F19b na fumaça).
            cabecalhosDoPages(),
            react(),
            tailwindcss(),
        ],
        resolve: {
            alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
        },
        server: {
            port: 5173,
            proxy: { '/api': { target: 'http://localhost:5080', changeOrigin: false } },
        },
        build: {
            outDir: bancada ? 'dist-bancada' : 'dist',
            // Manifesto do build (`dist/.vite/manifest.json`), lido pelo `pnpm tamanho:conferir` (teto da entrada e grafo de
            // importação; D8 do design do F19). A bancada não entra na medida.
            manifest: !bancada,
            rolldownOptions: {
                ...(bancada ? { input: fileURLToPath(new URL('./bancada.html', import.meta.url)) } : {}),
                output: {
                    // Tabela e gráficos em arquivos próprios, de nome fixo, baixados só pela tela que os usa (ADR 0019,
                    // item 6). `tabela`: o invólucro e as peças de tabela do React Aria (`Table` e os ganchos de tabela),
                    // que a entrada não usa; as peças de grade comuns com o `GridList` e o `TagGroup` ficam onde o build as
                    // põe. Sem levar junto as dependências: o `react` fica na entrada, senão o gráfico passaria a baixar a
                    // tabela para ter o `react` (notas do desenvolvedor do F19a, decisão 1).
                    codeSplitting: {
                        includeDependenciesRecursively: false,
                        groups: [
                            {
                                name: 'graficos',
                                test: /node_modules[\\/](chart\.js|@kurkle)[\\/]|src[\\/]shared[\\/]graficos[\\/]/,
                            },
                            {
                                name: 'tabela',
                                test: (id: string) => PECAS_DA_TABELA.some((r) => r.test(id)),
                            },
                            // Só na bancada: no app, as peças comuns do React Aria e de `shared/ui` que a tabela usa já
                            // estão em arquivos comuns a várias telas; na bancada, a única casa delas seria o arquivo
                            // que importa a tabela, e o ciclo quebraria a carga. Este grupo põe os pacotes e `shared`
                            // num arquivo comum, como no app. A bancada não entra na medida de tamanho.
                            ...(bancada
                                ? [
                                      {
                                          name: 'comum',
                                          test: /(node_modules|src[\\/]shared)[\\/].*\.(m?js|tsx?)$/,
                                      },
                                  ]
                                : []),
                        ],
                    },
                },
            },
        },
        test: {
            environment: 'jsdom',
            globals: true,
            setupFiles: ['./src/testes/preparar.ts'],
            css: false,
            // O canal do fornecedor do build de produção (D15 do F14), para os testes conferirem as faixas com ele.
            // Os textos legais publicados (F14f), para os testes de F14-78 e F14-84; escondidos, em legalEscondido.test.tsx.
            env: { VITE_CONTATO_FORNECEDOR: 'contato@acordu.app.br', VITE_TEXTOS_LEGAIS_PUBLICADOS: 'true' },
            // Acima do tempo de espera do Testing Library (5 s, testes/preparar.ts), para a falha mostrar o que faltou.
            testTimeout: 15_000,
        },
    }
})

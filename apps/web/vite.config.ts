/// <reference types="vitest/config" />
import { readFileSync } from 'node:fs'
import { fileURLToPath, URL } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import { tanstackRouter } from '@tanstack/router-plugin/vite'
import react from '@vitejs/plugin-react'
import { defineConfig, type Plugin } from 'vite'

/**
 * Cabeçalhos do bloco `/*` de `public/_headers` (os do Cloudflare Pages, com a CSP de produção) no `vite preview`, lidos
 * do arquivo, sem cópia (design do F19, D7; convenções §6, "Conferência no navegador"). Vale na bancada desde o F19a.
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

// A API roda em http://localhost:5080 no desenvolvimento (proxy de /api); em produção fica em api.acordu.app.br, pela
// variável VITE_URL_API do build (ADR 0010, deploy-ci §4).
export default defineConfig(({ mode }) => {
    // Bancada dos componentes (design do F19, D1): entrada própria, construída só neste modo e em outra pasta; o build
    // de produção (`index.html`) nunca a inclui.
    const bancada = mode === 'bancada'
    return {
        plugins: [
            ...(bancada ? [cabecalhosDoPages()] : [tanstackRouter({ target: 'react', autoCodeSplitting: true })]),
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
            rolldownOptions: {
                ...(bancada ? { input: fileURLToPath(new URL('./bancada.html', import.meta.url)) } : {}),
                output: {
                    // Tabela e gráficos em arquivos próprios, de nome fixo, baixados só pela tela que os usa (ADR 0019,
                    // item 5). Sem levar junto as dependências: o `react` (que o PrimeReact importa) fica na entrada, senão o
                    // gráfico passaria a baixar a tabela para ter o `react`.
                    codeSplitting: {
                        includeDependenciesRecursively: false,
                        groups: [
                            { name: 'graficos', test: /node_modules[\\/](chart\.js|@kurkle)[\\/]/ },
                            {
                                name: 'tabela',
                                test: /node_modules[\\/](primereact|react-transition-group|dom-helpers)[\\/]/,
                            },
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

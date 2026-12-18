import { defineConfig, devices } from '@playwright/test'

/**
 * Fumaça de ponta a ponta (F1c3): o SPA compilado (`vite preview`, com `/api` encaminhado para a API em
 * http://localhost:5080) contra a API real com Postgres. Na CI, o job `E2E` sobe o banco e a API antes; localmente,
 * suba os dois como no README e rode `pnpm e2e`.
 *
 * Bancada dos componentes (design do F19, D1 e D7): projeto `bancada`, sobre o build do modo `bancada` servido com a CSP
 * de produção (`public/_headers`); não precisa da API. Sozinha: `pnpm e2e:bancada`.
 */
const BANCADA = 'http://localhost:5174'

export default defineConfig({
    testDir: './e2e',
    testMatch: '**/*.e2e.ts',
    fullyParallel: false,
    workers: 1,
    retries: process.env.CI ? 1 : 0,
    reporter: process.env.CI ? [['github'], ['html', { open: 'never' }]] : 'list',
    use: {
        baseURL: 'http://localhost:5173',
        locale: 'pt-BR',
        timezoneId: 'America/Sao_Paulo',
        trace: 'retain-on-failure',
        screenshot: 'only-on-failure',
    },
    projects: [
        { name: 'chromium', testIgnore: '**/bancada.e2e.ts', use: { ...devices['Desktop Chrome'] } },
        { name: 'bancada', testMatch: '**/bancada.e2e.ts', use: { ...devices['Desktop Chrome'], baseURL: BANCADA } },
    ],
    webServer: [
        {
            command: 'pnpm preview --port 5173 --strictPort',
            url: 'http://localhost:5173',
            reuseExistingServer: !process.env.CI,
            timeout: 60_000,
        },
        {
            command: 'pnpm bancada:build && pnpm bancada:preview --port 5174 --strictPort',
            url: `${BANCADA}/bancada.html`,
            reuseExistingServer: !process.env.CI,
            timeout: 120_000,
        },
    ],
})

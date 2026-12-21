import '@testing-library/jest-dom/vitest'
import { configure } from '@testing-library/react'
import { vi } from 'vitest'

// O primeiro teste de tela de cada arquivo paga a carga das rotas; 1 s (o padrão) é pouco numa máquina de CI lenta.
configure({ asyncUtilTimeout: 5000 })

// O jsdom não desenha em <canvas>: o Chart.js vira um registro das configurações (testes/chartjsFalso.ts).
vi.mock('chart.js', async () => (await import('./chartjsFalso')).moduloChartJsFalso)

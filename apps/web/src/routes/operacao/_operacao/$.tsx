import { createFileRoute } from '@tanstack/react-router'
import { NaoEncontradaOperacao } from '@/areaOperacao/CascaOperacao'

// Endereço da área que nenhuma rota atende: passa pela guarda (sem sessão, entrada) e cai aqui, dentro da área.
export const Route = createFileRoute('/operacao/_operacao/$')({ component: NaoEncontradaOperacao })

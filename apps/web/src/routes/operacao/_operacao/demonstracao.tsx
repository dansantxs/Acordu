import { createFileRoute } from '@tanstack/react-router'
import { Demonstracao } from '@/areaOperacao/Demonstracao'

export const Route = createFileRoute('/operacao/_operacao/demonstracao')({ component: Demonstracao })

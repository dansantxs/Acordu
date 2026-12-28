import { createFileRoute } from '@tanstack/react-router'
import { DesligamentoSegundoFator } from '@/areaOperacao/DesligamentoSegundoFator'

export const Route = createFileRoute('/operacao/_operacao/segundo-fator')({ component: DesligamentoSegundoFator })

import { createFileRoute } from '@tanstack/react-router'
import { LiberacaoDocumento } from '@/areaOperacao/LiberacaoDocumento'

export const Route = createFileRoute('/operacao/_operacao/documentos')({ component: LiberacaoDocumento })

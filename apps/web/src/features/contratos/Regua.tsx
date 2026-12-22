import { formatarDuracao } from '@/shared/format/duracao'
import type { Consumo, Contrato } from './consultas'

// Arquivo próprio (F19m): a ficha do cliente usa a régua sem alcançar a página do contrato, que carrega os gráficos.

function Barra({ rotulo, valor, maximo, texto }: { rotulo: string; valor: number; maximo: number; texto: string }) {
    const pct = maximo > 0 ? Math.min(Math.round((valor / maximo) * 100), 100) : 0
    const estourou = valor > maximo
    return (
        <div className="flex flex-col gap-1">
            <div className="flex items-baseline justify-between text-sm">
                <span className="font-semibold">{rotulo}</span>
                <span className={estourou ? 'text-vermelho' : 'text-suave'}>{texto}</span>
            </div>
            <div
                role="meter"
                aria-label={rotulo}
                aria-valuemin={0}
                aria-valuemax={100}
                aria-valuenow={pct}
                aria-valuetext={texto}
                className="h-2.5 overflow-hidden rounded-full bg-trilho"
            >
                <div
                    className={`h-full ${estourou ? 'bg-vermelho' : pct >= 80 ? 'bg-ambar ring-1 ring-ambar-texto ring-inset' : 'bg-acento'}`}
                    style={{ width: `${pct}%` }}
                />
            </div>
        </div>
    )
}

/** Régua do mês: franquia × consumo (mensal), saldo acumulado (banco de horas) ou só o consumo (avulso). */
export function Regua({ contrato: c, consumo: k }: { contrato: Contrato; consumo: Consumo }) {
    const consumido = Number(k.consumidoMinutos)
    const franquia = k.franquiaMinutos != null ? Number(k.franquiaMinutos) : null
    if (c.tipo === 'BANCO_HORAS' && franquia != null) {
        const saldo = Number(k.saldoMinutos ?? 0)
        const total = franquia + Number(k.ajustesMinutos)
        const usado = Number(k.consumidoAcumuladoMinutos ?? consumido)
        return (
            <div className="flex flex-col gap-3">
                <Barra
                    rotulo="Banco de horas"
                    valor={usado}
                    maximo={total}
                    texto={`${formatarDuracao(usado)} usadas de ${formatarDuracao(total)}`}
                />
                <p className="text-sm">
                    Saldo:{' '}
                    <span className={saldo < 0 ? 'font-semibold text-vermelho' : 'font-semibold'}>
                        {formatarDuracao(saldo)}
                    </span>
                    <span className="text-suave"> · {formatarDuracao(consumido)} neste mês</span>
                </p>
            </div>
        )
    }
    if (franquia != null)
        return (
            <div className="flex flex-col gap-3">
                <Barra
                    rotulo="Franquia do mês"
                    valor={consumido}
                    maximo={franquia}
                    texto={`${formatarDuracao(consumido)} de ${formatarDuracao(franquia)}`}
                />
                {consumido > franquia && (
                    <p className="text-sm text-vermelho">Excedente: {formatarDuracao(consumido - franquia)}</p>
                )}
            </div>
        )
    return (
        <p className="text-sm">
            <span className="font-semibold">{formatarDuracao(consumido)}</span> faturáveis neste mês
        </p>
    )
}

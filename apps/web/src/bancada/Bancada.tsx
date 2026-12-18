import { useState } from 'react'
import { Grafico } from '@/shared/graficos/Grafico'
import { Tabela, type ColunaTabela, type Ordem } from '@/shared/tabela/Tabela'
import { aplicarCouro, aplicarTema, COUROS, type Couro, type Tema } from '@/shared/tema/tema'
import { Botao, BotaoTexto } from '@/shared/ui/Botao'
import { EstadoVazio } from '@/shared/ui/EstadoVazio'

/**
 * Bancada dos invólucros de tabela e gráfico (design do F19, D1 e D7), com dados fixos e os estados que a fumaça não
 * alcança sem semear muita coisa: várias páginas, filtro em coluna escondida, linha aberta, lista vazia e mês que passou
 * do limite. A "API" é simulada aqui: a ordem e o filtro são aplicados antes de paginar, como no servidor.
 */

type Projeto = { id: string; nome: string; cliente: string; prioridade: 'Alta' | 'Média' | 'Baixa'; horas: number }

const PRIORIDADES = ['Alta', 'Média', 'Baixa'] as const
const PROJETOS: Projeto[] = Array.from({ length: 23 }, (_, i) => ({
    id: `p${i + 1}`,
    nome: `Projeto ${String.fromCharCode(65 + ((i * 7) % 23))}${i + 1}`,
    cliente: `Cliente ${(i % 5) + 1}`,
    prioridade: PRIORIDADES[i % 3]!,
    horas: (i * 37) % 90,
}))
const TAMANHO_PAGINA = 10

function consultar(ordem: Ordem | null, prioridade: string | null, pagina: number, vazia: boolean) {
    let itens = vazia ? [] : PROJETOS.filter((p) => !prioridade || p.prioridade === prioridade)
    if (ordem) {
        const campo = ordem.coluna as 'nome' | 'prioridade' | 'horas'
        const sinal = ordem.direcao === 'asc' ? 1 : -1
        itens = [...itens].sort((a, b) => (a[campo] < b[campo] ? -sinal : a[campo] > b[campo] ? sinal : 0))
    }
    return { itens: itens.slice((pagina - 1) * TAMANHO_PAGINA, pagina * TAMANHO_PAGINA), total: itens.length }
}

const MESES = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez']
const CONSUMO = [22, 30, 41, 35, 28, 44, 39, 47, 52, 31, 36, 40]
const SERIES_CONSUMO = [{ nome: 'Horas usadas', valores: CONSUMO }]
const MARCAS = [
    { valor: 40, rotulo: '80% da franquia', papel: 'marca80' as const },
    { valor: 50, rotulo: '100% da franquia', papel: 'marca100' as const },
]
const HORAS_POR_CLIENTE = {
    rotulos: ['Cliente 1', 'Cliente 2', 'Cliente 3'],
    series: [
        { nome: 'Faturáveis', valores: [12, 8, 5] },
        { nome: 'Não faturáveis', valores: [3, 4, 1] },
    ],
}

export function Bancada() {
    const [tema, setTema] = useState<Tema>('claro')
    const [couro, setCouro] = useState<Couro>('cafe')
    const [ordem, setOrdem] = useState<Ordem | null>(null)
    const [prioridade, setPrioridade] = useState<string | null>(null)
    const [pagina, setPagina] = useState(1)
    const [ocultas, setOcultas] = useState<string[]>([])
    const [vazia, setVazia] = useState(false)
    const [mesEscolhido, setMesEscolhido] = useState<string | null>(null)
    const { itens, total } = consultar(ordem, prioridade, pagina, vazia)
    const paginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA))

    const colunas: ColunaTabela<Projeto>[] = [
        {
            id: 'nome',
            rotulo: 'Projeto',
            fixa: true,
            ordenavel: true,
            celula: (p, { aberta, alternar, controla }) => (
                <span className="flex items-center justify-between gap-3">
                    <span>
                        <span className="block font-semibold">{p.nome}</span>
                        <span className="text-xs text-suave">{p.cliente}</span>
                    </span>
                    <BotaoTexto
                        aria-expanded={aberta}
                        aria-controls={aberta ? controla : undefined}
                        onPress={alternar}
                        className="text-acento-texto underline-offset-4 hover:underline"
                    >
                        Detalhes<span className="sr-only"> de {p.nome}</span>
                    </BotaoTexto>
                </span>
            ),
        },
        {
            id: 'prioridade',
            rotulo: 'Prioridade',
            ordenavel: true,
            celula: (p) => p.prioridade,
            filtro: {
                resumo: prioridade ?? undefined,
                conteudo: (fechar) => (
                    <div className="flex flex-col gap-2">
                        <p className="font-semibold">Prioridade</p>
                        <div className="flex flex-wrap gap-2">
                            {PRIORIDADES.map((v) => (
                                <Botao
                                    key={v}
                                    variante={prioridade === v ? 'primario' : 'secundario'}
                                    onPress={() => {
                                        setPrioridade(v)
                                        setPagina(1)
                                        fechar()
                                    }}
                                >
                                    {v}
                                </Botao>
                            ))}
                        </div>
                        <BotaoTexto
                            className="self-start text-acento-texto underline-offset-4 hover:underline"
                            onPress={() => {
                                setPrioridade(null)
                                fechar()
                            }}
                        >
                            Limpar filtro
                        </BotaoTexto>
                    </div>
                ),
            },
        },
        { id: 'cliente', rotulo: 'Cliente', classe: 'hidden md:table-cell', celula: (p) => p.cliente },
        { id: 'horas', rotulo: 'Horas', ordenavel: true, celula: (p) => `${p.horas}h` },
    ]

    return (
        <main className="mx-auto flex max-w-5xl flex-col gap-8 p-6 text-tinta">
            <header className="flex flex-col gap-3">
                <h1 className="font-titulo text-2xl font-semibold">Bancada dos componentes</h1>
                <div className="flex flex-wrap gap-2" role="group" aria-label="Aparência">
                    <Botao
                        variante="secundario"
                        onPress={() => {
                            const outro = tema === 'claro' ? 'escuro' : 'claro'
                            aplicarTema(outro)
                            setTema(outro)
                        }}
                    >
                        {tema === 'claro' ? 'Tema escuro' : 'Tema claro'}
                    </Botao>
                    {COUROS.map((c) => (
                        <Botao
                            key={c.id}
                            variante={couro === c.id ? 'primario' : 'secundario'}
                            onPress={() => {
                                aplicarCouro(c.id)
                                setCouro(c.id)
                            }}
                        >
                            Couro {c.nome}
                        </Botao>
                    ))}
                </div>
            </header>

            <section aria-labelledby="titulo-tabela" className="flex flex-col gap-3">
                <h2 id="titulo-tabela" className="font-titulo text-xl font-semibold">
                    Tabela
                </h2>
                <div className="flex flex-wrap gap-2">
                    <Botao variante="secundario" onPress={() => setVazia((v) => !v)}>
                        {vazia ? 'Mostrar a lista' : 'Mostrar a lista vazia'}
                    </Botao>
                </div>
                <Tabela
                    nome="Projetos"
                    colunas={colunas}
                    linhas={itens}
                    chave="id"
                    ordem={ordem}
                    aoOrdenar={(o) => {
                        setOrdem(o)
                        setPagina(1)
                    }}
                    total={`${total} projetos`}
                    vazio={<EstadoVazio titulo="Nenhum projeto aqui" />}
                    ocultas={ocultas}
                    aoMudarOcultas={setOcultas}
                    detalhes={(p) => (
                        <dl className="grid grid-cols-2 gap-x-4 gap-y-1 text-sm">
                            <dt className="text-suave">Cliente</dt>
                            <dd>{p.cliente}</dd>
                            <dt className="text-suave">Horas apontadas</dt>
                            <dd>{p.horas}h</dd>
                        </dl>
                    )}
                />
                <nav aria-label="Páginas" className="flex items-center justify-between gap-3 text-sm text-suave">
                    <span>
                        Página {pagina} de {paginas}
                    </span>
                    <span className="flex gap-2">
                        <Botao variante="secundario" isDisabled={pagina <= 1} onPress={() => setPagina((p) => p - 1)}>
                            Anterior
                        </Botao>
                        <Botao
                            variante="secundario"
                            isDisabled={pagina >= paginas}
                            onPress={() => setPagina((p) => p + 1)}
                        >
                            Próxima
                        </Botao>
                    </span>
                </nav>
            </section>

            <section aria-labelledby="titulo-graficos" className="flex flex-col gap-6">
                <h2 id="titulo-graficos" className="font-titulo text-xl font-semibold">
                    Gráficos
                </h2>
                <div className="rounded-couro border border-linha bg-superficie p-4">
                    <Grafico
                        nome="Consumo do contrato nos últimos 12 meses"
                        rotulos={MESES}
                        series={SERIES_CONSUMO}
                        marcas={MARCAS}
                        destaque={{ indice: 8, texto: 'passou da franquia' }}
                        formatar={(v) => `${v}h`}
                        aoEscolher={(i) => setMesEscolhido(MESES[i] ?? null)}
                        acao={(i) => (
                            <BotaoTexto
                                className="text-acento-texto underline-offset-4 hover:underline"
                                onPress={() => setMesEscolhido(MESES[i] ?? null)}
                            >
                                Ver {MESES[i]}
                            </BotaoTexto>
                        )}
                    />
                    <p aria-live="polite" className="mt-2 text-sm text-suave">
                        {mesEscolhido ? `Mês escolhido: ${mesEscolhido}` : 'Nenhum mês escolhido'}
                    </p>
                </div>
                <div className="rounded-couro border border-linha bg-superficie p-4">
                    <Grafico
                        nome="Horas por cliente no mês"
                        orientacao="horizontal"
                        empilhado
                        rotulos={HORAS_POR_CLIENTE.rotulos}
                        series={HORAS_POR_CLIENTE.series}
                        formatar={(v) => `${v}h`}
                    />
                </div>
            </section>
        </main>
    )
}

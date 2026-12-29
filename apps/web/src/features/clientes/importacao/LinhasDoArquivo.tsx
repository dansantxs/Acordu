import { useState } from 'react'
import { Label, Radio, RadioGroup } from 'react-aria-components'
import { Tabela, type ColunaTabela } from '@/shared/tabela/Tabela'
import { Paginacao } from '@/shared/ui/Paginacao'
import type { LinhaDoArquivo, SituacaoDaLinha, TipoImportacao } from './consultas'
import { quantos } from './textos'

const LINHAS_POR_PAGINA = 50

const SITUACOES: Record<SituacaoDaLinha, { rotulo: string; filtro: string; estilo: string }> = {
    NOVA: { rotulo: 'Novo', filtro: 'Novos', estilo: 'bg-verde-suave text-verde' },
    GRAVADA: { rotulo: 'Importado', filtro: 'Importados', estilo: 'bg-verde-suave text-verde' },
    JA_EXISTE: { rotulo: 'Já existe', filtro: 'Já existem', estilo: 'bg-trilho text-tinta/80' },
    COM_ERRO: { rotulo: 'Com erro', filtro: 'Com erro', estilo: 'bg-vermelho-suave text-vermelho' },
}

/** Valor que veio do arquivo: sempre texto, cortado na tela se for enorme (a célula aceita qualquer tamanho). */
function Valor({ children }: { children: string | null | undefined }) {
    if (!children) return <span className="text-suave">vazio</span>
    return <span className="line-clamp-3 [overflow-wrap:anywhere]">{children}</span>
}

function Detalhe({ linha }: { linha: LinhaDoArquivo }) {
    if (linha.situacao === 'COM_ERRO')
        return (
            <ul className="flex flex-col gap-1">
                {linha.erros.map((erro, i) => (
                    <li key={i}>
                        {erro.coluna && <span className="font-semibold">{erro.coluna}: </span>}
                        {erro.mensagem}
                    </li>
                ))}
            </ul>
        )
    if (linha.situacao !== 'JA_EXISTE') return null
    const existente = linha.clienteExistente
    return (
        <>
            {linha.motivo}
            {existente && (
                <span className="block text-suave">
                    Cadastrado como <span className="[overflow-wrap:anywhere]">{existente.nome}</span>
                    {!existente.ativo && ' (inativo)'}
                </span>
            )}
        </>
    )
}

/**
 * As linhas do arquivo com a situação de cada uma, na prévia e no resultado. A resposta já trouxe todas: o filtro e a
 * página recortam aqui e ficam no estado da tela, porque recarregar perde o arquivo de qualquer modo (design do F21, D12).
 */
export function LinhasDoArquivo({
    tipo,
    linhas,
    situacoes,
}: {
    tipo: TipoImportacao
    linhas: LinhaDoArquivo[]
    /** As que esta etapa pode ter, na ordem do filtro. */
    situacoes: SituacaoDaLinha[]
}) {
    const [situacao, setSituacao] = useState<SituacaoDaLinha | 'TODAS'>('TODAS')
    const [pagina, setPagina] = useState(1)
    const filtradas = situacao === 'TODAS' ? linhas : linhas.filter((l) => l.situacao === situacao)
    const opcoes = [
        { id: 'TODAS', rotulo: 'Todas', total: linhas.length },
        ...situacoes.map((s) => ({
            id: s,
            rotulo: SITUACOES[s].filtro,
            total: linhas.filter((l) => l.situacao === s).length,
        })),
    ]
    const colunas: ColunaTabela<LinhaDoArquivo>[] = [
        { id: 'numero', rotulo: 'Linha', fixa: true, classe: 'tabular-nums', celula: (l) => String(l.numero) },
        {
            id: 'nome',
            rotulo: tipo === 'clientes' ? 'Nome' : 'Contato',
            fixa: true,
            classe: 'min-w-40',
            celula: (l) => <Valor>{l.nome}</Valor>,
        },
        ...(tipo === 'contatos'
            ? [
                  {
                      id: 'cliente',
                      rotulo: 'Cliente',
                      classe: 'min-w-40',
                      celula: (l: LinhaDoArquivo) =>
                          l.cliente ? <Valor>{l.cliente}</Valor> : <span className="text-suave">não identificado</span>,
                  },
              ]
            : []),
        {
            id: 'situacao',
            rotulo: 'Situação',
            celula: (l) => (
                <span
                    className={`rounded-couro px-1.5 py-0.5 text-xs whitespace-nowrap ${SITUACOES[l.situacao].estilo}`}
                >
                    {SITUACOES[l.situacao].rotulo}
                </span>
            ),
        },
        { id: 'detalhe', rotulo: 'O que houve', classe: 'min-w-72', celula: (l) => <Detalhe linha={l} /> },
    ]
    return (
        <div className="flex flex-col gap-3">
            <RadioGroup
                value={situacao}
                onChange={(v) => {
                    setSituacao(v as SituacaoDaLinha | 'TODAS')
                    setPagina(1)
                }}
                orientation="horizontal"
                className="flex flex-wrap items-center gap-x-3 gap-y-1"
            >
                <Label className="text-sm font-semibold">Mostrar</Label>
                <div className="flex w-fit flex-wrap gap-1 rounded-couro bg-trilho p-1">
                    {opcoes.map((o) => (
                        <Radio key={o.id} value={o.id} className={ESTILO_OPCAO}>
                            {o.rotulo} ({o.total.toLocaleString('pt-BR')})
                        </Radio>
                    ))}
                </div>
            </RadioGroup>
            <Tabela
                nome="Linhas do arquivo"
                colunas={colunas}
                linhas={filtradas.slice((pagina - 1) * LINHAS_POR_PAGINA, pagina * LINHAS_POR_PAGINA)}
                chave="numero"
                ordem={null}
                aoOrdenar={() => {}}
                total={quantos(filtradas.length, 'linha', 'linhas')}
                pagina={{ atual: pagina, de: Math.ceil(filtradas.length / LINHAS_POR_PAGINA) }}
                vazio="Nenhuma linha nesta situação."
            />
            <Paginacao pagina={pagina} tamanhoPagina={LINHAS_POR_PAGINA} total={filtradas.length} aoMudar={setPagina} />
        </div>
    )
}

export const ESTILO_OPCAO =
    'cursor-default rounded-couro px-3 py-1 text-sm text-tinta/80 outline-none data-[disabled]:opacity-60 data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[selected]:bg-superficie data-[selected]:font-semibold data-[selected]:text-tinta data-[selected]:shadow-sm'

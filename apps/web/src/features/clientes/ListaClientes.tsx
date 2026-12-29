import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { useEffect, useRef, useState } from 'react'
import { Input, SearchField, Switch } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { consultaEquipe } from '@/shared/equipe/consultaEquipe'
import { formatarDocumento } from '@/shared/format/mascaras'
import { useAtrasado } from '@/shared/hooks/useAtrasado'
import { ordemDaTabela, ordemDoEndereco } from '@/shared/listagens/ordem'
import { useColunasEscolhidas } from '@/shared/tabela/colunasEscolhidas'
import { useExportacao } from '@/shared/tabela/exportacao'
import { Tabela, type ColunaTabela } from '@/shared/tabela/Tabela'
import { CampoSelecao } from '@/shared/ui/CampoSelecao'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { EstadoVazio } from '@/shared/ui/EstadoVazio'
import { Icone } from '@/shared/ui/Icone'
import { Pagina } from '@/shared/ui/Pagina'
import { Paginacao } from '@/shared/ui/Paginacao'
import {
    consultaClientes,
    consultaEtiquetas,
    exportarClientes,
    ORDENS_CLIENTES,
    TAMANHO_PAGINA,
    type ClienteResumo,
    type ColunaClientes,
    type FiltrosClientes,
} from './consultas'
import { Etiquetas } from './Etiquetas'
import { JanelaCliente } from './JanelaCliente'

/**
 * Lista de clientes (F19h): a `Tabela` das listagens, com a ordem por Nome e os filtros de Responsável e Etiquetas no
 * cabeçalho; a busca e "Mostrar inativos" ficam acima. Tudo no endereço (`?busca=&inativos=&etiqueta=&responsavel=
 * &ordem=&pagina=`); as colunas escolhidas ficam no navegador e a exportação leva a lista inteira.
 */
export function ListaClientes({ perfil, filtros }: { perfil: Perfil; filtros: FiltrosClientes }) {
    const navegar = useNavigate()
    const [texto, setTexto] = useState(filtros.busca ?? '')
    const busca = useAtrasado(texto.trim())
    const lista = useQuery(consultaClientes(filtros))
    const etiquetas = useQuery(consultaEtiquetas)
    const equipe = useQuery(consultaEquipe)
    const filtrar = (mudanca: Partial<FiltrosClientes>) =>
        void navegar({ to: '/clientes', search: (atual) => ({ ...atual, ...mudanca, pagina: undefined }) })
    const podeGerenciar = pode(perfil, 'cliente.gerenciar')
    // A janela de novo cliente abre pelo endereço (`?novo=1`), para o Ctrl+K chegar com ela aberta.
    const novo = Boolean(filtros.novo) && podeGerenciar
    const setNovo = (aberta: boolean) =>
        void navegar({
            to: '/clientes',
            search: (atual) => ({ ...atual, novo: aberta || undefined }),
            replace: !aberta,
        })

    // A busca digitada vai para o endereço (sem empilhar no histórico) e volta para a primeira página. Só quando a
    // busca digitada muda: "Limpar filtros" apaga o endereço antes de o texto atrasado chegar a vazio.
    const buscaAnterior = useRef(busca)
    useEffect(() => {
        if (busca === buscaAnterior.current) return
        buscaAnterior.current = busca
        if (busca === (filtros.busca ?? '')) return
        void navegar({
            to: '/clientes',
            search: { ...filtros, busca: busca || undefined, pagina: undefined },
            replace: true,
        })
    }, [busca, filtros, navegar])

    const filtrando = Boolean(filtros.busca || filtros.etiqueta || filtros.responsavel)
    // "Limpar filtros" tira a busca e os filtros de coluna; "Mostrar inativos" (a visão) e a ordem ficam (F19-14).
    const limparFiltros = () => {
        setTexto('')
        filtrar({ busca: undefined, etiqueta: undefined, responsavel: undefined })
    }
    const nomeDe = new Map((equipe.data ?? []).map((p) => [p.id, p.nome]))
    // Colunas de hoje (design do F19, §1.2): ordena por Nome; Responsável e Etiquetas filtram pelo cabeçalho, com a
    // regra de hoje (responsável interno; uma etiqueta, grafia exata).
    const colunas: ColunaTabela<ClienteResumo>[] = [
        {
            id: 'nome',
            rotulo: 'Nome',
            fixa: true,
            ordenavel: true,
            celula: (cliente) => (
                <>
                    <Link to="/clientes/$id" params={{ id: cliente.id }} className="font-semibold hover:underline">
                        {cliente.nome}
                    </Link>
                    {!cliente.ativo && (
                        <span className="ml-2 rounded-couro bg-trilho px-1.5 py-0.5 text-xs text-tinta/80">
                            inativo
                        </span>
                    )}
                    {cliente.exemplo && (
                        <span className="ml-2 rounded-couro bg-acento-suave px-1.5 py-0.5 text-xs text-acento-texto">
                            exemplo
                        </span>
                    )}
                    {cliente.razaoSocial && cliente.razaoSocial !== cliente.nome && (
                        <span className="block text-xs text-suave">{cliente.razaoSocial}</span>
                    )}
                </>
            ),
        },
        {
            id: 'documento',
            rotulo: 'Documento',
            largura: 'sm',
            classe: 'text-suave tabular-nums',
            celula: (cliente) => (cliente.documento ? formatarDocumento(cliente.documento) : '—'),
        },
        {
            id: 'responsavel',
            rotulo: 'Responsável',
            largura: 'md',
            classe: 'text-suave',
            filtro: {
                resumo: filtros.responsavel ? (nomeDe.get(filtros.responsavel) ?? 'pessoa escolhida') : undefined,
                conteudo: (fechar) => (
                    <CampoSelecao
                        rotulo="Responsável"
                        opcoes={(equipe.data ?? []).map((p) => ({ id: p.id, rotulo: p.nome }))}
                        valor={filtros.responsavel ?? null}
                        aoMudar={(r) => {
                            filtrar({ responsavel: r ?? undefined })
                            fechar()
                        }}
                        vazio="Qualquer responsável"
                        autoFocus
                    />
                ),
            },
            celula: (cliente) => cliente.responsavel?.nome ?? '—',
        },
        {
            id: 'etiquetas',
            rotulo: 'Etiquetas',
            largura: 'lg',
            filtro: {
                resumo: filtros.etiqueta,
                conteudo: (fechar) => (
                    <CampoSelecao
                        rotulo="Etiqueta"
                        opcoes={(etiquetas.data ?? []).map((e) => ({ id: e, rotulo: e }))}
                        valor={filtros.etiqueta ?? null}
                        aoMudar={(e) => {
                            filtrar({ etiqueta: e ?? undefined })
                            fechar()
                        }}
                        vazio="Todas as etiquetas"
                        autoFocus
                    />
                ),
            },
            celula: (cliente) => <Etiquetas etiquetas={cliente.etiquetas} />,
        },
    ]
    const escolha = useColunasEscolhidas('clientes', perfil.usuarioId, colunas)
    const exportacao = useExportacao('clientes', perfil.tenant.fusoHorario, () =>
        exportarClientes(filtros, escolha.noArquivo as ColunaClientes[]),
    )
    return (
        <Pagina
            ajuda="clientes"
            titulo="Clientes"
            acoes={
                podeGerenciar && (
                    <div className="flex flex-wrap gap-2">
                        <LinkImportar />
                        <Botao grava onPress={() => setNovo(true)}>
                            <Icone nome="mais" />
                            Novo cliente
                        </Botao>
                    </div>
                )
            }
        >
            <div className="flex flex-wrap items-center gap-4">
                <SearchField
                    aria-label="Buscar clientes"
                    value={texto}
                    onChange={setTexto}
                    className="flex min-w-64 flex-1 items-center gap-2 rounded-couro border border-linha bg-superficie px-3"
                >
                    <Icone nome="busca" className="size-4 text-suave" />
                    <Input
                        placeholder="Buscar por nome, razão social ou documento"
                        className="w-full bg-transparent py-2 outline-none placeholder:text-suave [&::-webkit-search-cancel-button]:hidden"
                    />
                </SearchField>
                <Switch
                    isSelected={Boolean(filtros.inativos)}
                    onChange={(ligado) =>
                        void navegar({
                            to: '/clientes',
                            search: { ...filtros, inativos: ligado || undefined, pagina: undefined },
                        })
                    }
                    className="group flex items-center gap-2 text-sm"
                >
                    <span className="h-5 w-9 rounded-full bg-trilho p-0.5 transition group-data-[selected]:bg-acento">
                        <span className="block size-4 rounded-full bg-superficie shadow transition group-data-[selected]:translate-x-4" />
                    </span>
                    Mostrar inativos
                </Switch>
            </div>

            {lista.isPending ? (
                <p className="text-sm text-suave">Carregando…</p>
            ) : lista.isError ? (
                <Alerta>{mensagemDeErro(lista.error)}</Alerta>
            ) : (
                <Tabela
                    nome="Clientes"
                    colunas={colunas}
                    linhas={lista.data.itens}
                    chave="id"
                    ordem={ordemDaTabela(filtros.ordem, ORDENS_CLIENTES)}
                    aoOrdenar={(o) => filtrar({ ordem: ordemDoEndereco(o, ORDENS_CLIENTES) })}
                    total={`${Number(lista.data.total)} ${Number(lista.data.total) === 1 ? 'cliente' : 'clientes'}`}
                    pagina={{ atual: filtros.pagina ?? 1, de: Math.ceil(Number(lista.data.total) / TAMANHO_PAGINA) }}
                    limparFiltros={filtrando ? limparFiltros : undefined}
                    ocultas={escolha.ocultas}
                    mostradas={escolha.mostradas}
                    aoMudarOcultas={escolha.aoMudarOcultas}
                    restaurarColunas={escolha.restaurarColunas}
                    exportar={exportacao}
                    vazio={
                        filtrando ? (
                            <EstadoVazio titulo="Nenhum cliente encontrado">
                                Confira a busca ou tente outra parte do nome.
                            </EstadoVazio>
                        ) : (
                            <EstadoVazio
                                titulo="Nenhum cliente ainda"
                                acao={
                                    podeGerenciar && (
                                        <div className="flex flex-wrap gap-2">
                                            <Botao grava onPress={() => setNovo(true)}>
                                                Cadastrar o primeiro cliente
                                            </Botao>
                                            <LinkImportar rotulo="Importar de uma planilha" />
                                        </div>
                                    )
                                }
                            >
                                Cada solicitação, contrato e projeto pertence a um cliente. Comece por aqui.
                            </EstadoVazio>
                        )
                    }
                />
            )}

            {lista.data && (
                <Paginacao
                    pagina={filtros.pagina ?? 1}
                    tamanhoPagina={TAMANHO_PAGINA}
                    total={Number(lista.data.total)}
                />
            )}

            <JanelaCliente
                aberta={novo}
                aoMudar={setNovo}
                aoSalvar={(cliente) => void navegar({ to: '/clientes/$id', params: { id: cliente.id } })}
            />
        </Pagina>
    )
}

/**
 * Leva à importação por CSV (F21-59). É link, e não `<Botao grava>`, também na empresa só leitura: o modelo e a prévia
 * são leitura, e lá só o botão de confirmar fica indisponível.
 */
function LinkImportar({ rotulo = 'Importar' }: { rotulo?: string }) {
    return (
        <Link
            to="/clientes/importar"
            className="inline-flex items-center justify-center rounded-couro border border-linha bg-superficie px-4 py-2 text-sm font-semibold text-tinta hover:bg-trilho"
        >
            {rotulo}
        </Link>
    )
}

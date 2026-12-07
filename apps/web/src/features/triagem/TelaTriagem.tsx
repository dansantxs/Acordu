import { useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { dataHora } from '@/shared/format/prazo'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { EstadoVazio } from '@/shared/ui/EstadoVazio'
import { Pagina } from '@/shared/ui/Pagina'
import { Paginacao } from '@/shared/ui/Paginacao'
import { consultaTriagem, MOTIVO_TRIAGEM, TAMANHO_PAGINA, type FiltrosTriagem } from './consultas'

/**
 * Triagem dos e-mails não identificados (RF-SOL-15; F15-71): os e-mails que chegaram ao endereço da empresa e não
 * abriram solicitação sozinhos, do mais novo, com o motivo. O assunto abre o detalhe em painel, com as ações (F15o).
 */
export function TelaTriagem({ perfil, filtros }: { perfil: Perfil; filtros: FiltrosTriagem }) {
    const lista = useQuery(consultaTriagem(filtros))
    const fuso = perfil.tenant.fusoHorario

    return (
        <Pagina ajuda="triagem" titulo="Triagem" contexto="E-mails que não abriram solicitação sozinhos">
            {lista.isPending ? (
                <p className="text-sm text-suave">Carregando…</p>
            ) : lista.isError ? (
                <Alerta>{mensagemDeErro(lista.error)}</Alerta>
            ) : lista.data.itens.length === 0 ? (
                <EstadoVazio titulo="Nenhum e-mail na triagem">
                    Quando chega ao endereço da empresa um e-mail de quem não é contato de um cliente (ou que não dá
                    para atribuir a um só), ele espera aqui, por até 30 dias, em vez de abrir uma solicitação.
                </EstadoVazio>
            ) : (
                <div className="overflow-x-auto rounded-couro border border-linha bg-superficie">
                    <table className="w-full text-sm">
                        <thead className="border-b border-linha text-left text-xs text-suave">
                            <tr>
                                <th className="px-4 py-2.5 font-semibold">De</th>
                                <th className="px-4 py-2.5 font-semibold">Assunto</th>
                                <th className="hidden px-4 py-2.5 font-semibold md:table-cell">Motivo</th>
                                <th className="px-4 py-2.5 font-semibold">Chegou</th>
                            </tr>
                        </thead>
                        <tbody>
                            {lista.data.itens.map((item) => (
                                <tr key={item.id} className="border-b border-linha last:border-0">
                                    <td className="px-4 py-2.5">
                                        <span className="block font-semibold">
                                            {item.remetenteNome ?? item.remetenteEmail ?? 'Remetente sem endereço'}
                                        </span>
                                        {item.remetenteNome && item.remetenteEmail && (
                                            <span className="text-xs text-suave">{item.remetenteEmail}</span>
                                        )}
                                    </td>
                                    <td className="px-4 py-2.5">
                                        <Link
                                            to="/triagem/$id"
                                            params={{ id: item.id }}
                                            search={(atual: FiltrosTriagem) => atual}
                                            data-triagem={item.id}
                                            className="block text-acento-texto underline-offset-4 hover:underline"
                                        >
                                            {item.assunto ?? '(sem assunto)'}
                                        </Link>
                                        {Number(item.quantidadeAnexos) > 0 && (
                                            <span className="text-xs text-suave">
                                                {Number(item.quantidadeAnexos) === 1
                                                    ? '1 anexo'
                                                    : `${Number(item.quantidadeAnexos)} anexos`}
                                            </span>
                                        )}
                                        <span className="block text-xs text-suave md:hidden">
                                            {MOTIVO_TRIAGEM[item.motivo]}
                                        </span>
                                    </td>
                                    <td className="hidden px-4 py-2.5 md:table-cell">
                                        <span className="rounded-couro bg-trilho px-2 py-0.5 text-xs whitespace-nowrap">
                                            {MOTIVO_TRIAGEM[item.motivo]}
                                        </span>
                                    </td>
                                    <td className="px-4 py-2.5 whitespace-nowrap text-suave">
                                        {dataHora(item.recebidoEm, fuso)}
                                    </td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            )}

            {lista.data && (
                <Paginacao
                    pagina={filtros.pagina ?? 1}
                    tamanhoPagina={TAMANHO_PAGINA}
                    total={Number(lista.data.total)}
                />
            )}
        </Pagina>
    )
}

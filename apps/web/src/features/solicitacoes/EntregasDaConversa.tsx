import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Button } from 'react-aria-components'
import { baixarAnexo, tamanhoLegivel } from '@/shared/anexos/anexos'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisar, avisarErro, avisarFalha } from '@/shared/avisos/avisos'
import { dataHora, dataHoraComAno } from '@/shared/format/prazo'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao, BotaoTexto } from '@/shared/ui/Botao'
import { Icone } from '@/shared/ui/Icone'
import { Janela } from '@/shared/ui/Janela'
import {
    consultaEntrega,
    desmarcarEntrega,
    marcarEntrega,
    type AnexoConversa,
    type Entrega,
    type EntregaNaConversa,
    type ViaLeitura,
} from './consultas'

/**
 * Anexos da conversa da equipe com a entrega formal (F17g; RF-POR-10, design do F17 §1.2): o selo "Entrega" com quem
 * marcou e a situação, as ações de marcar e desmarcar e a janela com as leituras. Anexo que não é entrega (nunca foi ou
 * foi desmarcado) aparece como qualquer arquivo (F17-33).
 */
export function AnexosDaConversa({
    anexos,
    solicitacaoId,
    fuso,
    podeMarcar,
}: {
    anexos: AnexoConversa[]
    solicitacaoId: string
    fuso: string
    /**
     * `solicitacao.comentar`, numa resposta da equipe ao cliente, com a conversa aberta: as ações aparecem. A API confere
     * de novo (403, 422 e 409).
     */
    podeMarcar: boolean
}) {
    const [detalhe, setDetalhe] = useState<AnexoConversa | null>(null)
    if (anexos.length === 0) return null
    return (
        <>
            <ul aria-label="Anexos" className="flex flex-wrap gap-2">
                {anexos.map((a) => (
                    <li key={a.id} className={a.entrega ? 'flex basis-full flex-col gap-1' : undefined}>
                        <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
                            <Button
                                onPress={() => void baixarAnexo(a.id).catch(avisarErro)}
                                className="group flex items-center gap-2 rounded-couro border border-linha bg-superficie px-2 py-1 text-xs hover:bg-trilho"
                            >
                                <Icone nome="clipe" className="size-3.5" />
                                <span className="max-w-56 truncate">{a.nomeArquivo}</span>
                                <span className="text-suave group-hover:text-tinta/80">
                                    {tamanhoLegivel(Number(a.tamanhoBytes))}
                                </span>
                            </Button>
                            {a.entrega && (
                                <span className="rounded-full border border-acento px-1.5 text-xs leading-4 font-semibold text-acento-texto">
                                    Entrega<span className="sr-only"> formal</span>
                                </span>
                            )}
                            <Acoes
                                anexo={a}
                                solicitacaoId={solicitacaoId}
                                podeMarcar={podeMarcar}
                                aoVerDetalhe={() => setDetalhe(a)}
                            />
                        </div>
                        {a.entrega && <SituacaoNaConversa entrega={a.entrega} fuso={fuso} />}
                    </li>
                ))}
            </ul>
            <JanelaEntrega anexo={detalhe} fuso={fuso} aoFechar={() => setDetalhe(null)} />
        </>
    )
}

/** "pelo link": a leitura saiu da sessão do link da solicitação, em nome do contato do link (pergunta 3 do F17). */
const VIA: Record<ViaLeitura, string> = { PORTAL: 'Portal', LINK: 'Link da solicitação' }

/** "lida em 05/12 14:30 por Marta Souza" (a primeira leitura) ou "não lida" (F17-29), no fuso da empresa. */
function SituacaoNaConversa({ entrega: e, fuso }: { entrega: EntregaNaConversa; fuso: string }) {
    const leitura = e.primeiraLeitura
    return (
        <p className="flex flex-wrap gap-x-2 text-xs text-suave">
            <span>
                enviada em <time dateTime={e.enviadaEm}>{dataHora(e.enviadaEm, fuso)}</time>
            </span>
            <span>· marcada por {e.marcadaPor.nome || 'pessoa removida'}</span>
            {leitura ? (
                <span className="font-semibold text-verde">
                    · lida em <time dateTime={leitura.em}>{dataHora(leitura.em, fuso)}</time> por {leitura.contato.nome}
                    {leitura.via === 'LINK' && ', pelo link'}
                </span>
            ) : (
                <span className="font-semibold text-ambar-texto">· não lida</span>
            )}
        </p>
    )
}

function Acoes({
    anexo: a,
    solicitacaoId,
    podeMarcar,
    aoVerDetalhe,
}: {
    anexo: AnexoConversa
    solicitacaoId: string
    podeMarcar: boolean
    aoVerDetalhe: () => void
}) {
    const consultas = useQueryClient()
    const [ocupada, setOcupada] = useState(false)

    async function executar(acao: 'marcar' | 'desmarcar') {
        setOcupada(true)
        try {
            if (acao === 'marcar') {
                const entrega = await marcarEntrega(a.id)
                consultas.setQueryData(consultaEntrega(a.id).queryKey, entrega)
                avisar(`${a.nomeArquivo} marcado como entrega formal.`, { desfazer: () => executar('desmarcar') })
            } else {
                await desmarcarEntrega(a.id)
                consultas.removeQueries({ queryKey: consultaEntrega(a.id).queryKey })
                avisar(`${a.nomeArquivo} não é mais entrega formal.`, { desfazer: () => executar('marcar') })
            }
        } catch (erro) {
            const texto = mensagemDaEntrega(erro)
            if (texto) avisarFalha(texto)
            else avisarErro(erro)
        } finally {
            setOcupada(false)
            // Também no erro: a entrega pode ter sido lida, desmarcada ou a solicitação encerrada com a tela aberta.
            await consultas.invalidateQueries({ queryKey: ['solicitacoes', 'interacoes', solicitacaoId] })
        }
    }

    const classe = 'text-xs text-acento-texto underline-offset-4 hover:underline'
    return (
        <>
            {a.entrega && (
                <BotaoTexto
                    onPress={aoVerDetalhe}
                    aria-label={`Leituras da entrega ${a.nomeArquivo}`}
                    className={classe}
                >
                    Leituras
                </BotaoTexto>
            )}
            {podeMarcar && !a.entrega && (
                <BotaoTexto
                    grava
                    isDisabled={ocupada}
                    onPress={() => void executar('marcar')}
                    aria-label={`Marcar ${a.nomeArquivo} como entrega`}
                    className={classe}
                >
                    Marcar como entrega
                </BotaoTexto>
            )}
            {/* Depois de lida, a marca é prova e não some (F17-04): sem "Desmarcar". */}
            {podeMarcar && a.entrega && !a.entrega.primeiraLeitura && (
                <BotaoTexto
                    grava
                    isDisabled={ocupada}
                    onPress={() => void executar('desmarcar')}
                    aria-label={`Desmarcar a entrega ${a.nomeArquivo}`}
                    className={classe}
                >
                    Desmarcar
                </BotaoTexto>
            )}
        </>
    )
}

/** Os erros próprios da entrega (contrato §7 e §13) com o texto da tela; os demais seguem a mensagem da API. */
export function mensagemDaEntrega(erro: unknown): string | null {
    if (!(erro instanceof ErroApi)) return null
    if (erro.status === 409 && erro.tipo === 'entrega-lida')
        return 'O cliente já abriu este arquivo: a entrega não pode mais ser desmarcada.'
    if (erro.status === 409 && erro.tipo === 'solicitacao-encerrada')
        return 'A solicitação foi encerrada: não dá mais para marcar nem desmarcar entregas.'
    if (erro.status === 422 && erro.tipo === 'entrega-nao-permitida')
        return 'Só um arquivo enviado pela equipe numa resposta ao cliente pode ser entrega formal.'
    if (erro.status === 404) return 'Este arquivo não é mais uma entrega formal.'
    return null
}

/** Detalhe da entrega (F17-30): cada contato que leu, por onde, a primeira e a última leitura, da primeira para a última. */
function JanelaEntrega({ anexo, fuso, aoFechar }: { anexo: AnexoConversa | null; fuso: string; aoFechar: () => void }) {
    return (
        <Janela
            titulo="Entrega formal"
            aberta={anexo !== null}
            aoMudar={(aberta) => {
                if (!aberta) aoFechar()
            }}
            larga
        >
            {anexo && <DetalheEntrega anexoId={anexo.id} fuso={fuso} />}
            <div className="flex justify-end">
                <Botao variante="secundario" onPress={aoFechar}>
                    Fechar
                </Botao>
            </div>
        </Janela>
    )
}

function DetalheEntrega({ anexoId, fuso }: { anexoId: string; fuso: string }) {
    const entrega = useQuery(consultaEntrega(anexoId))
    if (entrega.isPending) return <p className="text-sm text-suave">Carregando…</p>
    if (entrega.isError) return <Alerta>{mensagemDaEntrega(entrega.error) ?? mensagemDeErro(entrega.error)}</Alerta>
    return <Leituras entrega={entrega.data} fuso={fuso} />
}

function Leituras({ entrega: e, fuso }: { entrega: Entrega; fuso: string }) {
    const quando = (instante: string) => <time dateTime={instante}>{dataHoraComAno(instante, fuso)}</time>
    // A API já manda pela primeira leitura; ordenar aqui garante a ordem do F17-30 mesmo se isso mudar.
    const leituras = [...e.leituras].sort((a, b) => Date.parse(a.primeiraEm) - Date.parse(b.primeiraEm))
    return (
        <div className="flex flex-col gap-4 text-sm">
            <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
                <dt className="text-suave">Arquivo</dt>
                <dd className="break-words">{e.nomeArquivo}</dd>
                <dt className="text-suave">Enviada em</dt>
                <dd>{quando(e.enviadaEm)}</dd>
                <dt className="text-suave">Marcada</dt>
                <dd>
                    {quando(e.marcadaEm)} por {e.marcadaPor.nome || 'pessoa removida'}
                </dd>
                <dt className="text-suave">Situação</dt>
                <dd className={e.primeiraLeitura ? 'font-semibold text-verde' : 'font-semibold text-ambar-texto'}>
                    {e.primeiraLeitura ? 'Lida' : 'Não lida'}
                </dd>
            </dl>
            <p className="text-xs text-suave">
                “Lida” quer dizer que o contato abriu ou baixou o arquivo pelo portal ou pelo link da solicitação. Não
                dá para saber se ele leu o conteúdo. Quem abre pelo link aparece com o nome do contato para quem o link
                foi gerado.
            </p>
            {leituras.length === 0 ? (
                <p className="text-suave">Nenhum contato abriu este arquivo ainda.</p>
            ) : (
                <div className="overflow-x-auto rounded-couro border border-linha">
                    <table className="w-full text-sm">
                        <caption className="sr-only">Leituras, da primeira para a última</caption>
                        <thead className="border-b border-linha text-left text-xs text-suave">
                            <tr>
                                <th className="px-3 py-2 font-semibold">Contato</th>
                                <th className="px-3 py-2 font-semibold">Por onde</th>
                                <th className="px-3 py-2 font-semibold">Primeira leitura</th>
                                <th className="px-3 py-2 font-semibold">Última leitura</th>
                            </tr>
                        </thead>
                        <tbody>
                            {leituras.map((l) => (
                                <tr key={`${l.contato.id}-${l.via}`} className="border-b border-linha last:border-0">
                                    <td className="px-3 py-2">{l.contato.nome}</td>
                                    <td className="px-3 py-2">{VIA[l.via]}</td>
                                    <td className="px-3 py-2 whitespace-nowrap">{quando(l.primeiraEm)}</td>
                                    <td className="px-3 py-2 whitespace-nowrap">{quando(l.ultimaEm)}</td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            )}
        </div>
    )
}

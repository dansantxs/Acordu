import { useIsMutating, useMutation, useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { useEffect, useRef, useState } from 'react'
import { FileTrigger, Label, Radio, RadioGroup } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { ErroApi } from '@/shared/api/problema'
import { baixarArquivo } from '@/shared/app/baixarArquivo'
import { avisar, avisarErro, avisarFalha } from '@/shared/avisos/avisos'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { EstadoVazio } from '@/shared/ui/EstadoVazio'
import { Pagina } from '@/shared/ui/Pagina'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import {
    buscarModelo,
    confirmarImportacao,
    copiarArquivo,
    csvDasRecusadas,
    preverImportacao,
    type Previa,
    type Resultado,
    type TipoImportacao,
} from './consultas'
import { ESTILO_OPCAO, LinhasDoArquivo } from './LinhasDoArquivo'
import { aoMudarDeSessao, donoDe, fecharAoMudarDeSessao, sessaoDeAgora } from './sessaoDaImportacao'
import {
    daParaRepetir,
    falhouEmOutraEmpresa,
    mensagemDaConfirmacao,
    mensagemDaPrevia,
    motivoSemNovas,
    quantosDoTipo,
    resumoDaPrevia,
    resumoDoResultado,
    SESSAO_ACABOU,
    terminouEmOutraEmpresa,
} from './textos'

/** Uma importação do começo ao fim: a prévia só vale para este tipo e esta cópia do arquivo. */
interface ArquivoConferido {
    tipo: TipoImportacao
    copia: Blob
    previa: Previa
}

const CHAVE_DA_CONFIRMACAO = ['clientes', 'importar']

const ehSessaoAcabada = (erro: unknown) => erro instanceof ErroApi && erro.status === 401

const baixarRecusadas = (tipo: TipoImportacao, base64: string) =>
    baixarArquivo(csvDasRecusadas(base64), tipo === 'clientes' ? 'clientes-recusados.csv' : 'contatos-recusados.csv')

/**
 * Importar clientes e contatos por CSV (F21f, RF-CLI-09 a RF-CLI-11): a escolha do que importar, o modelo, o arquivo, a
 * prévia e o resultado, numa página só. Nada é gravado antes de a pessoa confirmar a prévia.
 */
export function TelaImportacao({ perfil }: { perfil: Perfil }) {
    // A prévia e o resultado são de uma empresa e vivem no estado da tela, que o cache limpo na troca não alcança. A
    // `key` recomeça a tela já na troca da sessão, sem esperar o perfil da empresa nova chegar.
    const [trocas, setTrocas] = useState(0)
    useEffect(() => aoMudarDeSessao(() => setTrocas((n) => n + 1)), [])
    return (
        <Pagina
            ajuda="clientes"
            titulo="Importar clientes e contatos"
            contexto={
                <Link to="/clientes" className="hover:underline">
                    Clientes
                </Link>
            }
        >
            {pode(perfil, 'cliente.gerenciar') ? (
                <Importacao key={`${perfil.usuarioId}|${perfil.tenant.id}|${trocas}`} perfil={perfil} />
            ) : (
                <EstadoVazio titulo="Sem acesso à importação">
                    Seu papel não permite cadastrar clientes. Fale com quem administra a conta.
                </EstadoVazio>
            )}
        </Pagina>
    )
}

function Importacao({ perfil }: { perfil: Perfil }) {
    const dono = donoDe(perfil)
    const consultas = useQueryClient()
    const [tipo, setTipo] = useState<TipoImportacao>('clientes')
    const [escolhido, setEscolhido] = useState<File | null>(null)
    const pedido = useRef<AbortController | null>(null)
    const montada = useRef(false)

    // Cada escolha descarta a anterior: a mutação só guarda o último pedido, então a resposta atrasada de outro arquivo
    // (ou do outro tipo) nunca aparece como se fosse deste (F21-64). `networkMode`: sem rede, falha na hora, em vez de
    // esperar a conexão e enviar sozinha depois.
    const previa = useMutation({
        networkMode: 'always',
        gcTime: 0,
        mutationFn: async (p: {
            tipo: TipoImportacao
            arquivo: File
            sinal: AbortSignal
        }): Promise<ArquivoConferido> => {
            const copia = await copiarArquivo(p.arquivo)
            return { tipo: p.tipo, copia, previa: await preverImportacao(dono, p.tipo, copia, p.sinal) }
        },
        // O app vai para o login e esta tela some: a explicação vai no aviso, que fica.
        onError: (erro) => {
            if (ehSessaoAcabada(erro)) avisarFalha(SESSAO_ACABOU)
        },
    })
    const confirmacao = useMutation({
        networkMode: 'always',
        gcTime: 0,
        mutationKey: CHAVE_DA_CONFIRMACAO,
        mutationFn: async ({ tipo, copia }: ArquivoConferido) => {
            // Fechar ou recarregar a aba com o pedido no ar: o navegador pergunta antes, em qualquer tela do app.
            const segurar = (e: BeforeUnloadEvent) => e.preventDefault()
            window.addEventListener('beforeunload', segurar)
            try {
                return { tipo, resultado: await confirmarImportacao(dono, tipo, copia) }
            } finally {
                window.removeEventListener('beforeunload', segurar)
            }
        },
        // Quem saiu no meio não vê o resultado aqui: sabe pelo aviso como terminou.
        onSuccess: ({ tipo, resultado }) => {
            const agora = sessaoDeAgora(dono)
            if (agora === 'outra pessoa') return
            if (agora === 'outra empresa') {
                fecharAoMudarDeSessao(avisar(terminouEmOutraEmpresa(dono.empresa, tipo, resultado)))
                return
            }
            if (montada.current) return
            const { arquivoRecusadas } = resultado
            const aviso = avisar(
                `Importação terminada: ${resumoDoResultado(tipo, resultado)}`,
                arquivoRecusadas
                    ? {
                          acao: {
                              rotulo: 'Baixar recusadas',
                              executar: () => baixarRecusadas(tipo, arquivoRecusadas),
                          },
                          ateFechar: true,
                      }
                    : {},
            )
            fecharAoMudarDeSessao(aviso)
        },
        onError: (erro) => {
            if (ehSessaoAcabada(erro)) {
                avisarFalha(mensagemDaConfirmacao(erro))
                return
            }
            const agora = sessaoDeAgora(dono)
            if (agora === 'outra empresa') fecharAoMudarDeSessao(avisarFalha(falhouEmOutraEmpresa(dono.empresa, erro)))
            else if (agora === 'a mesma' && !montada.current) avisarFalha(mensagemDaConfirmacao(erro))
        },
        // Também no erro: sem a resposta, pode ter gravado. A ficha e os contatos ficam sob a mesma chave (F21-65). Em
        // outra empresa, o cache já é dela, e nada mudou lá.
        onSettled: () => {
            if (sessaoDeAgora(dono) === 'a mesma') void consultas.invalidateQueries({ queryKey: ['clientes'] })
        },
    })
    const envio = useEnvioUnico(confirmacao)
    const modelo = useMutation({
        mutationFn: async (tipo: TipoImportacao) => baixarArquivo(await buscarModelo(tipo), `modelo-${tipo}.csv`),
        onError: (erro) => {
            if (!ehSessaoAcabada(erro)) avisarErro(erro)
        },
    })

    useEffect(() => {
        montada.current = true
        return () => {
            montada.current = false
            pedido.current?.abort()
        }
    }, [])

    const importando = confirmacao.isPending
    // Quem saiu com a confirmação no ar e voltou: a anterior continua (o cache das mutações sai com a empresa).
    const anteriorNoAr = useIsMutating({ mutationKey: CHAVE_DA_CONFIRMACAO }) > 0 && !importando

    const descartar = () => {
        pedido.current?.abort()
        previa.reset()
        envio.limpar()
    }
    const conferir = (arquivo: File) => {
        descartar()
        setEscolhido(arquivo)
        pedido.current = new AbortController()
        previa.mutate({ tipo, arquivo, sinal: pedido.current.signal })
    }

    // "Importar outro arquivo" sai com o resultado: o foco vai ao começo, em vez de se perder.
    const comeco = useRef<HTMLHeadingElement>(null)
    const terminou = confirmacao.isSuccess
    const tinhaTerminado = useRef(false)
    useEffect(() => {
        if (tinhaTerminado.current && !terminou) comeco.current?.focus()
        tinhaTerminado.current = terminou
    }, [terminou])

    if (confirmacao.isSuccess)
        return (
            <ResultadoDaImportacao
                {...confirmacao.data}
                aoRecomecar={() => {
                    descartar()
                    setEscolhido(null)
                }}
            />
        )

    const conferido = previa.data
    return (
        <>
            <section
                aria-labelledby="importar-arquivo"
                className="flex flex-col gap-5 rounded-couro border border-linha bg-superficie p-5"
            >
                <h2
                    id="importar-arquivo"
                    ref={comeco}
                    tabIndex={-1}
                    className="self-start font-titulo text-xl font-semibold"
                >
                    Arquivo
                </h2>
                <RadioGroup
                    value={tipo}
                    onChange={(v) => {
                        descartar()
                        setEscolhido(null)
                        setTipo(v as TipoImportacao)
                    }}
                    isDisabled={importando}
                    orientation="horizontal"
                    className="flex flex-col gap-1"
                >
                    <Label className="text-sm font-semibold">O que importar</Label>
                    <div className="flex w-fit flex-wrap gap-1 rounded-couro bg-trilho p-1">
                        <Radio value="clientes" className={ESTILO_OPCAO}>
                            Clientes
                        </Radio>
                        <Radio value="contatos" className={ESTILO_OPCAO}>
                            Contatos
                        </Radio>
                    </div>
                </RadioGroup>
                <div className="max-w-prose text-sm text-suave">
                    <p>
                        Baixe o modelo, preencha na planilha e salve em CSV. Cada arquivo leva até 1.000 linhas e 2 MB.
                        Primeiro você vê uma prévia: nada é gravado antes de confirmar.
                    </p>
                    {tipo === 'contatos' && (
                        <p className="mt-2">
                            Cada contato entra num cliente já cadastrado, pelo documento ou pelo nome. Importe os
                            clientes antes.
                        </p>
                    )}
                </div>
                <div className="flex flex-wrap items-center gap-3">
                    <Botao variante="secundario" onPress={() => modelo.mutate(tipo)} isPending={modelo.isPending}>
                        {tipo === 'clientes' ? 'Baixar o modelo de clientes' : 'Baixar o modelo de contatos'}
                    </Botao>
                    <FileTrigger
                        acceptedFileTypes={['.csv', 'text/csv']}
                        onSelect={(lista) => {
                            const arquivo = lista?.[0]
                            if (arquivo) conferir(arquivo)
                        }}
                    >
                        <Botao variante={escolhido ? 'secundario' : 'primario'} isDisabled={importando}>
                            {escolhido ? 'Escolher outro arquivo' : 'Escolher o arquivo'}
                        </Botao>
                    </FileTrigger>
                    {escolhido && (
                        <p className="min-w-0 text-sm [overflow-wrap:anywhere]">
                            <span className="text-suave">Arquivo: </span>
                            {escolhido.name}
                        </p>
                    )}
                </div>
                {previa.isError && (
                    <div className="flex flex-col items-start gap-3">
                        <Alerta>{mensagemDaPrevia(previa.error)}</Alerta>
                        {escolhido && daParaRepetir(previa.error) && (
                            <Botao
                                variante="secundario"
                                onPress={() => {
                                    conferir(escolhido)
                                    // Este botão sai com o erro.
                                    comeco.current?.focus()
                                }}
                            >
                                Tentar de novo
                            </Botao>
                        )}
                    </div>
                )}
            </section>

            <div className="flex flex-col gap-4">
                {conferido && <h2 className="font-titulo text-xl font-semibold">Prévia</h2>}
                {/* Sempre na tela: o leitor só anuncia o que muda dentro de uma região que já existia (F21-67). */}
                <div aria-live="polite" className="flex max-w-prose flex-col gap-2">
                    {anteriorNoAr && (
                        <p className="text-sm text-suave">
                            A importação que você confirmou antes ainda está em andamento. Um aviso diz como terminou.
                        </p>
                    )}
                    {previa.isPending && <p className="text-sm text-suave">Conferindo o arquivo…</p>}
                    {conferido && (
                        <>
                            <p className="font-semibold">{resumoDaPrevia(conferido.tipo, conferido.previa)}</p>
                            {conferido.previa.novas === 0 && (
                                <p className="rounded-couro border border-ambar/40 bg-ambar-suave px-3 py-2 text-sm text-ambar-texto">
                                    {motivoSemNovas(conferido.tipo, conferido.previa)}
                                </p>
                            )}
                            {conferido.previa.novas > 0 && conferido.previa.comErro > 0 && (
                                <p className="text-sm text-suave">
                                    As linhas com erro ficam de fora. Baixe-as, corrija e envie só elas depois.
                                </p>
                            )}
                            {conferido.previa.colunasIgnoradas.length > 0 && (
                                <p className="text-sm text-suave [overflow-wrap:anywhere]">
                                    Colunas que não entram na importação: {conferido.previa.colunasIgnoradas.join(', ')}
                                    .
                                </p>
                            )}
                            {importando && (
                                <p className="text-sm text-suave">
                                    Importando… Se você sair desta tela, a importação continua, e um aviso diz como
                                    terminou.
                                </p>
                            )}
                        </>
                    )}
                </div>
                {conferido && (
                    <>
                        {confirmacao.isError && <Alerta>{mensagemDaConfirmacao(confirmacao.error)}</Alerta>}
                        <div className="flex flex-wrap gap-3">
                            {conferido.previa.novas > 0 && (
                                <Botao grava onPress={() => envio.enviar(conferido)} isPending={importando}>
                                    Importar {quantosDoTipo(conferido.tipo, conferido.previa.novas)}
                                </Botao>
                            )}
                            <BotaoRecusadas tipo={conferido.tipo} arquivo={conferido.previa.arquivoRecusadas} />
                        </div>
                        <LinhasDoArquivo
                            key={previa.submittedAt}
                            tipo={conferido.tipo}
                            linhas={conferido.previa.linhas}
                            situacoes={['NOVA', 'JA_EXISTE', 'COM_ERRO']}
                        />
                    </>
                )}
            </div>
        </>
    )
}

/** As linhas com erro no formato do modelo, para corrigir e enviar de novo (F21-44); sem nenhuma, não aparece. */
function BotaoRecusadas({ tipo, arquivo }: { tipo: TipoImportacao; arquivo: string | null }) {
    if (!arquivo) return null
    return (
        <Botao variante="secundario" onPress={() => baixarRecusadas(tipo, arquivo)}>
            Baixar as linhas com erro
        </Botao>
    )
}

function ResultadoDaImportacao({
    tipo,
    resultado,
    aoRecomecar,
}: {
    tipo: TipoImportacao
    resultado: Resultado
    aoRecomecar: () => void
}) {
    // O botão de confirmar saiu da tela: o foco vem para o título, que o leitor de tela lê com os totais (F21-67).
    const titulo = useRef<HTMLHeadingElement>(null)
    useEffect(() => titulo.current?.focus(), [])
    return (
        <section aria-labelledby="importacao-terminada" className="flex flex-col gap-4">
            <h2
                id="importacao-terminada"
                ref={titulo}
                tabIndex={-1}
                aria-describedby="importacao-totais"
                className="self-start font-titulo text-xl font-semibold"
            >
                Importação terminada
            </h2>
            <p id="importacao-totais" className="font-semibold">
                {resumoDoResultado(tipo, resultado)}
            </p>
            {resultado.recusadas > 0 && (
                <p className="max-w-prose text-sm text-suave">
                    Baixe as linhas com erro, corrija na planilha e envie o arquivo delas. O que já entrou não se
                    repete.
                </p>
            )}
            <div className="flex flex-wrap items-center gap-3">
                <BotaoRecusadas tipo={tipo} arquivo={resultado.arquivoRecusadas} />
                <Botao variante="secundario" onPress={aoRecomecar}>
                    Importar outro arquivo
                </Botao>
                <Link
                    to="/clientes"
                    className="text-sm font-semibold text-acento-texto underline-offset-4 hover:underline"
                >
                    Ver os clientes
                </Link>
            </div>
            <LinhasDoArquivo tipo={tipo} linhas={resultado.linhas} situacoes={['GRAVADA', 'JA_EXISTE', 'COM_ERRO']} />
        </section>
    )
}

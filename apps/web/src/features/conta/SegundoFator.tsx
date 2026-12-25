import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { lazy, Suspense, useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { Form } from 'react-aria-components'
import { errosDeCampo, mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { baixarArquivo } from '@/shared/app/baixarArquivo'
import { avisar, avisarErro, avisarFalha } from '@/shared/avisos/avisos'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoCodigo } from '@/shared/ui/CampoCodigo'
import { CampoSenha } from '@/shared/ui/CampoSenha'
import { useFocoNoErro } from '@/shared/ui/errosNoFormulario'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { consultaConta } from './email'
import {
    confirmarAtivacao,
    desligarSegundoFator,
    emGrupos,
    gerarCodigos,
    pedirAtivacao,
    textoDosCodigos,
    type AtivacaoSegundoFator,
} from './rotasSegundoFator'

// Só na tela de ligar (D8). Sem o arquivo (rede, versão nova no ar), a chave em texto resolve.
const QrCode = lazy(() => import('./QrCode').catch(() => ({ default: QrIndisponivel })))

function QrIndisponivel() {
    return <Alerta tom="aviso">Não deu para mostrar o QR code. Digite a chave abaixo no aplicativo.</Alerta>
}

type Passo =
    | { tipo: 'resumo' }
    | { tipo: 'senha' }
    | { tipo: 'aplicativo'; ativacao: AtivacaoSegundoFator }
    | { tipo: 'codigos'; codigos: string[] }
    | { tipo: 'gerar' }
    | { tipo: 'desligar' }

/**
 * "Segundo fator" de Minha conta (F20g; F20-39, F20-42 a F20-44, F20-53, F20-54, F20-61; D8, D9 e D13 do F20): na equipe
 * (`TelaConta`) e no portal (`ContaPortal`). Ligar: senha → QR e chave em texto → código do aplicativo → códigos de
 * recuperação, mostrados uma vez. Ligado: quantos códigos restam, gerar novos e desligar, os dois com a senha e o código.
 * A chave e os códigos só existem no passo aberto (estado do componente; as mutações saem da memória com ele, `gcTime`
 * zero). Os erros do servidor ficam no campo, que recebe o foco; o `422` (a situação mudou: ativação vencida, ligado ou
 * desligado em outra aba) volta ao começo da seção com o aviso. Cada passo tira da tela o botão que tinha o foco: ele vai
 * para o título do passo novo, para o primeiro campo ou para o título da seção (convenções §4). Não grava dado da
 * empresa: funciona com a empresa só leitura (F20-60). Os códigos na tela só saem por "Já guardei os códigos": nenhuma
 * resposta atrasada os troca por outro passo, porque a API não os mostra de novo.
 */
export function SegundoFator() {
    const consultas = useQueryClient()
    const conta = useQuery(consultaConta)
    const [passo, setPasso] = useState<Passo>({ tipo: 'resumo' })
    const titulo = useRef<HTMLHeadingElement>(null)
    const reler = () => consultas.invalidateQueries({ queryKey: consultaConta.queryKey })
    // Vale na hora, antes de o React renderizar o passo.
    const codigosNaTela = useRef(false)
    const irPara = (novo: Passo) => {
        if (!codigosNaTela.current) setPasso(novo)
    }
    const voltar = () => {
        if (codigosNaTela.current) return
        setPasso({ tipo: 'resumo' })
        setTimeout(() => titulo.current?.focus(), 0)
    }
    const situacaoMudou = (erro: unknown) => {
        if (codigosNaTela.current) return
        voltar()
        avisarErro(erro)
        void reler()
    }
    const mostrarCodigos = (codigos: string[], aviso: string) => {
        codigosNaTela.current = true
        setPasso({ tipo: 'codigos', codigos })
        avisar(aviso)
        void reler()
    }
    const segundoFator = conta.data?.segundoFator

    return (
        <section aria-labelledby="conta-segundo-fator" className="flex flex-col gap-3">
            <h2
                id="conta-segundo-fator"
                ref={titulo}
                tabIndex={-1}
                className="rounded-couro font-titulo text-2xl font-semibold tracking-tight outline-none focus-visible:ring-2 focus-visible:ring-acento"
            >
                Segundo fator
            </h2>
            <p className="text-sm text-suave">
                Além da senha, a entrada pede um código de 6 dígitos de um aplicativo autenticador no seu celular. Quem
                descobrir a sua senha não entra sem ele. Vale para a conta inteira, em qualquer empresa ou portal.
            </p>
            {passo.tipo === 'resumo' &&
                (segundoFator ? (
                    <Resumo
                        ligado={segundoFator.ligado}
                        restantes={Number(segundoFator.codigosRestantes)}
                        aoEscolher={(tipo) => irPara({ tipo })}
                    />
                ) : conta.isError ? (
                    <Alerta>{mensagemDeErro(conta.error)}</Alerta>
                ) : (
                    <p className="text-sm text-suave">Carregando…</p>
                ))}
            {passo.tipo === 'senha' && (
                <FormularioDoPasso
                    texto="Confirme com a senha para ver o QR code. O segundo fator só liga depois que você digitar um código do aplicativo."
                    acao="Continuar"
                    enviar={(senha) => pedirAtivacao(senha)}
                    aoConcluir={(ativacao) => irPara({ tipo: 'aplicativo', ativacao })}
                    aoCancelar={voltar}
                    aoMudarSituacao={situacaoMudou}
                />
            )}
            {passo.tipo === 'aplicativo' && (
                <PassoDoAplicativo
                    ativacao={passo.ativacao}
                    aoLigar={(codigos) => mostrarCodigos(codigos, 'Segundo fator ligado.')}
                    aoCancelar={voltar}
                    aoMudarSituacao={situacaoMudou}
                />
            )}
            {passo.tipo === 'codigos' && (
                <CodigosDeRecuperacao
                    codigos={passo.codigos}
                    aoGuardar={() => {
                        codigosNaTela.current = false
                        voltar()
                    }}
                />
            )}
            {passo.tipo === 'gerar' && (
                <FormularioDoPasso
                    comCodigo
                    texto="Os códigos de recuperação anteriores deixam de valer, inclusive os que você não usou."
                    acao="Gerar códigos novos"
                    enviar={gerarCodigos}
                    aoConcluir={(codigos) =>
                        mostrarCodigos(codigos, 'Códigos novos gerados. Os anteriores não valem mais.')
                    }
                    aoCancelar={voltar}
                    aoMudarSituacao={situacaoMudou}
                />
            )}
            {passo.tipo === 'desligar' && (
                <FormularioDoPasso
                    comCodigo
                    texto="A próxima entrada passa a ser só com a senha, e os códigos de recuperação deixam de valer. Você recebe um e-mail avisando."
                    acao="Desligar"
                    enviar={desligarSegundoFator}
                    aoConcluir={() => {
                        voltar()
                        avisar('Segundo fator desligado. A próxima entrada é só com a senha.')
                        void reler()
                    }}
                    aoCancelar={voltar}
                    aoMudarSituacao={situacaoMudou}
                />
            )}
        </section>
    )
}

function Resumo({
    ligado,
    restantes,
    aoEscolher,
}: {
    ligado: boolean
    restantes: number
    aoEscolher: (passo: 'senha' | 'gerar' | 'desligar') => void
}) {
    if (!ligado)
        return (
            <>
                <p className="text-sm">Desligado: você entra só com a senha.</p>
                <div>
                    <Botao onPress={() => aoEscolher('senha')}>Ligar o segundo fator</Botao>
                </div>
            </>
        )
    return (
        <>
            <p className="text-sm">
                <strong>Ligado.</strong>{' '}
                {restantes > 0 &&
                    (restantes === 1
                        ? 'Resta 1 código de recuperação.'
                        : `Restam ${restantes} códigos de recuperação.`)}
            </p>
            {restantes === 0 && (
                <Alerta tom="aviso">
                    Você não tem mais códigos de recuperação. Gere códigos novos: sem eles, quem perde o celular não
                    consegue entrar.
                </Alerta>
            )}
            <div className="flex flex-wrap gap-2">
                <Botao variante="secundario" onPress={() => aoEscolher('gerar')}>
                    Gerar códigos novos
                </Botao>
                <Botao variante="discreto" onPress={() => aoEscolher('desligar')}>
                    Desligar o segundo fator
                </Botao>
            </div>
        </>
    )
}

const lerCampo = (evento: FormEvent<HTMLFormElement>, campo: string) =>
    String(new FormData(evento.currentTarget).get(campo) ?? '')

const ehSituacaoMudada = (erro: unknown) => erro instanceof ErroApi && erro.status === 422

/** Senha (e, com o fator ligado, o código) para começar a ligar, gerar códigos ou desligar. */
function FormularioDoPasso<T>({
    texto,
    acao,
    comCodigo = false,
    enviar,
    aoConcluir,
    aoCancelar,
    aoMudarSituacao,
}: {
    texto: string
    acao: string
    comCodigo?: boolean
    enviar: (senha: string, codigo: string) => Promise<T>
    aoConcluir: (resultado: T) => void
    aoCancelar: () => void
    aoMudarSituacao: (erro: unknown) => void
}) {
    const envio = useMutation({
        mutationFn: ({ senha, codigo }: { senha: string; codigo: string }) => enviar(senha, codigo),
        gcTime: 0,
        onSuccess: aoConcluir,
        onError: (erro) => {
            if (ehSituacaoMudada(erro)) aoMudarSituacao(erro)
        },
    })
    const { enviar: enviarUmaVez, limpar } = useEnvioUnico(envio)
    const formulario = useFocoNoErro(envio.error)
    const mensagem = envio.isError ? mensagemDeErro(envio.error) : null
    return (
        <Form
            ref={formulario}
            className="flex flex-col gap-4"
            validationErrors={errosDeCampo(envio.error)}
            onSubmit={(evento) => {
                evento.preventDefault()
                enviarUmaVez({ senha: lerCampo(evento, 'senha'), codigo: lerCampo(evento, 'codigo') })
            }}
        >
            {mensagem && <Alerta>{mensagem}</Alerta>}
            <CampoSenha
                name="senha"
                rotulo="Senha da conta"
                descricao={texto}
                autoComplete="current-password"
                isRequired
                autoFocus
            />
            {comCodigo && <CampoCodigo aoTrocar={limpar} />}
            <BotoesDoPasso acao={acao} ocupado={envio.isPending} aoCancelar={aoCancelar} />
        </Form>
    )
}

/** Cancelar espera o envio: uma ativação confirmada no meio levaria os códigos de recuperação embora. */
function BotoesDoPasso({ acao, ocupado, aoCancelar }: { acao: string; ocupado: boolean; aoCancelar: () => void }) {
    return (
        <div className="flex flex-wrap gap-2">
            <Botao type="submit" isPending={ocupado}>
                {acao}
            </Botao>
            <Botao variante="secundario" onPress={aoCancelar} isDisabled={ocupado}>
                Cancelar
            </Botao>
        </div>
    )
}

/** Título de um passo que entra no lugar do anterior: recebe o foco, para o leitor de tela seguir dali. */
function TituloDoPasso({ children }: { children: ReactNode }) {
    const titulo = useRef<HTMLHeadingElement>(null)
    useEffect(() => titulo.current?.focus(), [])
    return (
        <h3
            ref={titulo}
            tabIndex={-1}
            className="rounded-couro font-titulo text-lg font-semibold outline-none focus-visible:ring-2 focus-visible:ring-acento"
        >
            {children}
        </h3>
    )
}

function PassoDoAplicativo({
    ativacao,
    aoLigar,
    aoCancelar,
    aoMudarSituacao,
}: {
    ativacao: AtivacaoSegundoFator
    aoLigar: (codigos: string[]) => void
    aoCancelar: () => void
    aoMudarSituacao: (erro: unknown) => void
}) {
    const envio = useMutation({
        mutationFn: confirmarAtivacao,
        gcTime: 0,
        onSuccess: aoLigar,
        onError: (erro) => {
            if (ehSituacaoMudada(erro)) aoMudarSituacao(erro)
        },
    })
    const { enviar } = useEnvioUnico(envio)
    const formulario = useFocoNoErro(envio.error)
    const mensagem = envio.isError ? mensagemDeErro(envio.error) : null
    return (
        <div className="flex flex-col gap-4">
            <TituloDoPasso>Cadastre a conta no aplicativo</TituloDoPasso>
            <p className="text-sm">
                No aplicativo autenticador do celular, adicione uma conta e leia o QR code. Ela aparece como "Acordu",
                com o seu e-mail. O QR code e a chave valem 15 minutos.
            </p>
            <Suspense fallback={<p className="text-sm text-suave">Carregando o QR code…</p>}>
                <QrCode
                    uri={ativacao.uri}
                    nome="QR code para o aplicativo autenticador. A chave em texto vem logo abaixo."
                />
            </Suspense>
            <div className="flex flex-col items-start gap-2">
                <p className="text-sm">
                    Não dá para ler o QR code? Digite esta chave no aplicativo:{' '}
                    <code className="font-mono font-semibold">{emGrupos(ativacao.chave)}</code>
                </p>
                <BotaoCopiar rotulo="Copiar a chave" texto={ativacao.chave} aviso="Chave copiada." />
            </div>
            <Form
                ref={formulario}
                className="flex flex-col gap-4"
                validationErrors={errosDeCampo(envio.error)}
                onSubmit={(evento) => {
                    evento.preventDefault()
                    enviar(lerCampo(evento, 'codigo'))
                }}
            >
                {mensagem && <Alerta>{mensagem}</Alerta>}
                <CampoCodigo soAplicativo descricao="Os 6 dígitos que o aplicativo mostra agora para o Acordu." />
                <BotoesDoPasso acao="Ligar" ocupado={envio.isPending} aoCancelar={aoCancelar} />
            </Form>
        </div>
    )
}

function CodigosDeRecuperacao({ codigos, aoGuardar }: { codigos: string[]; aoGuardar: () => void }) {
    return (
        <div className="flex flex-col gap-4">
            <TituloDoPasso>Guarde os códigos de recuperação</TituloDoPasso>
            <Alerta tom="aviso">
                Estes códigos não serão mostrados de novo. Guarde-os fora do celular do aplicativo: sem o aplicativo, é
                com um deles que você entra. Cada um vale uma vez.
            </Alerta>
            <ul
                aria-label="Códigos de recuperação"
                className="grid gap-x-6 gap-y-1 rounded-couro border border-linha bg-superficie p-4 font-mono text-sm sm:grid-cols-2"
            >
                {codigos.map((codigo) => (
                    <li key={codigo}>{codigo}</li>
                ))}
            </ul>
            <div className="flex flex-wrap gap-2">
                <BotaoCopiar rotulo="Copiar os códigos" texto={codigos.join('\n')} aviso="Códigos copiados." />
                <Botao
                    variante="secundario"
                    onPress={() =>
                        baixarArquivo(
                            new Blob([textoDosCodigos(codigos)], { type: 'text/plain;charset=utf-8' }),
                            'acordu-codigos-de-recuperacao.txt',
                        )
                    }
                >
                    Baixar .txt
                </Botao>
                <Botao onPress={aoGuardar}>Já guardei os códigos</Botao>
            </div>
        </div>
    )
}

/** Copia e avisa pela região de avisos, que o leitor de tela anuncia; o aviso nunca leva o texto copiado. */
function BotaoCopiar({ rotulo, texto, aviso }: { rotulo: string; texto: string; aviso: string }) {
    const copiar = async () => {
        try {
            await navigator.clipboard.writeText(texto)
            avisar(aviso)
        } catch {
            avisarFalha('Não deu para copiar. Selecione o texto na tela e copie.')
        }
    }
    return (
        <Botao variante="secundario" onPress={() => void copiar()}>
            {rotulo}
        </Botao>
    )
}

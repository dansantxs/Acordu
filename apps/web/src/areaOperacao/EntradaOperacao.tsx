import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from '@tanstack/react-router'
import { useEffect, useRef, useState } from 'react'
import { Form } from 'react-aria-components'
import { ErroApi } from '@/shared/api/problema'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { abrirSessaoOperacao, motivoSemOperacao } from '@/shared/sessao/sessaoOperacao'
import { SeletorTema } from '@/shared/tema/SeletorTema'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao, BotaoTexto } from '@/shared/ui/Botao'
import { CampoCodigo } from '@/shared/ui/CampoCodigo'
import { CampoSenha } from '@/shared/ui/CampoSenha'
import { CampoTexto } from '@/shared/ui/CampoTexto'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { apiOperacao } from './api'
import { FORNECEDOR, textoDoFornecedor } from '@/shared/config/fornecedor'

/**
 * A API responde `404` a qualquer recusa das duas etapas (contrato §17), sem dizer qual: a mensagem também é uma só, a mesma
 * na senha e no código.
 */
const RECUSA = 'Não deu para entrar. Confira os dados e tente de novo.'

const mensagemDaRecusa = (erro: unknown) =>
    erro instanceof ErroApi && erro.status === 404 ? RECUSA : mensagemDeErro(erro)

/** Na etapa do código, o desafio; na da senha, o e-mail já digitado de quem voltou. */
type Etapa = { tipo: 'senha'; email?: string } | { tipo: 'codigo'; email: string; desafio: string }

/**
 * Entrada da área de operação (`/operacao`, design do F14, "Área no SPA"): com a aparência do `/entrar`, sem link para
 * cadastro, senha esquecida ou textos legais. Duas etapas (F20-62; ADR 0021, item 7): a senha devolve o desafio, que vive só
 * neste estado, e o código abre a sessão de operação, que fica só em memória.
 */
export function EntradaOperacao() {
    const [etapa, setEtapa] = useState<Etapa>({ tipo: 'senha' })
    useEffect(() => {
        document.title = 'Área de operação · Acordu'
    }, [])

    return (
        <div className="grid min-h-screen place-items-center bg-fundo p-4 sm:p-8">
            <div className="flex w-full max-w-4xl flex-col overflow-hidden rounded-[10px] shadow-xl shadow-black/15 md:min-h-[480px] md:flex-row">
                <aside className="relative flex flex-col justify-between gap-6 bg-lateral p-6 text-lateral-tinta outline-[1.5px] -outline-offset-8 outline-dashed outline-costura md:w-2/5 md:p-10">
                    <div>
                        <span className="font-titulo text-3xl font-semibold italic text-dourado md:text-4xl">
                            acordu
                        </span>
                        <p className="mt-3 max-w-xs text-sm text-lateral-suave">
                            {textoDoFornecedor('Operação do Acordu.')}
                        </p>
                    </div>
                    <p className="hidden text-xs text-lateral-suave md:block">{FORNECEDOR.nome}</p>
                </aside>
                <main className="flex flex-1 flex-col gap-6 bg-superficie p-6 md:p-10">
                    <div className="flex justify-end">
                        <SeletorTema />
                    </div>
                    <header>
                        <h1 className="font-titulo text-3xl font-semibold tracking-tight">Área de operação</h1>
                        <p className="mt-1 text-sm text-suave">A sessão dura 30 minutos e acaba ao recarregar.</p>
                    </header>
                    {etapa.tipo === 'codigo' ? (
                        <EtapaDoCodigo
                            desafio={etapa.desafio}
                            aoVoltar={() => setEtapa({ tipo: 'senha', email: etapa.email })}
                        />
                    ) : (
                        <EtapaDaSenha
                            email={etapa.email}
                            aoPedirCodigo={(email, desafio) => setEtapa({ tipo: 'codigo', email, desafio })}
                        />
                    )}
                </main>
            </div>
        </div>
    )
}

function EtapaDaSenha({
    email,
    aoPedirCodigo,
}: {
    email?: string
    aoPedirCodigo: (email: string, desafio: string) => void
}) {
    const motivo = motivoSemOperacao()
    const envio = useMutation({
        mutationFn: async ({ email, senha }: { email: string; senha: string }) => {
            const { data } = await apiOperacao.POST('/api/v1/operacao/sessao', { body: { email, senha } })
            return data!
        },
        onSuccess: ({ desafio }, { email }) => aoPedirCodigo(email, desafio),
        // A senha não fica no cache das mutações.
        gcTime: 0,
    })
    const { enviar } = useEnvioUnico(envio)

    return (
        <Form
            className="flex flex-col gap-4"
            onSubmit={(evento) => {
                evento.preventDefault()
                const dados = new FormData(evento.currentTarget)
                enviar({ email: String(dados.get('email')), senha: String(dados.get('senha')) })
            }}
        >
            {envio.isError ? (
                <Alerta>{mensagemDaRecusa(envio.error)}</Alerta>
            ) : (
                motivo === 'expirada' && (
                    <Alerta tom="aviso">A sessão da área acabou. Entre de novo para continuar.</Alerta>
                )
            )}
            <CampoTexto
                name="email"
                type="email"
                rotulo="E-mail"
                autoComplete="username"
                defaultValue={email}
                isRequired
                autoFocus={!email}
            />
            <CampoSenha
                name="senha"
                rotulo="Senha"
                autoComplete="current-password"
                isRequired
                autoFocus={Boolean(email)}
            />
            <p className="text-sm text-suave">
                Para entrar aqui, é preciso ter o segundo fator ligado na conta: ele se liga em Minha conta, no Acordu.
            </p>
            <div className="flex justify-end">
                <Botao type="submit" isPending={envio.isPending}>
                    Entrar
                </Botao>
            </div>
        </Form>
    )
}

function EtapaDoCodigo({ desafio, aoVoltar }: { desafio: string; aoVoltar: () => void }) {
    const navegar = useNavigate()
    const consultas = useQueryClient()
    const formulario = useRef<HTMLFormElement>(null)
    const envio = useMutation({
        mutationFn: async (codigo: string) => {
            const { data } = await apiOperacao.POST('/api/v1/operacao/sessao/codigo', { body: { desafio, codigo } })
            return data!
        },
        onSuccess: (token) => {
            consultas.removeQueries({ queryKey: ['operacao'] })
            abrirSessaoOperacao({ accessToken: token.accessToken, expiraEm: token.expiraEm })
            void navegar({ to: '/operacao/empresas' })
        },
        gcTime: 0,
    })
    const { enviar, limpar } = useEnvioUnico(envio)
    // A recusa não vem num campo (a API não diz o que foi): o foco volta ao código, para digitar por cima.
    useEffect(() => {
        if (!envio.isError) return
        const campo = formulario.current?.querySelector<HTMLInputElement>('input[name="codigo"]')
        campo?.focus()
        campo?.select()
    }, [envio.isError, envio.error])

    return (
        <Form
            ref={formulario}
            className="flex flex-col gap-4"
            onSubmit={(evento) => {
                evento.preventDefault()
                enviar(String(new FormData(evento.currentTarget).get('codigo')))
            }}
        >
            {envio.isError && <Alerta>{mensagemDaRecusa(envio.error)}</Alerta>}
            <CampoCodigo
                descricao="Os 6 dígitos que o aplicativo mostra agora. Esta etapa vale 5 minutos: depois disso, volte e comece pela senha."
                aoTrocar={limpar}
                autoFocus
            />
            <div className="flex items-center justify-between gap-4">
                <BotaoTexto
                    onPress={aoVoltar}
                    isDisabled={envio.isPending}
                    className="text-sm text-acento-texto underline-offset-4 hover:underline"
                >
                    Voltar
                </BotaoTexto>
                <Botao type="submit" isPending={envio.isPending}>
                    Entrar
                </Botao>
            </div>
        </Form>
    )
}

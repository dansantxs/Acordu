import { useMutation } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { useState } from 'react'
import { Form } from 'react-aria-components'
import { errosDeCampo, mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { faleComOFornecedor } from '@/shared/config/fornecedor'
import { destinoSeguro, entrar, entrarComCodigo } from '@/shared/sessao/acoes'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao, BotaoTexto } from '@/shared/ui/Botao'
import { CampoCodigo } from '@/shared/ui/CampoCodigo'
import { CampoSenha } from '@/shared/ui/CampoSenha'
import { CampoTexto } from '@/shared/ui/CampoTexto'
import { useFocoNoErro } from '@/shared/ui/errosNoFormulario'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'

/** Na etapa do código, o desafio; na da senha, o e-mail já digitado e o motivo de ter voltado (F20-50). */
type Etapa =
    { tipo: 'senha'; email?: string; motivo?: string | null } | { tipo: 'codigo'; email: string; desafio: string }

/**
 * Login em uma ou duas etapas (F20-46 a F20-52; D5 do F20): com o segundo fator ligado, a senha certa abre a etapa do
 * código. O desafio vive só neste estado: recarregar ou voltar pede a senha de novo. As mutações usam `gcTime` zero, para
 * a senha não ficar na memória durante a etapa do código. O destino (`voltar`) vale nas duas.
 */
export function FormularioEntrar({ voltar }: { voltar?: string }) {
    const navegar = useNavigate()
    const [etapa, setEtapa] = useState<Etapa>({ tipo: 'senha' })
    const seguir = () => navegar({ to: destinoSeguro(voltar) })

    if (etapa.tipo === 'codigo')
        return (
            <EtapaDoCodigo
                desafio={etapa.desafio}
                aoEntrar={seguir}
                aoVoltar={(motivo) => setEtapa({ tipo: 'senha', email: etapa.email, motivo })}
            />
        )
    return (
        <EtapaDaSenha
            email={etapa.email}
            motivo={etapa.motivo}
            aoEntrar={seguir}
            aoPedirCodigo={(email, desafio) => setEtapa({ tipo: 'codigo', email, desafio })}
        />
    )
}

function EtapaDaSenha({
    email,
    motivo,
    aoEntrar,
    aoPedirCodigo,
}: {
    email?: string
    motivo?: string | null
    aoEntrar: () => unknown
    aoPedirCodigo: (email: string, desafio: string) => void
}) {
    const envio = useMutation({
        mutationFn: ({ email, senha }: { email: string; senha: string }) => entrar(email, senha),
        gcTime: 0,
        onSuccess: (desafio, { email }) => (desafio === null ? aoEntrar() : aoPedirCodigo(email, desafio)),
    })
    const { enviar } = useEnvioUnico(envio)
    const mensagem = envio.isError ? mensagemDeErro(envio.error) : envio.isIdle ? motivo : null

    return (
        <Form
            className="flex flex-col gap-4"
            validationErrors={errosDeCampo(envio.error)}
            onSubmit={(evento) => {
                evento.preventDefault()
                const dados = new FormData(evento.currentTarget)
                enviar({ email: String(dados.get('email')), senha: String(dados.get('senha')) })
            }}
        >
            {mensagem && <Alerta>{mensagem}</Alerta>}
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
            <div className="flex items-center justify-between gap-4">
                <Link to="/conta/senha" className="text-sm text-acento-texto underline-offset-4 hover:underline">
                    Esqueci a senha
                </Link>
                <Botao type="submit" isPending={envio.isPending}>
                    Entrar
                </Botao>
            </div>
            <p className="border-t border-linha pt-4 text-sm text-suave">
                Ainda não usa o Acordu?{' '}
                <Link to="/cadastro" className="font-semibold text-acento-texto underline-offset-4 hover:underline">
                    Crie a conta da sua empresa
                </Link>
            </p>
        </Form>
    )
}

function EtapaDoCodigo({
    desafio,
    aoEntrar,
    aoVoltar,
}: {
    desafio: string
    aoEntrar: () => unknown
    aoVoltar: (motivo?: string | null) => void
}) {
    const envio = useMutation({
        mutationFn: (codigo: string) => entrarComCodigo(desafio, codigo),
        gcTime: 0,
        onSuccess: aoEntrar,
        onError: (erro) => {
            // O desafio não vale mais (F20-50): a senha de novo, com a mensagem da API.
            if (erro instanceof ErroApi && erro.status === 401) aoVoltar(mensagemDeErro(erro))
        },
    })
    const { enviar, limpar } = useEnvioUnico(envio)
    const formulario = useFocoNoErro(envio.error)
    const mensagem = envio.isError ? mensagemDeErro(envio.error) : null

    return (
        <Form
            ref={formulario}
            className="flex flex-col gap-4"
            validationErrors={errosDeCampo(envio.error)}
            onSubmit={(evento) => {
                evento.preventDefault()
                enviar(String(new FormData(evento.currentTarget).get('codigo')))
            }}
        >
            {mensagem && <Alerta>{mensagem}</Alerta>}
            <CampoCodigo
                descricao="Esta conta tem o segundo fator ligado: digite os 6 dígitos que o aplicativo mostra agora."
                aoTrocar={limpar}
                autoFocus
            />
            <div className="flex items-center justify-between gap-4">
                <BotaoTexto
                    onPress={() => aoVoltar()}
                    isDisabled={envio.isPending}
                    className="text-sm text-acento-texto underline-offset-4 hover:underline"
                >
                    Voltar
                </BotaoTexto>
                <Botao type="submit" isPending={envio.isPending}>
                    Entrar
                </Botao>
            </div>
            <p className="border-t border-linha pt-4 text-sm text-suave">
                {`Perdeu o aplicativo e os códigos de recuperação? Para voltar a entrar, ${faleComOFornecedor()}.`}
            </p>
        </Form>
    )
}

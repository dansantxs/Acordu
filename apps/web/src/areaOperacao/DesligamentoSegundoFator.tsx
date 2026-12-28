import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import { Form } from 'react-aria-components'
import { errosDeCampo, mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoTexto } from '@/shared/ui/CampoTexto'
import { Confirmacao } from '@/shared/ui/Confirmacao'
import { useFocoNoErro } from '@/shared/ui/errosNoFormulario'
import { Pagina } from '@/shared/ui/Pagina'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { apiOperacao, encerrarSeRecusada } from './api'

/**
 * Desligar o segundo fator de quem perdeu o aplicativo e os códigos (F20-65, F20-66; ADR 0021, item 8). A conferência de que
 * é a pessoa acontece fora do sistema: a confirmação lembra disso antes de desligar. A recusa da API é no campo do e-mail.
 */
export function DesligamentoSegundoFator() {
    // Trocar a chave remonta o formulário vazio depois de desligar.
    const [rodada, setRodada] = useState(0)
    const [aConfirmar, setAConfirmar] = useState<string | null>(null)
    const [desligado, setDesligado] = useState<string | null>(null)
    const envio = useMutation({
        mutationFn: async (email: string) => {
            await apiOperacao.POST('/api/v1/operacao/contas/segundo-fator/desligamento', { body: { email } })
        },
        onSuccess: (_, email) => {
            setAConfirmar(null)
            setDesligado(email)
            setRodada((r) => r + 1)
        },
        onError: (erro) => {
            // Aqui o 404 só vem da barreira: a sessão acabou, e a área volta para a entrada.
            encerrarSeRecusada(erro)
            if (erro instanceof ErroApi && erro.doCampo('email')) setAConfirmar(null)
        },
        gcTime: 0,
    })
    const { enviar, limpar } = useEnvioUnico(envio)
    const formulario = useFocoNoErro(envio.error)

    return (
        <Pagina titulo="Desligar o segundo fator" contexto="Área de operação">
            <p className="max-w-prose text-sm text-suave">
                Para quem perdeu o aplicativo autenticador e os códigos de recuperação e não consegue entrar. Quem ainda
                tem um código de recuperação resolve sozinho, em Minha conta.
            </p>
            <Form
                key={rodada}
                ref={formulario}
                className="flex max-w-md flex-col gap-4"
                validationErrors={errosDeCampo(envio.error)}
                onSubmit={(evento) => {
                    evento.preventDefault()
                    setDesligado(null)
                    limpar()
                    setAConfirmar(String(new FormData(evento.currentTarget).get('email') ?? '').trim())
                }}
            >
                {desligado && (
                    <Alerta tom="sucesso">
                        Segundo fator de {desligado} desligado. A conta recebe um e-mail avisando.
                    </Alerta>
                )}
                <CampoTexto
                    name="email"
                    type="email"
                    rotulo="E-mail da conta"
                    autoComplete="off"
                    autoFocus={rodada > 0}
                    // A recusa some ao digitar: enquanto ela marca o campo, o navegador não envia o formulário.
                    onChange={limpar}
                    isRequired
                />
                <div className="flex justify-end">
                    <Botao type="submit">Desligar o segundo fator</Botao>
                </div>
            </Form>
            {aConfirmar !== null && (
                <Confirmacao
                    titulo="Você conferiu que é a pessoa?"
                    acao="Conferi, desligar"
                    aberta
                    aoMudar={(aberta) => !aberta && setAConfirmar(null)}
                    aoConfirmar={() => enviar(aConfirmar)}
                    ocupada={envio.isPending}
                    erro={envio.isError ? mensagemDeErro(envio.error) : null}
                >
                    <p>
                        Confira fora do sistema, por um contato que você já conhecia, que quem pede é a pessoa da conta.
                        Não basta o telefone nem o e-mail que vieram no pedido: alguém pode estar se passando por ela.
                    </p>
                    <p>
                        <strong className="break-all text-tinta">{aConfirmar}</strong> passa a entrar só com a senha, e
                        os códigos de recuperação deixam de valer. As sessões abertas continuam, e a conta recebe um
                        e-mail avisando.
                    </p>
                </Confirmacao>
            )}
        </Pagina>
    )
}

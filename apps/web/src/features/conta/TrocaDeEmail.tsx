import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Form } from 'react-aria-components'
import { errosDeCampo, mensagemDeErro } from '@/shared/api/mensagens'
import { avisar, avisarErro } from '@/shared/avisos/avisos'
import { dataHora } from '@/shared/format/prazo'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoCodigo } from '@/shared/ui/CampoCodigo'
import { CampoSenha } from '@/shared/ui/CampoSenha'
import { CampoTexto } from '@/shared/ui/CampoTexto'
import { useFocoNoErro, usePedeCodigo } from '@/shared/ui/errosNoFormulario'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { cancelarTrocaEmail, consultaConta, pedirTrocaEmail } from './email'

/**
 * "E-mail da conta" de Minha conta (F20d; F20-10 a F20-24; D11 e D13 do F20): só na equipe (`TelaConta`), nunca no portal
 * (pergunta 6 da spec). Mostra o e-mail com que a pessoa entra e, havendo, a troca pendente com "Cancelar a troca". O pedido
 * confirma com a senha; deu certo, o formulário nasce de novo vazio, o aviso diz para conferir a caixa do novo e-mail e a
 * troca pendente aparece (a resposta é a mesma se o endereço já tem conta: a tela não revela isso, F20-20). Os erros do
 * servidor (e-mail inválido, descartável ou o próprio, senha errada, conta bloqueada) ficam no campo; o limite de
 * tentativas, num alerta. O que tinha o foco some (o formulário remonta, o botão de cancelar sai): o foco vai para o
 * título da seção, como na senha e nas sessões (convenções §4). Não grava dado da empresa: funciona com a empresa só
 * leitura (F20-24). Com o segundo fator ligado, o pedido leva também o código (F20g).
 */
export function TrocaDeEmail({ fuso }: { fuso: string }) {
    const consultas = useQueryClient()
    const conta = useQuery(consultaConta)
    // Muda a cada pedido que dá certo: o formulário nasce de novo, vazio e sem os erros anteriores.
    const [versao, setVersao] = useState(0)
    const titulo = useRef<HTMLHeadingElement>(null)
    const focarTitulo = () => setTimeout(() => titulo.current?.focus(), 0)
    const reler = () => consultas.invalidateQueries({ queryKey: consultaConta.queryKey })
    const pedido = useMutation({
        mutationFn: ({ email, senha, codigo }: DadosDoPedido) => pedirTrocaEmail(email, senha, codigo),
        onSuccess: async (_, { email }) => {
            setVersao((v) => v + 1)
            focarTitulo()
            avisar(
                `Confira a caixa de ${email.trim()}: a troca só vale depois que você abrir o link que enviamos para lá.`,
            )
            await reler()
        },
    })
    const { enviar, limpar } = useEnvioUnico(pedido)
    const cancelamento = useMutation({
        mutationFn: cancelarTrocaEmail,
        onSuccess: async () => {
            focarTitulo()
            avisar('Troca de e-mail cancelada. O link enviado ao e-mail novo deixou de valer.')
            await reler()
        },
        onError: async (erro) => {
            // Já não havia troca pendente (venceu ou foi cancelada em outra aba): o botão some com a releitura.
            focarTitulo()
            avisarErro(erro)
            await reler()
        },
    })
    const pendente = conta.data?.trocaEmail ?? null
    return (
        <section aria-labelledby="conta-email" className="flex flex-col gap-3">
            <h2
                id="conta-email"
                ref={titulo}
                tabIndex={-1}
                className="rounded-couro font-titulo text-2xl font-semibold tracking-tight outline-none focus-visible:ring-2 focus-visible:ring-acento"
            >
                E-mail da conta
            </h2>
            {conta.isPending ? (
                <p className="text-sm text-suave">Carregando…</p>
            ) : conta.isError ? (
                <Alerta>{mensagemDeErro(conta.error)}</Alerta>
            ) : (
                <p className="text-sm">
                    Você entra no Acordu com <strong className="break-all">{conta.data.email}</strong>
                    {conta.data.emailConfirmado ? '.' : ' (ainda não confirmado).'}
                </p>
            )}
            <p className="text-sm text-suave">
                É o mesmo e-mail em todas as empresas e portais em que você está. Para trocar, informe o novo e confirme
                com a senha: a troca só vale depois que você abrir o link que chega no e-mail novo, e até lá você
                continua entrando com o atual. As sessões abertas continuam. O e-mail de contato que um prestador
                cadastrou para você não muda.
            </p>
            {pendente && (
                <div className="flex flex-col gap-2">
                    <Alerta tom="aviso">
                        Troca pendente para <strong className="break-all">{pendente.email}</strong>. Confira a caixa do
                        novo e-mail: o link vale até {dataHora(pendente.expiraEm, fuso)}.
                    </Alerta>
                    <div>
                        <Botao
                            variante="secundario"
                            isPending={cancelamento.isPending}
                            onPress={() => cancelamento.mutate()}
                        >
                            Cancelar a troca
                        </Botao>
                    </div>
                </div>
            )}
            <FormularioEmail
                key={versao}
                ocupado={pedido.isPending}
                erro={pedido.isError ? pedido.error : null}
                comSegundoFator={conta.data?.segundoFator?.ligado}
                aoEnviar={enviar}
                aoLimparErro={limpar}
            />
        </section>
    )
}

interface DadosDoPedido {
    email: string
    senha: string
    codigo?: string
}

function FormularioEmail({
    ocupado,
    erro,
    comSegundoFator,
    aoEnviar,
    aoLimparErro,
}: {
    ocupado: boolean
    erro: unknown
    comSegundoFator?: boolean
    aoEnviar: (dados: DadosDoPedido) => void
    aoLimparErro: () => void
}) {
    const [email, setEmail] = useState('')
    const [senha, setSenha] = useState('')
    const formulario = useFocoNoErro(erro)
    const pedeCodigo = usePedeCodigo(erro, comSegundoFator)
    const mensagem = erro ? mensagemDeErro(erro) : null
    return (
        <Form
            ref={formulario}
            className="flex flex-col gap-4"
            validationErrors={errosDeCampo(erro)}
            onSubmit={(evento) => {
                evento.preventDefault()
                const codigo = new FormData(evento.currentTarget).get('codigo')
                aoEnviar({ email, senha, codigo: pedeCodigo ? String(codigo) : undefined })
            }}
        >
            {mensagem && <Alerta>{mensagem}</Alerta>}
            <CampoTexto
                name="email"
                type="email"
                rotulo="E-mail novo"
                autoComplete="email"
                value={email}
                onChange={setEmail}
                isRequired
            />
            <CampoSenha
                name="senha"
                rotulo="Senha"
                autoComplete="current-password"
                value={senha}
                onChange={setSenha}
                isRequired
            />
            {pedeCodigo && <CampoCodigo aoTrocar={aoLimparErro} />}
            <div>
                <Botao type="submit" isPending={ocupado}>
                    Trocar e-mail
                </Botao>
            </div>
        </Form>
    )
}

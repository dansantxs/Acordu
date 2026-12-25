import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Form } from 'react-aria-components'
import { SENHA_MINIMA, validarSenha } from '@/features/sessao/FormularioCadastro'
import { errosDeCampo, mensagemDeErro } from '@/shared/api/mensagens'
import { avisar } from '@/shared/avisos/avisos'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoCodigo } from '@/shared/ui/CampoCodigo'
import { CampoSenha } from '@/shared/ui/CampoSenha'
import { useFocoNoErro, usePedeCodigo } from '@/shared/ui/errosNoFormulario'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { consultaConta } from './email'
import { trocarSenha } from './senha'
import { consultaSessoes } from './sessoes'

/**
 * "Senha" de Minha conta (F20c; F20-01 a F20-09, F20-40; D13 do F20): na equipe (`TelaConta`) e no portal (`ContaPortal`).
 * Confirma com a senha atual; a nova segue a regra do cadastro. Deu certo: os campos esvaziam, o aviso diz que as outras
 * sessões foram encerradas e a lista de sessões é relida. Os erros do servidor (senha atual errada, conta bloqueada, a
 * nova igual à atual) ficam no campo; o limite de tentativas, num alerta. Não grava dado da empresa: funciona também com a
 * empresa só leitura (F20-09). Deu certo: o formulário nasce de novo e leva junto o botão focado; o foco vai para o
 * título da seção, como nas sessões abertas (convenções §4), e não se perde no corpo da página. A senha nova cancela a
 * troca de e-mail pendente (F20-75): o resumo da conta também é relido, e na equipe (`comTrocaDeEmail`, a `TelaConta`,
 * onde a seção "E-mail da conta" existe) o texto avisa disso; no portal, não.
 * Com o segundo fator ligado, o formulário pede também o código (F20g), e quantos códigos de recuperação restam é relido.
 */
export function TrocaDeSenha({ comTrocaDeEmail = false }: { comTrocaDeEmail?: boolean }) {
    const consultas = useQueryClient()
    // Muda a cada troca que dá certo: o formulário nasce de novo, vazio e sem os erros anteriores.
    const [versao, setVersao] = useState(0)
    const titulo = useRef<HTMLHeadingElement>(null)
    const conta = useQuery(consultaConta)
    const envio = useMutation({
        mutationFn: ({ atual, nova, codigo }: DadosDaTroca) => trocarSenha(atual, nova, codigo),
        onSuccess: async () => {
            setVersao((v) => v + 1)
            setTimeout(() => titulo.current?.focus(), 0)
            avisar('Senha trocada. As outras sessões da sua conta foram encerradas; esta continua aberta.')
            await Promise.all([
                consultas.invalidateQueries({ queryKey: consultaSessoes.queryKey }),
                consultas.invalidateQueries({ queryKey: consultaConta.queryKey }),
            ])
        },
    })
    const { enviar, limpar } = useEnvioUnico(envio)
    return (
        <section aria-labelledby="conta-senha" className="flex flex-col gap-3">
            <h2
                id="conta-senha"
                ref={titulo}
                tabIndex={-1}
                className="rounded-couro font-titulo text-2xl font-semibold tracking-tight outline-none focus-visible:ring-2 focus-visible:ring-acento"
            >
                Senha
            </h2>
            <p className="text-sm text-suave">
                Para trocar, confirme com a senha atual. As outras sessões abertas da sua conta, em qualquer empresa ou
                portal, são encerradas; esta continua. Você recebe um e-mail avisando da troca.
                {comTrocaDeEmail && ' Uma troca de e-mail pendente é cancelada.'}
            </p>
            <FormularioSenha
                key={versao}
                ocupado={envio.isPending}
                erro={envio.isError ? envio.error : null}
                comSegundoFator={conta.data?.segundoFator?.ligado}
                aoEnviar={enviar}
                aoLimparErro={limpar}
            />
        </section>
    )
}

interface DadosDaTroca {
    atual: string
    nova: string
    codigo?: string
}

function FormularioSenha({
    ocupado,
    erro,
    comSegundoFator,
    aoEnviar,
    aoLimparErro,
}: {
    ocupado: boolean
    erro: unknown
    comSegundoFator?: boolean
    aoEnviar: (dados: DadosDaTroca) => void
    aoLimparErro: () => void
}) {
    const [atual, setAtual] = useState('')
    const [nova, setNova] = useState('')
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
                aoEnviar({ atual, nova, codigo: pedeCodigo ? String(codigo) : undefined })
            }}
        >
            {mensagem && <Alerta>{mensagem}</Alerta>}
            <CampoSenha
                name="senhaAtual"
                rotulo="Senha atual"
                autoComplete="current-password"
                value={atual}
                onChange={setAtual}
                isRequired
            />
            <CampoSenha
                name="senhaNova"
                rotulo="Senha nova"
                autoComplete="new-password"
                descricao={`Pelo menos ${SENHA_MINIMA} caracteres.`}
                value={nova}
                onChange={setNova}
                validate={validarSenha}
                isRequired
            />
            <CampoSenha
                name="confirmacao"
                rotulo="Repita a senha nova"
                autoComplete="new-password"
                validate={(valor) => (valor !== nova ? 'As senhas não são iguais.' : null)}
                isRequired
            />
            {pedeCodigo && <CampoCodigo aoTrocar={aoLimparErro} />}
            <div>
                <Botao type="submit" isPending={ocupado}>
                    Trocar senha
                </Botao>
            </div>
        </Form>
    )
}

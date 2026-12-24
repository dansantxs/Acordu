import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { useEffect, useRef } from 'react'
import { linkRecusado } from '@/features/sessao/linkInvalido'
import { mensagemDeErro } from '@/shared/api/mensagens'
import { faleComOFornecedor } from '@/shared/config/fornecedor'
import { consultaPerfil } from '@/shared/sessao/perfil'
import { descartarTokenDeLink, type TipoDeLink } from '@/shared/sessao/tokenDaUrl'
import { useSessao } from '@/shared/sessao/useSessao'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { cancelarPeloAviso, confirmarTrocaEmail, consultaConta } from './email'

/**
 * Páginas dos links da troca de e-mail (F20d; F20-12, F20-14, F20-16; design do F20, D11), em `routes/_acesso/conta/email`.
 * A página pede um clique antes do `POST`: o leitor de links do provedor de e-mail abre a página, mas não confirma nem
 * cancela sozinho. Funciona com ou sem sessão. O link que não vale (vencido, já usado, cancelado, substituído) recebe a
 * mesma mensagem, sem o motivo. Depois do clique o botão sai: o foco vai para o resultado, para não se perder no corpo da
 * página.
 */
export function ConfirmacaoDaTrocaDeEmail({ token }: { token: string | null }) {
    return (
        <LinkDaTroca
            token={token}
            tipo="troca-email"
            explicacao="Para trocar o e-mail da sua conta do Acordu por este endereço, confirme abaixo. Depois da confirmação, você passa a entrar só com ele."
            acao="Confirmar o novo e-mail"
            enviar={confirmarTrocaEmail}
            sucesso="E-mail trocado. A partir de agora, entre no Acordu com este endereço."
            recusa="Este link de confirmação não vale mais: ele vence em 48 horas e para de funcionar quando a troca é cancelada ou pedida de novo. Em Minha conta dá para pedir a troca outra vez."
        />
    )
}

export function CancelamentoPeloAviso({ token }: { token: string | null }) {
    return (
        <LinkDaTroca
            token={token}
            tipo="nao-fui-eu"
            explicacao="Se não foi você que pediu a troca do e-mail da sua conta do Acordu, cancele abaixo: o link enviado ao endereço novo deixa de valer e o e-mail da conta continua o mesmo."
            acao="Cancelar a troca"
            enviar={cancelarPeloAviso}
            sucesso={`Troca cancelada: o e-mail da conta continua o mesmo. Troque a senha pelo "Esqueci a senha" e, para contar o que aconteceu, ${faleComOFornecedor()}.`}
            recusa={`Este link não vale mais: a troca já foi confirmada, cancelada ou venceu. Se o e-mail da sua conta foi trocado sem você pedir, ${faleComOFornecedor()}.`}
        />
    )
}

function LinkDaTroca({
    token,
    tipo,
    explicacao,
    acao,
    enviar,
    sucesso,
    recusa,
}: {
    token: string | null
    tipo: TipoDeLink
    explicacao: string
    acao: string
    enviar: (token: string) => Promise<void>
    sucesso: string
    recusa: string
}) {
    const consultas = useQueryClient()
    const { situacao } = useSessao()
    const resultado = useRef<HTMLDivElement>(null)
    const envio = useMutation({
        mutationFn: () => enviar(token ?? ''),
        onSuccess: async () => {
            descartarTokenDeLink(tipo)
            await Promise.all([
                consultas.invalidateQueries({ queryKey: consultaPerfil.queryKey }),
                consultas.invalidateQueries({ queryKey: consultaConta.queryKey }),
            ])
        },
        onError: (erro) => {
            if (linkRecusado(erro)) descartarTokenDeLink(tipo)
        },
    })
    const terminou = envio.isSuccess || envio.isError
    useEffect(() => {
        if (terminou) resultado.current?.focus()
    }, [terminou])

    const seguir =
        situacao === 'ativa'
            ? { to: '/' as const, texto: 'Ir para o Acordu' }
            : { to: '/entrar' as const, texto: 'Entrar' }

    return (
        <div className="flex flex-col gap-4">
            {token === null ? (
                <Alerta>{recusa}</Alerta>
            ) : terminou ? (
                <div
                    ref={resultado}
                    tabIndex={-1}
                    className="rounded-couro outline-none focus-visible:ring-2 focus-visible:ring-acento"
                >
                    {envio.isSuccess ? (
                        <Alerta tom="sucesso">{sucesso}</Alerta>
                    ) : linkRecusado(envio.error) ? (
                        <Alerta>{recusa}</Alerta>
                    ) : (
                        <Alerta>{mensagemDeErro(envio.error)}</Alerta>
                    )}
                </div>
            ) : (
                <>
                    <p className="text-sm text-suave">{explicacao}</p>
                    <div>
                        <Botao isPending={envio.isPending} onPress={() => envio.mutate()}>
                            {acao}
                        </Botao>
                    </div>
                </>
            )}
            <Link to={seguir.to} className="font-semibold text-acento-texto underline-offset-4 hover:underline">
                {seguir.texto}
            </Link>
        </div>
    )
}

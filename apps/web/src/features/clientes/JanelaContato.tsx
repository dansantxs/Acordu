import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Form } from 'react-aria-components'
import { errosDeCampo } from '@/shared/api/mensagens'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { formatarTelefone } from '@/shared/format/mascaras'
import { CampoMascarado } from '@/shared/ui/CampoMascarado'
import { CampoTexto } from '@/shared/ui/CampoTexto'
import { Janela } from '@/shared/ui/Janela'
import { LegendaObrigatorios } from '@/shared/ui/Rotulo'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { mensagemNaFicha, useReleituraNoConflito } from './conflito'
import { adicionarContato, editarContato, opcional, type Cliente, type Contato, type DadosContato } from './consultas'

/** Adicionar (sem `contato`) ou editar um contato do cliente. */
export function JanelaContato({
    cliente,
    contato,
    aberta,
    aoMudar,
}: {
    cliente: Cliente
    contato?: Contato
    aberta: boolean
    aoMudar: (aberta: boolean) => void
}) {
    const consultas = useQueryClient()
    const relerNoConflito = useReleituraNoConflito(cliente.id)
    const envio = useMutation({
        mutationFn: (dados: DadosContato) =>
            contato ? editarContato(cliente, contato, dados) : adicionarContato(cliente, dados),
        onSuccess: async () => {
            await consultas.invalidateQueries({ queryKey: ['clientes'] })
            aoMudar(false)
        },
        onError: relerNoConflito,
    })
    const { enviar } = useEnvioUnico(envio)
    const mensagem = envio.isError ? mensagemNaFicha(envio.error, true) : null
    const mudar = (estado: boolean) => {
        if (!estado) envio.reset()
        aoMudar(estado)
    }

    return (
        <Janela
            titulo={contato ? 'Editar contato' : 'Novo contato'}
            aberta={aberta}
            aoMudar={mudar}
            ocupada={envio.isPending}
        >
            <Form
                className="flex flex-col gap-4"
                validationErrors={errosDeCampo(envio.error)}
                onSubmit={(evento) => {
                    evento.preventDefault()
                    const dados = new FormData(evento.currentTarget)
                    enviar({
                        nome: String(dados.get('nome')).trim(),
                        email: String(dados.get('email')).trim(),
                        telefone: opcional(dados.get('telefone')),
                        cargo: opcional(dados.get('cargo')),
                    })
                }}
            >
                <LegendaObrigatorios />
                {mensagem && <Alerta>{mensagem}</Alerta>}
                <CampoTexto name="nome" rotulo="Nome" defaultValue={contato?.nome} isRequired autoFocus />
                <CampoTexto
                    name="email"
                    type="email"
                    rotulo="E-mail"
                    descricao="Recebe os avisos das solicitações e, se convidado, entra no portal com ele."
                    defaultValue={contato?.email}
                    isRequired
                />
                <div className="grid gap-4 sm:grid-cols-2">
                    <CampoMascarado
                        name="telefone"
                        type="tel"
                        rotulo="Telefone"
                        mascara={formatarTelefone}
                        defaultValue={contato?.telefone}
                    />
                    <CampoTexto name="cargo" rotulo="Cargo" defaultValue={contato?.cargo ?? ''} />
                </div>
                <div className="flex justify-end gap-3">
                    <Botao variante="secundario" onPress={() => mudar(false)} isDisabled={envio.isPending}>
                        Cancelar
                    </Botao>
                    <Botao grava type="submit" isPending={envio.isPending}>
                        {contato ? 'Salvar' : 'Adicionar contato'}
                    </Botao>
                </div>
            </Form>
        </Janela>
    )
}

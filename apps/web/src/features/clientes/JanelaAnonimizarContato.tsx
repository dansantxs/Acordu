import { useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { useEffect, useId, useRef, useState } from 'react'
import { Form } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { ehFalhaDeRede, mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisar } from '@/shared/avisos/avisos'
import { normalizar } from '@/shared/format/texto'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoTexto } from '@/shared/ui/CampoTexto'
import { Janela } from '@/shared/ui/Janela'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { ehConflito, mensagemNaFicha, useReleituraNoConflito } from './conflito'
import {
    anonimizarContato,
    consultaCliente,
    consultaPreviaAnonimizacao,
    type Cliente,
    type Contato,
    type PreviaAnonimizacao,
} from './consultas'

/**
 * O nome digitado confere (F22-55)? Além de maiúsculas, acentos e espaços nas pontas, passa por cima do que não se vê ou não se
 * consegue digitar igual: espaço repetido, caractere invisível colado de outro programa e o apóstrofo curvo do celular.
 */
function mesmoNome(digitado: string, nome: string): boolean {
    const limpar = (texto: string) =>
        normalizar(texto.replace(/\p{Cf}/gu, '').replace(/[’‘]/g, "'"))
            .replace(/\s+/g, ' ')
            .trim()
    return digitado.trim() !== '' && limpar(digitado) === limpar(nome)
}

/** Sem a resposta, a anonimização pode ter sido gravada: não dá para dizer que falhou nem que valeu (F22-60). */
const semResposta = (erro: unknown) => ehFalhaDeRede(erro) || (erro instanceof ErroApi && erro.status >= 500)

const mensagemDaFalha = (erro: unknown) =>
    semResposta(erro)
        ? 'O servidor não confirmou, e não dá para saber se o contato foi anonimizado. Tente de novo: repetir não causa problema.'
        : (mensagemNaFicha(erro) ?? 'Algo deu errado. Tente de novo.')

/**
 * O nome também está fora da ficha: conversas, atividade, sino, busca. O que está na tela é lido de novo, sem piscar; o que
 * ficou guardado de telas já fechadas sai do navegador, para não reaparecer nem por um instante. Ficam a sessão, que não
 * tem contato, e o que está sendo lido agora.
 */
function esquecerONome(consultas: QueryClient) {
    consultas.removeQueries({
        type: 'inactive',
        predicate: (c) => c.queryKey[0] !== 'sessao' && c.state.fetchStatus === 'idle',
    })
    void consultas.invalidateQueries({ predicate: (c) => c.queryKey[0] !== 'previa-anonimizacao' })
}

/**
 * Confirmação de anonimizar um contato (RF-CLI-12, F22d; design do F22, D8): diz o que some e o que fica, mostra a prévia e só
 * libera o botão com o nome digitado **e** a prévia na tela, para ninguém confirmar sem ver os avisos. O que acontece com a
 * conta do portal sai sempre como condição ("se não tiver outro uso"): a tela não sabe, nem pode dizer (F22-28).
 */
export function JanelaAnonimizarContato({
    cliente,
    contato: doCadastro,
    perfil,
    aoFechar,
    aoAnonimizado,
}: {
    cliente: Cliente
    /** Como está na ficha agora: relida, a janela pede o nome atual. */
    contato: Contato
    perfil: Perfil
    aoFechar: () => void
    /** O contato está anonimizado (por aqui ou por outra pessoa): fecha e mostra a lista. */
    aoAnonimizado: () => void
}) {
    const consultas = useQueryClient()
    const relerNoConflito = useReleituraNoConflito(cliente.id)
    const [digitado, setDigitado] = useState('')
    const campo = useRef<HTMLInputElement>(null)
    const descricao = useId()

    const envio = useMutation({
        mutationFn: (contato: Contato) => anonimizarContato(cliente, contato),
        // Sem rede, falha na hora: esperar a conexão voltar anonimizaria depois, sem a pessoa por perto.
        networkMode: 'always',
        onSuccess: async () => {
            await consultas.invalidateQueries({ queryKey: ['clientes'] })
            aoAnonimizado()
            // Sem o nome: o aviso fica na tela e no leitor depois de os dados serem apagados (F22-59).
            avisar('Contato anonimizado.')
            esquecerONome(consultas)
        },
        onError: async (erro, enviado) => {
            if (ehConflito(erro)) {
                await relerNoConflito(erro)
                const ficha = consultas.getQueryData(consultaCliente(cliente.id).queryKey)
                const agora = ficha?.contatos.find((c) => c.id === enviado.id)
                // Anonimizado por outra pessoa não tem prévia; com outro e-mail, a chave muda e ela é lida sozinha.
                if (!agora || (!agora.anonimizadoEm && agora.email === enviado.email)) await previa.refetch()
            } else if (semResposta(erro))
                void consultas.invalidateQueries({ queryKey: consultaCliente(cliente.id).queryKey })
        },
    })
    const { enviar } = useEnvioUnico(envio)

    // Durante o envio, o tempo real pode trazer o contato já com o rótulo: a janela segue com o que foi confirmado.
    const contato = envio.isPending ? envio.variables : doCadastro
    const anonimizado = Boolean(contato.anonimizadoEm)
    const previa = useQuery({
        ...consultaPreviaAnonimizacao(cliente.id, contato),
        enabled: !anonimizado,
    })
    // Já anonimizado por outra pessoa, ou por um envio cuja resposta se perdeu.
    useEffect(() => {
        if (anonimizado) esquecerONome(consultas)
    }, [anonimizado, consultas])
    const conferida = previa.isSuccess && !previa.isFetching
    const liberado = conferida && mesmoNome(digitado, contato.nome)

    const identificacao = [contato.email, contato.cargo, !contato.ativo && 'contato inativo']
        .filter(Boolean)
        .join(' · ')

    if (anonimizado)
        return (
            <Janela titulo="Anonimizar contato" aberta aoMudar={(aberta) => !aberta && aoAnonimizado()}>
                <div id={descricao}>
                    <Alerta tom="aviso">Este contato já está anonimizado. Não há mais nada a fazer.</Alerta>
                </div>
                <div className="flex justify-end">
                    <Botao autoFocus aria-describedby={descricao} onPress={aoAnonimizado}>
                        Fechar
                    </Botao>
                </div>
            </Janela>
        )

    return (
        <Janela
            titulo={`Anonimizar ${contato.nome}?`}
            aberta
            aoMudar={(aberta) => !aberta && aoFechar()}
            ocupada={envio.isPending}
            descritaPor={descricao}
        >
            <div id={descricao} className="flex flex-col gap-3 text-sm text-suave">
                {/* Quem é, para não confundir dois cadastros com o mesmo nome. */}
                {identificacao && <p className="font-semibold wrap-anywhere text-tinta">{identificacao}</p>}
                <p>
                    <strong className="font-semibold text-tinta">Não tem volta.</strong> O nome, o e-mail, o telefone e
                    o cargo são apagados, e o histórico passa a mostrar “Contato removido” e um número.
                </p>
                <p>
                    O acesso ao portal e os links param de funcionar. A conta dele no portal também é apagada, se não
                    tiver outro uso.
                </p>
                <p>
                    Continuam guardados: o que está escrito nas solicitações e nas mensagens, os anexos e os dados do
                    cliente. O registro de auditoria, com o IP, fica por até 12 meses, e as cópias de segurança, por até
                    14 dias.
                </p>
            </div>
            <div role="status" className="flex flex-col gap-3 text-sm">
                {previa.isError ? null : conferida ? (
                    <Avisos previa={previa.data} cliente={cliente} perfil={perfil} />
                ) : (
                    <p className="text-suave">Conferindo as solicitações, a triagem e os outros cadastros…</p>
                )}
            </div>
            {previa.isError && (
                <Alerta>
                    <span className="flex flex-col items-start gap-2">
                        <span>
                            Não deu para conferir as solicitações, a triagem e os outros cadastros, e sem isso não dá
                            para anonimizar. {mensagemDeErro(previa.error)}
                        </span>
                        <Botao
                            variante="secundario"
                            onPress={() => {
                                // Este botão some enquanto confere: o foco vai para o campo.
                                campo.current?.focus()
                                void consultas.invalidateQueries({ queryKey: consultaCliente(cliente.id).queryKey })
                                void previa.refetch()
                            }}
                        >
                            Tentar de novo
                        </Botao>
                    </span>
                </Alerta>
            )}
            <Form
                className="flex flex-col gap-5"
                onSubmit={(evento) => {
                    evento.preventDefault()
                    if (liberado) enviar(contato)
                }}
            >
                <CampoTexto
                    name="confirmacao"
                    rotulo="Nome do contato"
                    descricao={`Para confirmar, digite: ${contato.nome}`}
                    value={digitado}
                    onChange={setDigitado}
                    refEntrada={campo}
                    autoComplete="off"
                    spellCheck="false"
                    isRequired
                    className="wrap-anywhere"
                />
                {envio.isError && <Alerta>{mensagemDaFalha(envio.error)}</Alerta>}
                <div className="flex flex-wrap justify-end gap-3">
                    <Botao variante="secundario" onPress={aoFechar} isDisabled={envio.isPending}>
                        Voltar
                    </Botao>
                    <Botao
                        grava
                        type="submit"
                        isPending={envio.isPending}
                        isDisabled={!liberado && !envio.isPending}
                        className="!bg-vermelho !text-botao-tinta"
                    >
                        Anonimizar contato
                    </Botao>
                </div>
            </Form>
        </Janela>
    )
}

/** O que a prévia achou (F22-56 a F22-58). Sem nada, diz que conferiu. */
function Avisos({ previa, cliente, perfil }: { previa: PreviaAnonimizacao; cliente: Cliente; perfil: Perfil }) {
    const solicitacoes = Number(previa.solicitacoesEmAberto)
    const triagem = Number(previa.itensNaTriagem)
    const outros = previa.outrosCadastros
    if (solicitacoes === 0 && triagem === 0 && outros.length === 0)
        return (
            <p className="text-suave">
                Ele não tem solicitação em aberto, e-mail na triagem nem outro cadastro na sua empresa com o mesmo
                e-mail.
            </p>
        )
    return (
        <ul className="flex flex-col gap-2 rounded-couro border border-ambar/40 bg-ambar-suave px-3 py-2 text-ambar-texto">
            {solicitacoes > 0 && (
                <li>
                    {solicitacoes === 1
                        ? 'Ele é o contato de 1 solicitação em aberto. Ela continua com a equipe, e ele deixa de receber os avisos dela.'
                        : `Ele é o contato de ${solicitacoes} solicitações em aberto. Elas continuam com a equipe, e ele deixa de receber os avisos delas.`}
                </li>
            )}
            {triagem > 0 && (
                <li>
                    {triagem === 1
                        ? 'Há 1 e-mail na triagem mandado pelo endereço dele. Ele não é apagado agora: fica até a equipe tratá-lo ou por até 30 dias.'
                        : `Há ${triagem} e-mails na triagem mandados pelo endereço dele. Eles não são apagados agora: ficam até a equipe tratá-los ou por até 30 dias.`}
                    {/* A mesma permissão do menu e da rota da Triagem. */}
                    {pode(perfil, 'solicitacao.criar') && (
                        <>
                            {' '}
                            <Link to="/triagem" className="font-semibold underline underline-offset-4">
                                Abrir a triagem
                            </Link>
                        </>
                    )}
                </li>
            )}
            {outros.length > 0 && (
                <li>
                    {outros.length === 1
                        ? 'O mesmo e-mail está em outro cadastro da sua empresa, que não muda. Anonimize-o à parte:'
                        : `O mesmo e-mail está em outros ${outros.length} cadastros da sua empresa, que não mudam. Anonimize cada um à parte:`}
                    <ul className="mt-1 list-disc pl-5">
                        {outros.map((o, i) => (
                            <li key={i} className="wrap-anywhere">
                                {o.cliente.id === cliente.id ? (
                                    'neste mesmo cliente'
                                ) : (
                                    <Link
                                        to="/clientes/$id"
                                        params={{ id: o.cliente.id }}
                                        search={{ secao: 'contatos' }}
                                        className="font-semibold underline underline-offset-4"
                                    >
                                        {o.cliente.nome}
                                    </Link>
                                )}
                                {!o.ativo && ' (contato inativo)'}
                            </li>
                        ))}
                    </ul>
                </li>
            )}
        </ul>
    )
}

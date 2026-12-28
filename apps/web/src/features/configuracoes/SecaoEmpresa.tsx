import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRouter } from '@tanstack/react-router'
import { useState } from 'react'
import { Form, Switch } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { lerTextosSla, TabelaSla, textosSla } from '@/features/contratos/TabelaSla'
import { errosDeCampo, mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisar, avisarErro } from '@/shared/avisos/avisos'
import { faleComOFornecedor } from '@/shared/config/fornecedor'
import {
    dataNoFuso,
    ROTULO_SITUACAO,
    ultimoDiaDoTeste,
    useBloqueioDeGravacao,
    type Tenant,
} from '@/shared/sessao/gravacao'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoTexto } from '@/shared/ui/CampoTexto'
import { LegendaObrigatorios } from '@/shared/ui/Rotulo'
import { useEnvioUnico } from '@/shared/ui/useEnvioUnico'
import { alterarRecebimentoEmail, consultaEmpresa, salvarEmpresa, type Empresa } from './consultas'
import { CabecalhoSecao } from './TelaConfiguracoes'

/**
 * Empresa (F5b): a situação da conta (F14-12), o nome, para onde vão as respostas dos clientes e o SLA que os contratos
 * novos sugerem, para quem tem `configuracao.gerenciar`. O recebimento por e-mail (F15-02, F15-08) aparece a toda a
 * equipe: o endereço para passar aos clientes, com copiar, e se está ligado; ligar e desligar, só para quem gerencia.
 */
export function SecaoEmpresa({ perfil }: { perfil: Perfil }) {
    const empresa = useQuery(consultaEmpresa)
    const gerencia = pode(perfil, 'configuracao.gerenciar')
    return (
        <>
            <CabecalhoSecao titulo="Empresa">
                {gerencia
                    ? 'O nome aparece para a equipe e, se o portal não tiver um nome próprio, para os clientes.'
                    : 'O endereço para os clientes pedirem por e-mail. Os demais dados da empresa ficam com quem gerencia as configurações.'}
            </CabecalhoSecao>
            {gerencia && <SituacaoDaEmpresa tenant={perfil.tenant} />}
            {empresa.isPending ? (
                <p className="text-sm text-suave">Carregando…</p>
            ) : empresa.isError ? (
                <Alerta>{mensagemDeErro(empresa.error)}</Alerta>
            ) : (
                <>
                    <RecebimentoPorEmail empresa={empresa.data} perfil={perfil} gerencia={gerencia} />
                    {gerencia && <Formulario empresa={empresa.data} />}
                </>
            )}
        </>
    )
}

/**
 * Endereço de entrada e opção de recebimento (F15-02; design do F15, D2 e D9). A empresa de demonstração não tem
 * endereço (F15-08): a seção não aparece. Sem o domínio de entrada no ambiente (F15-94), diz que não está disponível.
 */
function RecebimentoPorEmail({ empresa, perfil, gerencia }: { empresa: Empresa; perfil: Perfil; gerencia: boolean }) {
    const consultas = useQueryClient()
    const [copiado, setCopiado] = useState(false)
    const bloqueio = useBloqueioDeGravacao()
    const alteracao = useMutation({
        mutationFn: alterarRecebimentoEmail,
        onSuccess: (novo) => {
            consultas.setQueryData(consultaEmpresa.queryKey, { ...empresa, ...novo })
            avisar(novo.recebimentoEmail ? 'Recebimento por e-mail ligado.' : 'Recebimento por e-mail desligado.')
        },
        onError: (erro) => {
            avisarErro(erro)
            void consultas.invalidateQueries({ queryKey: consultaEmpresa.queryKey })
        },
    })
    if (perfil.tenant.demonstracao) return null
    const endereco = empresa.enderecoEntrada
    const ligado = alteracao.isPending ? Boolean(alteracao.variables) : empresa.recebimentoEmail

    return (
        <section aria-labelledby="recebimento-email" className="mb-6 flex max-w-2xl flex-col gap-2">
            <h3 id="recebimento-email" className="text-sm font-semibold">
                Recebimento por e-mail
            </h3>
            {!endereco ? (
                <p className="text-sm text-suave">O recebimento por e-mail não está disponível neste ambiente.</p>
            ) : (
                <>
                    <p className="text-sm text-suave">
                        O cliente manda um e-mail a este endereço e a solicitação abre sozinha, com protocolo. As
                        respostas aos avisos entram na conversa, e o que não dá para atribuir a um contato vai para a
                        Triagem.
                    </p>
                    <div className="flex flex-col gap-1">
                        <label htmlFor="endereco-entrada" className="text-sm font-semibold">
                            Endereço de entrada
                        </label>
                        <div className="flex gap-2">
                            <input
                                id="endereco-entrada"
                                readOnly
                                value={endereco}
                                onFocus={(e) => e.currentTarget.select()}
                                className="min-w-0 flex-1 rounded-couro border border-linha bg-trilho px-3 py-2 text-sm"
                            />
                            <Botao
                                variante="secundario"
                                onPress={() =>
                                    void navigator.clipboard
                                        ?.writeText(endereco)
                                        .then(() => setCopiado(true))
                                        .catch(() => undefined)
                                }
                            >
                                {copiado ? 'Copiado' : 'Copiar'}
                            </Botao>
                        </div>
                    </div>
                    {gerencia ? (
                        <Switch
                            isSelected={ligado}
                            isDisabled={alteracao.isPending || bloqueio.bloqueado}
                            aria-describedby={bloqueio.descritoPor}
                            onChange={(novo) => alteracao.mutate(novo)}
                            className="group flex items-center gap-2 py-2 text-sm"
                        >
                            <span
                                aria-hidden="true"
                                className="flex h-5 w-9 items-center rounded-full bg-trilho p-0.5 transition group-data-[disabled]:opacity-60 group-data-[focus-visible]:ring-2 group-data-[focus-visible]:ring-acento group-data-[selected]:bg-acento"
                            >
                                <span className="block size-4 rounded-full bg-superficie shadow transition group-data-[selected]:translate-x-4" />
                            </span>
                            Receber solicitações por e-mail
                        </Switch>
                    ) : (
                        <p className="text-sm">
                            {empresa.recebimentoEmail
                                ? 'O recebimento está ligado: os e-mails a este endereço abrem solicitações.'
                                : 'O recebimento está desligado: os e-mails a este endereço não são recebidos.'}
                        </p>
                    )}
                    {gerencia && (
                        <p className="text-xs text-suave">
                            {ligado
                                ? 'Ligado: os e-mails que chegarem daqui em diante abrem solicitações.'
                                : 'Desligado: os e-mails a este endereço são ignorados, sem resposta a quem mandou.'}
                        </p>
                    )}
                </>
            )}
        </section>
    )
}

/**
 * Situação da conta, só para ler (F14-12): quem a muda é o fornecedor (ativar, prorrogar, cancelar; F14-65 a F14-68), pelo
 * canal da decisão 14 do G2. Vem do perfil (`/auth/eu`), sem consulta a mais.
 */
function SituacaoDaEmpresa({ tenant }: { tenant: Tenant }) {
    const fuso = tenant.fusoHorario
    return (
        <section aria-labelledby="situacao-empresa" className="mb-6 flex max-w-2xl flex-col gap-2">
            <h3 id="situacao-empresa" className="text-sm font-semibold">
                Situação da conta
            </h3>
            <dl className="grid gap-x-6 gap-y-1 text-sm sm:grid-cols-[auto_1fr]">
                <dt className="text-suave">Situação</dt>
                <dd>{ROTULO_SITUACAO[tenant.situacao]}</dd>
                {tenant.situacao === 'TESTE' && tenant.fimDoTeste && (
                    <>
                        <dt className="text-suave">Fim do teste</dt>
                        <dd>{ultimoDiaDoTeste(tenant.fimDoTeste, fuso)}</dd>
                    </>
                )}
                {tenant.somenteLeituraDesde && (
                    <>
                        <dt className="text-suave">Só leitura desde</dt>
                        <dd>{dataNoFuso(tenant.somenteLeituraDesde, fuso)}</dd>
                    </>
                )}
                {tenant.expurgoPrevistoEm && (
                    <>
                        <dt className="text-suave">Dados guardados até</dt>
                        <dd>{dataNoFuso(tenant.expurgoPrevistoEm, fuso)}</dd>
                    </>
                )}
            </dl>
            <p className="text-xs text-suave">{`Para ativar ou cancelar a conta, ${faleComOFornecedor()}.`}</p>
        </section>
    )
}

function Formulario({ empresa }: { empresa: Empresa }) {
    const consultas = useQueryClient()
    const roteador = useRouter()
    const [sla, setSla] = useState(() => textosSla(empresa.slaPadrao))
    const [invalidos, setInvalidos] = useState<string[]>([])
    const envio = useMutation({
        mutationFn: salvarEmpresa,
        onSuccess: async (salva) => {
            consultas.setQueryData(consultaEmpresa.queryKey, salva)
            // Por prefixo: atualiza também o que deriva da empresa (o passo dos primeiros passos no Hoje).
            await consultas.invalidateQueries({ queryKey: consultaEmpresa.queryKey })
            // O nome da empresa vem no perfil (capa lateral, troca de empresa).
            await consultas.invalidateQueries({ queryKey: ['sessao', 'eu'] })
            await roteador.invalidate()
            avisar('Dados da empresa salvos.')
        },
    })
    const { enviar } = useEnvioUnico(envio)
    const erroSla = envio.error instanceof ErroApi ? envio.error.doCampo('slaPadrao') : undefined
    return (
        <Form
            className="flex max-w-2xl flex-col gap-5"
            validationErrors={errosDeCampo(envio.error)}
            onSubmit={(evento) => {
                evento.preventDefault()
                const dados = new FormData(evento.currentTarget)
                const { prazos, invalidos: ruins } = lerTextosSla(sla)
                setInvalidos(ruins)
                if (ruins.length) return
                enviar({
                    nome: String(dados.get('nome')).trim(),
                    responderPara: String(dados.get('responderPara') ?? '').trim() || null,
                    slaPadrao: prazos,
                })
            }}
        >
            <LegendaObrigatorios />
            {envio.isError && mensagemDeErro(envio.error) && <Alerta>{mensagemDeErro(envio.error)}</Alerta>}
            <CampoTexto name="nome" rotulo="Nome da empresa" defaultValue={empresa.nome} maxLength={200} isRequired />
            <CampoTexto
                name="responderPara"
                rotulo="Responder para"
                type="email"
                defaultValue={empresa.responderPara ?? ''}
                descricao="Quando o cliente responde um e-mail do Acordu, a resposta vai para este endereço; com o recebimento por e-mail ligado, ela entra na conversa da solicitação. Vazio: a resposta não chega a ninguém, e o cliente responde pelo portal."
            />
            <fieldset className="flex flex-col gap-2">
                <legend className="text-sm font-semibold">SLA padrão dos contratos novos (horas úteis)</legend>
                <p className="text-xs text-suave">
                    {empresa.slaPersonalizado
                        ? 'Já vem preenchido em cada contrato novo, que pode ter os seus prazos. Mudar aqui não altera contratos existentes.'
                        : 'Por enquanto, a sugestão do Acordu. Ajuste ao que a empresa costuma combinar; contratos existentes não mudam.'}
                </p>
                {erroSla && <p className="text-sm text-vermelho">{erroSla}</p>}
                <TabelaSla valores={sla} aoMudar={setSla} invalidos={invalidos} />
            </fieldset>
            <div>
                <Botao grava type="submit" isPending={envio.isPending}>
                    Salvar
                </Botao>
            </div>
        </Form>
    )
}

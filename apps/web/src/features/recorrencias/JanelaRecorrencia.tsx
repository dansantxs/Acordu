import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Form, Label, Radio, RadioGroup } from 'react-aria-components'
import { pode } from '@/features/casca/navegacao'
import { CampoCliente } from '@/features/clientes/CampoCliente'
import { consultaEtiquetas, opcional } from '@/features/clientes/consultas'
import { consultaContratosAtivos } from '@/features/solicitacoes/consultas'
import { TIPO_CONTRATO } from '@/features/solicitacoes/rotulos'
import { errosDeCampo, mensagemDeErro } from '@/shared/api/mensagens'
import { ErroApi } from '@/shared/api/problema'
import { avisar } from '@/shared/avisos/avisos'
import { consultaEquipe } from '@/shared/equipe/consultaEquipe'
import { dataCurta, diaPorExtenso, hojeNoFuso } from '@/shared/format/datas'
import { formatarDuracao, lerDuracao } from '@/shared/format/duracao'
import type { Perfil } from '@/shared/sessao/perfil'
import { Alerta } from '@/shared/ui/Alerta'
import { Botao } from '@/shared/ui/Botao'
import { CampoSelecao } from '@/shared/ui/CampoSelecao'
import { CampoTexto } from '@/shared/ui/CampoTexto'
import { Janela } from '@/shared/ui/Janela'
import { Marcador } from '@/shared/ui/Marcador'
import { LegendaObrigatorios } from '@/shared/ui/Rotulo'
import { CampoEtiquetaAlvo } from './CampoEtiquetaAlvo'
import {
    criarRecorrencia,
    descreverAntecedencia,
    descreverRegra,
    editarRecorrencia,
    NOME_DIA_SEMANA,
    PERIODICIDADE,
    previaDaRegra,
    previaDoAlvo,
    type ClientesNoAlvo,
    type ParametrosAlvo,
    type Periodicidade,
    type Recorrencia,
    type Regra,
    type TipoContrato,
} from './consultas'

/**
 * Criar ou editar recorrência (RF-REC-01/02, F4c): o alvo, o modelo da tarefa que vai ser gerada e a regra, com as
 * próximas datas calculadas pela API enquanto se digita (decisão 5 do F4). O alvo é um cliente ou os clientes com uma
 * etiqueta (F18-60); o tipo do alvo fica fixo depois de criada (F18-63), e na por cliente o cliente também.
 */
export function JanelaRecorrencia({
    perfil,
    aberta,
    aoMudar,
    recorrencia,
    aoSalvar,
}: {
    perfil: Perfil
    aberta: boolean
    aoMudar: (aberta: boolean) => void
    recorrencia?: Recorrencia
    aoSalvar: (r: Recorrencia) => void
}) {
    return (
        <Janela
            titulo={recorrencia ? 'Editar recorrência' : 'Nova recorrência'}
            aberta={aberta}
            aoMudar={aoMudar}
            larga
        >
            {aberta && (
                <Formulario
                    perfil={perfil}
                    recorrencia={recorrencia}
                    aoFechar={() => aoMudar(false)}
                    aoSalvar={aoSalvar}
                />
            )}
        </Janela>
    )
}

/** O valor depois de `ms` sem mudar: a prévia não chama a API a cada tecla. */
function useAssentado<T>(valor: T, ms = 300): T {
    const [assentado, setAssentado] = useState(valor)
    useEffect(() => {
        const t = setTimeout(() => setAssentado(valor), ms)
        return () => clearTimeout(t)
    }, [valor, ms])
    return assentado
}

const inteiro = (texto: string, min: number, max: number): number | null => {
    const n = Number(texto)
    return texto.trim() !== '' && Number.isInteger(n) && n >= min && n <= max ? n : null
}

const estiloEntrada =
    'rounded-couro border border-linha bg-superficie px-3 py-2 text-sm text-tinta aria-[invalid]:border-vermelho'

const estiloOpcao =
    'cursor-default rounded-couro px-3 py-1 text-sm text-suave outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[selected]:bg-superficie data-[selected]:font-semibold data-[selected]:text-tinta data-[selected]:shadow-sm'

type TipoAlvo = 'CLIENTE' | 'ETIQUETA'

const TIPOS_CONTRATO = Object.keys(TIPO_CONTRATO) as TipoContrato[]

/** Como a API grava a etiqueta (aparada, espaços internos simples, F18-04): a prévia pede a mesma. */
const etiquetaNormalizada = (texto: string) => texto.replace(/\s+/g, ' ').trim()

/**
 * Os erros de campo do envio no formulário. O campo do contrato de um alvo é o do tipo no outro (`contratoId` na por
 * etiqueta, `tipoContrato` na por cliente): o erro vai para o campo que está na tela, para não sumir.
 */
function errosNoFormulario(erro: unknown, porEtiqueta: boolean): Record<string, string[]> {
    const campos = { ...errosDeCampo(erro) }
    const [naTela, foraDaTela] = porEtiqueta ? ['tipoContrato', 'contratoId'] : ['contratoId', 'tipoContrato']
    const deFora = campos[foraDaTela]
    if (deFora && !campos[naTela]) campos[naTela] = deFora
    return campos
}

function Formulario({
    perfil,
    recorrencia: r,
    aoFechar,
    aoSalvar,
}: {
    perfil: Perfil
    recorrencia?: Recorrencia
    aoFechar: () => void
    aoSalvar: (r: Recorrencia) => void
}) {
    const consultas = useQueryClient()
    const hoje = hojeNoFuso(perfil.tenant.fusoHorario)
    const [alvo, setAlvo] = useState<TipoAlvo>(r?.tipoAlvo === 'ETIQUETA' ? 'ETIQUETA' : 'CLIENTE')
    const porEtiqueta = alvo === 'ETIQUETA'
    const [etiqueta, setEtiqueta] = useState(r?.etiqueta ?? '')
    const [etiquetaFaltando, setEtiquetaFaltando] = useState(false)
    // Mudou a etiqueta depois do último envio: o erro do envio em `etiqueta` sai do campo, como nos outros campos
    // (o `validationErrors` do `Form` some quando o campo muda). Só o do envio: os outros erros continuam.
    const [etiquetaMudouDesdeEnvio, setEtiquetaMudouDesdeEnvio] = useState(false)
    const [tipoContrato, setTipoContrato] = useState<TipoContrato | null>(r?.tipoContrato ?? null)
    const [clienteId, setClienteId] = useState<string | null>(r?.clienteId ?? null)
    const [contrato, setContrato] = useState<string | null>(r?.contratoId ?? null)
    const [responsavel, setResponsavel] = useState<string | null>(r?.modelo.responsavelId ?? null)
    const [visivel, setVisivel] = useState(r?.modelo.visivelCliente ?? false)
    const [periodicidade, setPeriodicidade] = useState<Periodicidade>(r?.regra.periodicidade ?? 'MENSAL')
    const [dia, setDia] = useState(String(r?.regra.diaReferencia ?? Number(hoje.slice(8, 10))))
    const [antecedencia, setAntecedencia] = useState(String(r?.regra.antecedenciaDias ?? 3))
    const [inicio, setInicio] = useState(r?.regra.inicio ?? '')
    const [fim, setFim] = useState(r?.regra.fim ?? '')
    const [estimativaInvalida, setEstimativaInvalida] = useState(false)
    const equipe = useQuery(consultaEquipe)
    const contratos = useQuery({
        ...consultaContratosAtivos(clienteId ?? ''),
        enabled: !porEtiqueta && clienteId !== null,
    })
    // Sugestões só para quem vê clientes (F18-62): sem `cliente.ver`, a etiqueta é digitada.
    const sugereEtiquetas = pode(perfil, 'cliente.ver')
    const etiquetas = useQuery({ ...consultaEtiquetas, enabled: porEtiqueta && sugereEtiquetas })
    // Prévia do alvo (F18-61, F18-71) com a mesma espera da prévia das datas. A rota pede `recorrencia.ver`.
    const etiquetaLimpa = etiquetaNormalizada(etiqueta)
    const parametrosAlvo: ParametrosAlvo | null =
        porEtiqueta && etiquetaLimpa && pode(perfil, 'recorrencia.ver')
            ? { etiqueta: etiquetaLimpa, tipoContrato, responsavelId: responsavel }
            : null
    const chaveAlvo = parametrosAlvo ? JSON.stringify(parametrosAlvo) : null
    const alvoAssentado = useAssentado(chaveAlvo)
    const previaAlvo = useQuery({
        queryKey: ['recorrencias', 'previa-alvo', alvoAssentado],
        queryFn: () => previaDoAlvo(JSON.parse(alvoAssentado!) as ParametrosAlvo),
        enabled: alvoAssentado !== null,
        placeholderData: keepPreviousData,
        retry: false,
    })

    const semanal = periodicidade === 'SEMANAL'
    const diaValido = inteiro(dia, 1, semanal ? 7 : 31)
    const antecedenciaValida = inteiro(antecedencia, 0, 365)
    const regra: Regra | null =
        diaValido !== null && antecedenciaValida !== null
            ? {
                  periodicidade,
                  diaReferencia: diaValido,
                  antecedenciaDias: antecedenciaValida,
                  inicio: inicio || null,
                  fim: fim || null,
              }
            : null
    // Texto, não o objeto (que é novo a cada render): a espera só recomeça quando a regra muda de fato.
    const regraAssentada = useAssentado(regra ? JSON.stringify(regra) : null)
    const previa = useQuery({
        queryKey: ['recorrencias', 'previa-regra', regraAssentada],
        queryFn: () => previaDaRegra(JSON.parse(regraAssentada!) as Regra),
        enabled: regraAssentada !== null,
        placeholderData: keepPreviousData,
        retry: false,
    })

    const envio = useMutation({
        mutationFn: (modelo: Recorrencia['modelo']) => {
            if (porEtiqueta) {
                const corpo = { etiqueta: etiquetaLimpa, tipoContrato, modelo, regra: regra! }
                return r ? editarRecorrencia(r, corpo) : criarRecorrencia(corpo)
            }
            const corpo = { contratoId: contrato, modelo, regra: regra! }
            return r ? editarRecorrencia(r, corpo) : criarRecorrencia({ ...corpo, clienteId: clienteId! })
        },
        onSuccess: async (salva) => {
            await consultas.invalidateQueries({ queryKey: ['recorrencias'] })
            avisar(
                r
                    ? 'Recorrência atualizada. Vale para as próximas tarefas.'
                    : `Recorrência "${salva.modelo.titulo}" criada.`,
            )
            aoFechar()
            aoSalvar(salva)
        },
    })
    const mensagem = envio.isError ? mensagemDeErro(envio.error) : null
    const erroDe = (campo: string, origens: unknown[] = [envio.error, previa.error, previaAlvo.error]) => {
        for (const erro of origens) if (erro instanceof ErroApi && erro.doCampo(campo)) return erro.doCampo(campo)
        return undefined
    }
    const erroEtiqueta = etiquetaFaltando
        ? 'Digite a etiqueta.'
        : etiquetaMudouDesdeEnvio
          ? erroDe('etiqueta', [previa.error, previaAlvo.error])
          : erroDe('etiqueta')
    const erroDia =
        diaValido === null ? (semanal ? 'Escolha o dia da semana.' : 'De 1 a 31.') : erroDe('regra.diaReferencia')
    const erroAntecedencia = antecedenciaValida === null ? 'De 0 a 365 dias.' : erroDe('regra.antecedenciaDias')
    // A etiqueta na por cliente é erro do alvo: não há campo dela na tela.
    const erroAlvo = erroDe('alvo') ?? (porEtiqueta ? undefined : erroDe('etiqueta'))

    return (
        <Form
            className="flex flex-col gap-5"
            validationErrors={errosNoFormulario(envio.error, porEtiqueta)}
            onSubmit={(evento) => {
                evento.preventDefault()
                setEtiquetaFaltando(porEtiqueta && !etiquetaLimpa)
                setEtiquetaMudouDesdeEnvio(false)
                if ((porEtiqueta ? !etiquetaLimpa : !clienteId) || !regra) return
                const dados = new FormData(evento.currentTarget)
                const textoEstimativa = String(dados.get('estimativa') ?? '').trim()
                const estimativa = textoEstimativa ? lerDuracao(textoEstimativa) : null
                setEstimativaInvalida(Boolean(textoEstimativa) && estimativa === null)
                if (textoEstimativa && estimativa === null) return
                const checklist = String(dados.get('checklist') ?? '')
                    .split('\n')
                    .map((l) => l.trim())
                    .filter(Boolean)
                envio.mutate({
                    titulo: String(dados.get('modelo.titulo')).trim(),
                    descricao: opcional(dados.get('modelo.descricao')),
                    responsavelId: responsavel,
                    estimativaMinutos: estimativa,
                    visivelCliente: visivel,
                    checklist: checklist.length ? checklist : null,
                })
            }}
        >
            <LegendaObrigatorios />
            {mensagem && <Alerta>{mensagem}</Alerta>}

            <fieldset className="flex flex-col gap-4">
                <legend className="mb-3 font-titulo text-lg font-semibold">A tarefa</legend>
                {r ? (
                    <p className="text-sm text-suave">
                        {porEtiqueta
                            ? 'Para os clientes com uma etiqueta. O alvo não muda depois de criada: para trocar, encerre esta e crie outra.'
                            : `Cliente: ${r.clienteNome ?? ''}`}
                    </p>
                ) : (
                    <RadioGroup
                        value={alvo}
                        onChange={(v) => setAlvo(v as TipoAlvo)}
                        orientation="horizontal"
                        className="flex flex-col gap-1"
                    >
                        <Label className="text-sm font-semibold text-tinta">Para quem</Label>
                        <div className="flex w-fit flex-wrap gap-1 rounded-couro bg-trilho p-1">
                            <Radio value="CLIENTE" className={estiloOpcao}>
                                Um cliente
                            </Radio>
                            <Radio value="ETIQUETA" className={estiloOpcao}>
                                Clientes com uma etiqueta
                            </Radio>
                        </div>
                    </RadioGroup>
                )}
                {erroAlvo && (
                    <p role="alert" className="text-sm text-vermelho">
                        {erroAlvo}
                    </p>
                )}
                {porEtiqueta ? (
                    <div className="grid gap-4 sm:grid-cols-2">
                        <CampoEtiquetaAlvo
                            valor={etiqueta}
                            aoMudar={(v) => {
                                setEtiqueta(v)
                                setEtiquetaFaltando(false)
                                setEtiquetaMudouDesdeEnvio(true)
                            }}
                            sugestoes={sugereEtiquetas ? (etiquetas.data ?? []) : null}
                            descricao="Vale para cada cliente ativo com esta etiqueta, escrita igual (maiúsculas e acentos contam)."
                            erro={erroEtiqueta}
                        />
                        <CampoSelecao
                            name="tipoContrato"
                            rotulo="Tipo de contrato"
                            descricao="As horas de cada tarefa consomem o contrato deste tipo do cliente dela, vigente na data; sem ele, ficam avulsas."
                            opcoes={TIPOS_CONTRATO.map((t) => ({ id: t, rotulo: TIPO_CONTRATO[t] }))}
                            valor={tipoContrato}
                            aoMudar={(v) => setTipoContrato(v as TipoContrato | null)}
                            vazio="Sem contrato (horas avulsas)"
                        />
                        <PreviaDoAlvo
                            pedida={parametrosAlvo !== null}
                            podeVer={pode(perfil, 'recorrencia.ver')}
                            atualizando={previaAlvo.isFetching || alvoAssentado !== chaveAlvo}
                            erro={previaAlvo.isError ? previaAlvo.error : null}
                            dados={previaAlvo.data}
                        />
                    </div>
                ) : (
                    <div className="grid gap-4 sm:grid-cols-2">
                        {!r && (
                            <CampoCliente
                                name="clienteId"
                                rotulo="Cliente"
                                valor={clienteId}
                                aoMudar={(v) => {
                                    setClienteId(v)
                                    setContrato(null)
                                }}
                                isRequired
                            />
                        )}
                        {clienteId && (
                            <CampoSelecao
                                name="contratoId"
                                rotulo="Contrato"
                                descricao="As horas das tarefas geradas consomem deste contrato."
                                opcoes={(contratos.data ?? []).map((c) => ({
                                    id: c.id,
                                    rotulo: TIPO_CONTRATO[c.tipo],
                                    detalhe: `desde ${dataCurta(c.inicio)}`,
                                }))}
                                valor={contrato}
                                aoMudar={setContrato}
                                vazio="Sem contrato (horas avulsas)"
                            />
                        )}
                    </div>
                )}
                <CampoTexto
                    name="modelo.titulo"
                    rotulo="Título"
                    defaultValue={r?.modelo.titulo ?? ''}
                    maxLength={200}
                    isRequired
                    autoFocus={Boolean(r)}
                />
                <CampoTexto
                    name="modelo.descricao"
                    rotulo="Descrição"
                    multilinha
                    defaultValue={r?.modelo.descricao ?? ''}
                />
                <div className="grid gap-4 sm:grid-cols-2">
                    <CampoSelecao
                        name="modelo.responsavelId"
                        rotulo="Responsável"
                        opcoes={(equipe.data ?? []).map((p) => ({ id: p.id, rotulo: p.nome }))}
                        valor={responsavel}
                        aoMudar={setResponsavel}
                        vazio="Sem responsável"
                        descricao={
                            porEtiqueta
                                ? 'Cada tarefa fica com o responsável do cliente; o cliente sem responsável fica com esta pessoa.'
                                : undefined
                        }
                    />
                    <div className="flex flex-col gap-1">
                        <label htmlFor="rec-estimativa" className="text-sm font-semibold">
                            Estimativa
                        </label>
                        <input
                            id="rec-estimativa"
                            name="estimativa"
                            placeholder="1h30"
                            defaultValue={
                                r?.modelo.estimativaMinutos != null
                                    ? formatarDuracao(Number(r.modelo.estimativaMinutos))
                                    : ''
                            }
                            aria-invalid={estimativaInvalida || undefined}
                            aria-describedby="rec-estimativa-d"
                            className={estiloEntrada}
                        />
                        <p
                            id="rec-estimativa-d"
                            className={`text-xs ${estimativaInvalida ? 'text-vermelho' : 'text-suave'}`}
                        >
                            {estimativaInvalida ? 'Não entendi. Use 1h30, 1:30 ou 90.' : '1h30, 1:30 ou 90 (minutos).'}
                        </p>
                    </div>
                </div>
                <CampoTexto
                    name="checklist"
                    rotulo="Checklist"
                    descricao="Um item por linha. Cada tarefa gerada nasce com a lista desmarcada."
                    multilinha
                    defaultValue={(r?.modelo.checklist ?? []).join('\n')}
                />
                <Marcador valor={visivel} aoMudar={setVisivel}>
                    O cliente vê as tarefas geradas no portal
                </Marcador>
            </fieldset>

            <fieldset className="flex flex-col gap-4">
                <legend className="mb-3 font-titulo text-lg font-semibold">Quando se repete</legend>
                <RadioGroup
                    aria-label="Periodicidade"
                    orientation="horizontal"
                    value={periodicidade}
                    onChange={(v) => {
                        const nova = v as Periodicidade
                        // O dia da semana (1–7) e o do mês (1–31) não se traduzem: trocar de tipo começa no 1.
                        if ((nova === 'SEMANAL') !== semanal) setDia('1')
                        setPeriodicidade(nova)
                    }}
                    className="flex w-fit flex-wrap gap-1 rounded-couro bg-trilho p-1"
                >
                    {(Object.keys(PERIODICIDADE) as Periodicidade[]).map((p) => (
                        <Radio
                            key={p}
                            value={p}
                            className="cursor-default rounded-couro px-3 py-1 text-sm text-suave outline-none data-[focus-visible]:ring-2 data-[focus-visible]:ring-acento data-[selected]:bg-superficie data-[selected]:font-semibold data-[selected]:text-tinta data-[selected]:shadow-sm"
                        >
                            {PERIODICIDADE[p]}
                        </Radio>
                    ))}
                </RadioGroup>
                <div className="grid gap-4 sm:grid-cols-2">
                    {semanal ? (
                        <CampoSelecao
                            rotulo="Dia da semana"
                            opcoes={NOME_DIA_SEMANA.map((nome, i) => ({ id: String(i + 1), rotulo: nome }))}
                            valor={diaValido !== null ? String(diaValido) : null}
                            aoMudar={(v) => setDia(v ?? '1')}
                            isRequired
                        />
                    ) : (
                        <CampoNumero
                            id="rec-dia"
                            rotulo="Dia do mês"
                            valor={dia}
                            aoMudar={setDia}
                            min={1}
                            max={31}
                            erro={erroDia}
                            dica="Mês sem esse dia usa o último dia."
                        />
                    )}
                    <CampoNumero
                        id="rec-antecedencia"
                        rotulo="Criar a tarefa quantos dias antes"
                        valor={antecedencia}
                        aoMudar={setAntecedencia}
                        min={0}
                        max={365}
                        erro={erroAntecedencia}
                        dica="0 cria no próprio dia; o prazo é sempre a data."
                    />
                    <CampoDataRegra
                        id="rec-inicio"
                        rotulo="Começa em"
                        valor={inicio}
                        aoMudar={setInicio}
                        erro={erroDe('regra.inicio')}
                        dica={
                            periodicidade === 'TRIMESTRAL' || periodicidade === 'ANUAL'
                                ? 'O mês do início marca o ciclo. Vazio: hoje.'
                                : 'Vazio: hoje.'
                        }
                    />
                    <CampoDataRegra
                        id="rec-fim"
                        rotulo="Termina em"
                        valor={fim}
                        aoMudar={setFim}
                        erro={erroDe('regra.fim')}
                        dica="Vazio: sem fim."
                    />
                </div>
                <section
                    aria-labelledby="rec-previa"
                    aria-live="polite"
                    className="flex flex-col gap-2 rounded-couro border border-linha bg-trilho/40 p-4 text-sm"
                >
                    <h3 id="rec-previa" className="font-semibold">
                        Próximas datas
                    </h3>
                    {regra && (
                        <p className="text-suave">
                            {descreverRegra(regra, hoje)}. {descreverAntecedencia(Number(regra.antecedenciaDias))}
                        </p>
                    )}
                    {!regra ? (
                        <p className="text-suave">Complete a regra para ver as datas.</p>
                    ) : previa.isError ? (
                        <p className="text-vermelho">{mensagemDeErro(previa.error) ?? 'Confira os campos da regra.'}</p>
                    ) : previa.data === undefined ? (
                        <p className="text-suave">Calculando…</p>
                    ) : previa.data.length === 0 ? (
                        <p className="text-suave">Nenhuma data: a regra termina antes da próxima ocorrência.</p>
                    ) : (
                        <ol className={`flex flex-wrap gap-2 ${previa.isFetching ? 'opacity-60' : ''}`}>
                            {previa.data.map((d) => (
                                <li key={d} className="rounded-couro bg-superficie px-2 py-1 tabular-nums">
                                    {diaPorExtenso(d)}
                                    {d.slice(0, 4) !== hoje.slice(0, 4) && `/${d.slice(2, 4)}`}
                                </li>
                            ))}
                        </ol>
                    )}
                </section>
            </fieldset>

            <div className="flex justify-end gap-3">
                <Botao variante="secundario" onPress={aoFechar} isDisabled={envio.isPending}>
                    Cancelar
                </Botao>
                <Botao grava type="submit" isPending={envio.isPending} isDisabled={!regra}>
                    {r ? 'Salvar' : 'Criar recorrência'}
                </Botao>
            </div>
        </Form>
    )
}

function CampoNumero({
    id,
    rotulo,
    valor,
    aoMudar,
    min,
    max,
    erro,
    dica,
}: {
    id: string
    rotulo: string
    valor: string
    aoMudar: (v: string) => void
    min: number
    max: number
    erro?: string
    dica: string
}) {
    return (
        <div className="flex flex-col gap-1">
            <label htmlFor={id} className="text-sm font-semibold">
                {rotulo}
            </label>
            <input
                id={id}
                type="number"
                inputMode="numeric"
                min={min}
                max={max}
                value={valor}
                onChange={(e) => aoMudar(e.target.value)}
                aria-invalid={erro ? true : undefined}
                aria-describedby={`${id}-d`}
                className={`${estiloEntrada} w-28`}
            />
            <p id={`${id}-d`} className={`text-xs ${erro ? 'text-vermelho' : 'text-suave'}`}>
                {erro ?? dica}
            </p>
        </div>
    )
}

function CampoDataRegra({
    id,
    rotulo,
    valor,
    aoMudar,
    erro,
    dica,
}: {
    id: string
    rotulo: string
    valor: string
    aoMudar: (v: string) => void
    erro?: string
    dica: string
}) {
    return (
        <div className="flex flex-col gap-1">
            <label htmlFor={id} className="text-sm font-semibold">
                {rotulo}
            </label>
            <input
                id={id}
                type="date"
                value={valor}
                onChange={(e) => aoMudar(e.target.value)}
                aria-invalid={erro ? true : undefined}
                aria-describedby={`${id}-d`}
                className={estiloEntrada}
            />
            <p id={`${id}-d`} className={`text-xs ${erro ? 'text-vermelho' : 'text-suave'}`}>
                {erro ?? dica}
            </p>
        </div>
    )
}

/**
 * Quantos clientes ativos estão no alvo hoje e, aberta, a lista deles (F18-61), da prévia do alvo (F18-71): o
 * contrato que as horas consumiriam (só com `contrato.ver`; sem ela, se tem contrato do tipo, F18-75) e o responsável
 * que cada tarefa teria. Só a contagem é anunciada; a lista abre por um botão.
 */
function PreviaDoAlvo({
    pedida,
    podeVer,
    atualizando,
    erro,
    dados,
}: {
    pedida: boolean
    podeVer: boolean
    atualizando: boolean
    erro: unknown
    dados: ClientesNoAlvo | undefined
}) {
    const [aberta, setAberta] = useState(false)
    if (!podeVer) return null
    const quantidade = dados ? Number(dados.quantidade) : 0
    return (
        <section
            aria-labelledby="rec-alvo"
            className="flex flex-col gap-2 rounded-couro border border-linha bg-trilho/40 p-4 text-sm sm:col-span-2"
        >
            <h3 id="rec-alvo" className="font-semibold">
                Clientes no alvo hoje
            </h3>
            <div aria-live="polite" className={atualizando && dados ? 'opacity-60' : ''}>
                {!pedida ? (
                    <p className="text-suave">Digite a etiqueta para ver quantos clientes ativos a têm.</p>
                ) : erro ? (
                    <p className="text-vermelho">{mensagemDeErro(erro) ?? 'Confira a etiqueta.'}</p>
                ) : dados === undefined ? (
                    <p className="text-suave">Contando…</p>
                ) : quantidade === 0 ? (
                    <p className="text-suave">
                        Nenhum cliente ativo tem esta etiqueta hoje. Dá para salvar, mas nenhuma tarefa é gerada até
                        algum cliente ativo ter a etiqueta.
                    </p>
                ) : (
                    <p>
                        {quantidade === 1 ? '1 cliente ativo tem' : `${quantidade} clientes ativos têm`} esta etiqueta
                        hoje.
                    </p>
                )}
            </div>
            {pedida && !erro && dados && quantidade > 0 && (
                <>
                    <Botao
                        variante="discreto"
                        aria-expanded={aberta}
                        aria-controls="rec-alvo-lista"
                        onPress={() => setAberta((a) => !a)}
                        className="w-fit !px-0 !py-0"
                    >
                        {aberta ? 'Esconder os clientes' : 'Ver os clientes'}
                    </Botao>
                    {aberta && (
                        <ul
                            id="rec-alvo-lista"
                            aria-label="Clientes no alvo"
                            className="flex flex-col divide-y divide-linha"
                        >
                            {dados.itens.map((item) => (
                                <li key={item.cliente.id} className="flex flex-wrap items-baseline gap-x-3 py-1.5">
                                    <span className="font-semibold">{item.cliente.nome}</span>
                                    <span className="text-suave">{descreverContrato(item)}</span>
                                    <span className="text-suave">{item.responsavel?.nome ?? 'Sem responsável'}</span>
                                </li>
                            ))}
                        </ul>
                    )}
                </>
            )}
        </section>
    )
}

function descreverContrato(item: ClientesNoAlvo['itens'][number]): string {
    if (item.contrato) return `${TIPO_CONTRATO[item.contrato.tipo]} desde ${dataCurta(item.contrato.inicio)}`
    return item.temContrato ? 'Tem contrato do tipo' : 'Horas avulsas'
}

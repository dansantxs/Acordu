import { expect, type APIRequestContext } from '@playwright/test'

/**
 * Dados da fumaça (F19n): um cliente com contato, um contrato de banco de horas com horas apontadas no mês, uma
 * solicitação, um projeto e uma recorrência, criados pela API como faria quem usa (pelo `/api` do `vite preview`), para
 * o passeio passar pelas listagens com linhas, pela ficha, pela conversa e pela página do contrato com o gráfico. Tudo
 * fictício e sem e-mail a ninguém (o contato não é convidado ao portal).
 */
export interface DadosDaFumaca {
    clienteId: string
    contratoId: string
    solicitacaoId: string
}

/** Hoje e o primeiro dia de três meses atrás, no fuso padrão das empresas novas (São Paulo). */
function datas() {
    const hoje = new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Sao_Paulo' }).format(new Date())
    const [ano, mes] = hoje.split('-').map(Number) as [number, number]
    const inicio = new Date(Date.UTC(ano, mes - 1 - 3, 1)).toISOString().slice(0, 10)
    return { hoje, inicio }
}

export async function criarDadosDaFumaca(
    api: APIRequestContext,
    conta: { email: string; senha: string },
): Promise<DadosDaFumaca> {
    const entrada = await api.post('/api/v1/auth/login', { data: conta })
    expect(entrada.ok(), await entrada.text()).toBe(true)
    const { accessToken } = (await entrada.json()) as { accessToken: string }
    const chamar = async (rota: string, corpo?: unknown) => {
        const resposta = corpo
            ? await api.post(`/api/v1${rota}`, { data: corpo, headers: { Authorization: `Bearer ${accessToken}` } })
            : await api.get(`/api/v1${rota}`, { headers: { Authorization: `Bearer ${accessToken}` } })
        expect(resposta.ok(), `${rota}: ${await resposta.text()}`).toBe(true)
        return (await resposta.json()) as Record<string, unknown>
    }
    const id = (r: Record<string, unknown>) => r.id as string
    const { hoje, inicio } = datas()
    const eu = (await chamar('/auth/eu')).usuarioId as string
    const { slaPadrao } = (await chamar('/configuracoes/empresa')) as { slaPadrao: unknown[] }

    const clienteId = id(
        await chamar('/clientes', {
            nome: 'Padaria Bom Grão',
            documento: null,
            observacoes: null,
            etiquetas: ['Varejo'],
            responsavelId: eu,
        }),
    )
    const contatoId = id(
        await chamar(`/clientes/${clienteId}/contatos`, {
            nome: 'Rita Fumaça',
            email: `rita.${Date.now()}@exemplo.com`,
            telefone: null,
            cargo: null,
        }),
    )
    const contratoId = id(
        await chamar('/contratos', {
            clienteId,
            tipo: 'BANCO_HORAS',
            inicio,
            fim: null,
            franquiaMinutos: 600,
            sla: slaPadrao,
        }),
    )
    const solicitacaoId = id(
        await chamar('/solicitacoes', {
            clienteId,
            contatoId,
            contratoId,
            titulo: 'Forno não liga',
            descricao: 'Desde ontem à tarde.',
            prioridade: 'ALTA',
            categoriaId: null,
            responsavelId: eu,
        }),
    )
    await chamar('/projetos', {
        clienteId,
        nome: 'Cardápio novo',
        contratoId,
        inicio: hoje,
        prazo: hoje,
        estimativaMinutos: 600,
    })
    const tarefaId = id(
        await chamar('/tarefas', {
            titulo: 'Trocar a resistência',
            descricao: null,
            solicitacaoId,
            projetoId: null,
            clienteId,
            responsavelId: eu,
            prazo: hoje,
            planejadaPara: hoje,
            estimativaMinutos: 120,
            visivelCliente: false,
        }),
    )
    // Mais que a franquia do banco de horas: o mês passa do contratado (o "passou" do gráfico do contrato e do Panorama).
    await chamar('/apontamentos', {
        tarefaId,
        data: hoje,
        duracaoMinutos: 780,
        descricao: 'Visita técnica',
        descricaoExterna: null,
        faturavel: true,
        visivelCliente: null,
    })
    await chamar('/recorrencias', {
        clienteId,
        contratoId,
        modelo: {
            titulo: 'Revisão mensal do forno',
            descricao: null,
            responsavelId: eu,
            estimativaMinutos: 60,
            visivelCliente: true,
            checklist: null,
        },
        regra: { periodicidade: 'MENSAL', diaReferencia: 1, antecedenciaDias: 3, inicio: null, fim: null },
    })
    return { clienteId, contratoId, solicitacaoId }
}

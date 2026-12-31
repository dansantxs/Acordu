import type { components } from '@/shared/api/interno'

/** Registro da trilha; a frase (`frase`) vem pronta da API (F19, design D5): o SPA não monta frase. */
export type Registro = components['schemas']['RegistroAuditoriaDto']

/** Quem, no registro sem pessoa (o mesmo texto do CSV, `tests/fixtures/rotulos-listas.json`). */
export const SISTEMA = 'Sistema'

/** Quem, no registro de uma pessoa sem nome (conta apagada). */
export const PESSOA_REMOVIDA = 'Pessoa removida'

/** Item: o tipo do alvo por extenso (os mesmos nomes do Item do CSV, `CsvAuditoria`); tipo sem nome sai como veio. */
const ROTULOS_ALVO: Record<string, string> = {
    solicitacao: 'Solicitação',
    contrato: 'Contrato',
    contato: 'Contato',
    usuario: 'Pessoa',
    convite_equipe: 'Convite da equipe',
    apontamento: 'Apontamento',
    empresa: 'Empresa',
    'triagem-email': 'Triagem de e-mail',
    convite: 'Convite',
    documento: 'Documento',
    'lista-espera': 'Lista de espera',
    sessao: 'Sessão',
    importacao: 'Importação',
}
export const rotuloAlvo = (tipo: string) => ROTULOS_ALVO[tipo] ?? tipo

/** As ações da trilha (contrato §11a) por área, com o rótulo do filtro. */
export const AREAS_ACAO: { area: string; acoes: [codigo: string, rotulo: string][] }[] = [
    {
        area: 'Sessão',
        acoes: [
            ['login.sucesso', 'Entrada no Acordu'],
            ['portal.link.troca', 'Entrada no portal por link'],
            ['conta.sessao.encerramento', 'Sessão encerrada em Minha conta'],
            ['conta.sessao.encerramento-outras', 'Outras sessões encerradas em Minha conta'],
            ['conta.senha.troca', 'Senha trocada em Minha conta'],
            ['conta.email.pedido', 'Troca de e-mail pedida em Minha conta'],
            ['conta.email.confirmacao', 'Troca de e-mail confirmada pelo link'],
            ['conta.email.cancelamento', 'Troca de e-mail cancelada'],
            ['conta.segundo-fator.ativacao', 'Segundo fator ligado em Minha conta'],
            ['conta.segundo-fator.desativacao', 'Segundo fator desligado em Minha conta'],
            ['conta.segundo-fator.codigos', 'Códigos de recuperação novos em Minha conta'],
            ['conta.segundo-fator.recuperacao', 'Código de recuperação usado'],
        ],
    },
    {
        area: 'Equipe',
        acoes: [
            ['equipe.convite', 'Convite para a equipe'],
            ['equipe.convite.revogacao', 'Convite cancelado'],
            ['equipe.papel.troca', 'Troca de papel'],
            ['equipe.capacidade', 'Capacidade alterada'],
            ['equipe.remocao', 'Remoção da equipe'],
            ['agenda.link.emissao', 'Link da agenda criado'],
            ['agenda.link.revogacao', 'Link da agenda revogado'],
        ],
    },
    {
        area: 'Portal',
        acoes: [
            ['portal.acesso.concessao', 'Convite de contato ao portal'],
            ['portal.acesso.escopo', 'Acesso do contato alterado'],
            ['portal.acesso.revogacao', 'Acesso do contato revogado'],
            ['portal.link.emissao', 'Link por solicitação enviado'],
            ['portal.link.revogacao', 'Link por solicitação revogado'],
        ],
    },
    {
        area: 'Clientes',
        acoes: [
            ['cliente.importacao', 'Clientes ou contatos importados'],
            ['contato.anonimizacao', 'Contato anonimizado'],
        ],
    },
    {
        area: 'Contratos',
        acoes: [
            ['contrato.criacao', 'Contrato criado'],
            ['contrato.edicao', 'Contrato editado'],
            ['contrato.suspensao', 'Contrato suspenso'],
            ['contrato.reativacao', 'Contrato reativado'],
            ['contrato.encerramento', 'Contrato encerrado'],
            ['contrato.ajuste_saldo', 'Ajuste de saldo'],
            ['contrato.fechamento_periodo', 'Mês fechado'],
        ],
    },
    {
        area: 'Horas',
        acoes: [
            ['apontamento.edicao', 'Apontamento editado'],
            ['apontamento.exclusao', 'Apontamento excluído'],
        ],
    },
    {
        area: 'Solicitações',
        acoes: [
            ['solicitacao.status', 'Status da solicitação'],
            ['solicitacao.responsavel', 'Responsável da solicitação'],
            ['solicitacao.contrato', 'Contrato da solicitação'],
            ['solicitacao.contato', 'Contato da solicitação'],
            ['entrega.marcacao', 'Arquivo marcado como entrega formal'],
            ['entrega.desmarcacao', 'Entrega formal desmarcada'],
            ['triagem.conversao', 'E-mail da triagem convertido em solicitação'],
            ['triagem.juncao', 'E-mail da triagem juntado a uma solicitação'],
            ['triagem.descarte', 'E-mail descartado da triagem'],
        ],
    },
    {
        area: 'Empresa',
        acoes: [
            ['exemplos.carga', 'Dados de exemplo carregados'],
            ['exemplos.remocao', 'Dados de exemplo apagados'],
            ['configuracao.recebimento-email', 'Recebimento por e-mail'],
        ],
    },
]

const ROTULOS = new Map(AREAS_ACAO.flatMap((a) => a.acoes))
export const rotuloAcao = (codigo: string) => ROTULOS.get(codigo) ?? codigo

type Dados = Record<string, unknown>

/** Campos que mudaram entre `antes` e `depois` (edição de contrato e de apontamento). */
export function diferencas(dados: unknown): { campo: string; antes: string; depois: string }[] {
    const d = (dados ?? {}) as Dados
    if (typeof d.antes !== 'object' || typeof d.depois !== 'object' || !d.antes || !d.depois) return []
    const antes = d.antes as Dados
    const depois = d.depois as Dados
    return [...new Set([...Object.keys(antes), ...Object.keys(depois)])]
        .filter((k) => JSON.stringify(antes[k]) !== JSON.stringify(depois[k]))
        .map((campo) => ({ campo, antes: valor(antes[campo]), depois: valor(depois[campo]) }))
}

export function valor(v: unknown): string {
    if (v === null || v === undefined || v === '') return '—'
    if (typeof v === 'boolean') return v ? 'sim' : 'não'
    if (typeof v === 'object') return JSON.stringify(v)
    return String(v)
}

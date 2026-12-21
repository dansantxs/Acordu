import { describe, expect, it } from 'vitest'
import { SISTEMA } from '@/features/auditoria/acoes'
import { STATUS_CONTRATO } from '@/features/contratos/consultas'
import { STATUS_PROJETO } from '@/features/projetos/consultas'
import {
    PERIODICIDADE,
    PESSOA_QUE_SAIU,
    RESPONSAVEL_DE_CADA_CLIENTE,
    SEM_RESPONSAVEL,
    STATUS_RECORRENCIA,
} from '@/features/recorrencias/consultas'
import {
    ORIGEM_NA_LISTA,
    PAUSADO,
    PRIORIDADE,
    SEM_RESPONSAVEL as SEM_RESPONSAVEL_NA_FILA,
    SITUACAO_SLA,
    STATUS,
    TIPO_CONTRATO,
} from '@/features/solicitacoes/rotulos'

/**
 * Os rótulos que o CSV das listagens escreve (`Application/Common/Csv/Rotulos`, conferida pelo xUnit contra a mesma
 * fixture) são os da tela (design do F19, §1.2; convenções §3, "Exportação CSV"). A fixture fica na raiz do repositório,
 * em `tests/fixtures/rotulos-listas.json`: mudar um rótulo de um lado só quebra um dos dois testes.
 */
type Rotulos = Record<string, Record<string, string | null> | string>

const [fixture] = Object.values(
    import.meta.glob<Rotulos>('../../../../tests/fixtures/rotulos-listas.json', { eager: true, import: 'default' }),
)

describe('rótulos das listagens (fixture comum com a API)', () => {
    it('RotulosDaTela_FixtureDaApi_MesmosTextosEmCadaEnum', () => {
        expect(fixture).toBeDefined()
        const situacaoSla = Object.fromEntries(Object.entries(SITUACAO_SLA).map(([k, v]) => [k, v?.rotulo ?? null]))
        expect({
            status: STATUS,
            prioridade: PRIORIDADE,
            situacaoSla,
            tipoContrato: TIPO_CONTRATO,
            statusContrato: STATUS_CONTRATO,
            statusProjeto: STATUS_PROJETO,
            periodicidade: PERIODICIDADE,
            statusRecorrencia: STATUS_RECORRENCIA,
        }).toEqual({
            status: fixture!.status,
            prioridade: fixture!.prioridade,
            situacaoSla: fixture!.situacaoSla,
            tipoContrato: fixture!.tipoContrato,
            statusContrato: fixture!.statusContrato,
            statusProjeto: fixture!.statusProjeto,
            periodicidade: fixture!.periodicidade,
            statusRecorrencia: fixture!.statusRecorrencia,
        })
    })

    it('OrigemNaLista_FixtureDaApi_OQueATelaMostraEOMesmoTextoDoArquivo', () => {
        // A tela só marca a origem por e-mail (F15-29); o arquivo diz a origem de toda linha, com o mesmo texto.
        expect(fixture!.origem).toMatchObject(ORIGEM_NA_LISTA)
    })

    it('RotulosSoltosDasRecorrencias_FixtureDaApi_MesmosTextos', () => {
        expect(SEM_RESPONSAVEL).toBe(fixture!.semResponsavel)
        expect(RESPONSAVEL_DE_CADA_CLIENTE).toBe(fixture!.responsavelDeCadaCliente)
        expect(PESSOA_QUE_SAIU).toBe(fixture!.pessoaQueSaiu)
    })

    it('RotulosSoltosDaFila_FixtureDaApi_MesmosTextos', () => {
        // "Pausado" é a situação do prazo de quem espera o cliente (coluna Prazo e "Situação do prazo" no CSV).
        expect(PAUSADO).toBe(fixture!.pausado)
        expect(SEM_RESPONSAVEL_NA_FILA).toBe(fixture!.semResponsavel)
    })

    it('RotulosSoltosDaAuditoria_FixtureDaApi_MesmosTextos', () => {
        // Quem, no registro sem pessoa: "Sistema" na coluna Quem da tela e no CSV.
        expect(SISTEMA).toBe(fixture!.sistema)
    })
})

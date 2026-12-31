import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { FORNECEDOR, textoDoFornecedor } from '@/shared/config/fornecedor'
import { reiniciarParaTestes } from '@/shared/sessao/sessao'
import { abrir, comPerfil, json } from '@/testes/app'
import { SECOES_AJUDA } from './conteudo'

describe('ajuda', () => {
    beforeEach(() => reiniciarParaTestes())
    afterEach(() => vi.unstubAllGlobals())

    it('mostra só as seções e os primeiros passos que o papel alcança', async () => {
        comPerfil(['solicitacao.ver', 'tarefa.ver'])
        await abrir('/ajuda')
        expect(await screen.findByRole('region', { name: 'Solicitações' })).toBeInTheDocument()
        expect(screen.getByRole('region', { name: 'Tarefas' })).toBeInTheDocument()
        expect(screen.queryByRole('region', { name: 'Configurações' })).not.toBeInTheDocument()
        expect(screen.queryByRole('region', { name: 'Contratos' })).not.toBeInTheDocument()
        const passos = screen.getByRole('region', { name: 'Primeiros passos' })
        expect(within(passos).getByText('Atenda as solicitações')).toBeInTheDocument()
        expect(within(passos).queryByText('Configure a empresa')).not.toBeInTheDocument()
        expect(screen.getByText(/dependem de permissões que o seu papel não tem/)).toBeInTheDocument()
    })

    it('mostra a captura da tela na seção, com legenda e link para a imagem inteira', async () => {
        comPerfil(['solicitacao.ver'])
        await abrir('/ajuda')
        const secao = await screen.findByRole('region', { name: 'Solicitações' })
        const imagem = within(secao).getByRole('img', { name: 'A fila com o prazo de SLA de cada solicitação.' })
        expect(imagem).toHaveAttribute('src', '/ajuda/solicitacoes.webp')
        expect(imagem.closest('a')).toHaveAttribute('href', '/ajuda/solicitacoes.webp')
    })

    it('"Instalar o Acordu" aparece para qualquer papel, com o caminho do iPhone (F12-30)', async () => {
        comPerfil([])
        await abrir('/ajuda')
        const secao = await screen.findByRole('region', { name: 'Instalar o Acordu' })
        expect(within(secao).getByText(/Adicionar à Tela de Início/)).toBeInTheDocument()
        expect(within(secao).getByText(/Instalar o Acordu/, { selector: 'li' })).toBeInTheDocument()
    })

    it('"Sugerir melhoria" aparece para qualquer papel, com o aviso dos dados de clientes (F13f)', async () => {
        comPerfil([])
        await abrir('/ajuda')
        const secao = await screen.findByRole('region', { name: 'Sugerir melhoria' })
        expect(within(secao).getByText(/Não escreva dados dos seus clientes/)).toBeInTheDocument()
    })

    it('busca no texto das seções, sem diferenciar acentos', async () => {
        comPerfil(['contrato.ver'])
        await abrir('/ajuda')
        await userEvent.setup().type(await screen.findByRole('searchbox', { name: 'Buscar no manual' }), 'fechar o mes')
        expect(await screen.findByRole('region', { name: 'Contratos' })).toBeInTheDocument()
        expect(screen.queryByRole('region', { name: 'Hoje' })).not.toBeInTheDocument()
        expect(screen.queryByRole('region', { name: 'Primeiros passos' })).not.toBeInTheDocument()
    })

    it('o "?" de uma tela abre a ajuda na seção dela', async () => {
        comPerfil(['recorrencia.ver'], {
            'GET /api/v1/equipe': () => json([]),
            'GET /api/v1/recorrencias': () => json({ itens: [], pagina: 1, tamanhoPagina: 50, total: 0 }),
        })
        const roteador = await abrir('/recorrencias')
        await userEvent.setup().click(await screen.findByRole('link', { name: 'Ajuda: Recorrências' }))
        await vi.waitFor(() => expect(roteador.state.location.search).toEqual({ topico: 'recorrencias' }))
        const secao = await screen.findByRole('region', { name: 'Recorrências' })
        expect(secao).toHaveFocus()
        expect(within(secao).getByRole('link', { name: 'Abrir a tela' })).toHaveAttribute('href', '/recorrencias')
    })

    // F19-100: a ajuda das seis listagens trocadas, do Panorama e do contrato explica ordenar pelo cabeçalho, filtrar
    // pela coluna, escolher as colunas (e que a escolha fica neste navegador), exportar com o limite, usar a tabela pelo
    // teclado e ler os gráficos; as capturas dessas telas são as do visual novo (o bot as refez no F19m e no F19n).
    it.each([
        ['solicitacoes', true, false],
        ['clientes', true, false],
        ['contratos', true, true],
        ['projetos', true, false],
        ['recorrencias', true, false],
        ['configuracoes', true, false],
        ['panorama', false, true],
    ])('Ajuda_Secao_%s_ExplicaATabelaEOsGraficosDaTela', (id, tabela, graficos) => {
        const secao = SECOES_AJUDA.find((s) => s.id === id)!
        const texto = [secao.resumo, ...(secao.passos ?? []), ...(secao.dicas ?? [])].join(' ')
        if (tabela) {
            expect(texto).toMatch(/cabeçalhos? [^.]*ordenar|[Cc]lique em Quando para ver/)
            expect(texto).toMatch(/funil/)
            expect(texto).toContain('"Colunas"')
            expect(texto).toContain('só neste navegador')
            expect(texto).toContain('"Restaurar colunas"')
            expect(texto).toContain('"Exportar CSV"')
            expect(texto).toContain('10.000 linhas')
            expect(texto).toMatch(/as setas andam pelos cabeçalhos, pelos filtros e pelas linhas/)
        }
        if (graficos) {
            expect(texto).toMatch(/gráfico/)
            expect(texto).toContain('"Ver os números"')
            expect(texto).toMatch(/[Cc]lique (ou toque )?n(a barra|um mês)/)
        }
        expect(secao.imagens?.length).toBeGreaterThan(0)
    })

    it('Ajuda_Clientes_ExplicaAImportacaoEAsLinhasComErro', () => {
        const secao = SECOES_AJUDA.find((x) => x.id === 'clientes')!
        const texto = [...(secao.passos ?? []), ...(secao.dicas ?? [])].join(' ')
        expect(texto).toContain('Nada é gravado antes de você confirmar')
        expect(texto).toContain('Importe os clientes antes dos contatos')
        expect(texto).toContain('"Baixar as linhas com erro"')
        expect(texto).toContain('1.000 linhas e 2 MB')
        expect(texto).toContain('formate a coluna Documento como texto')
        expect(secao.imagens?.map((i) => i.captura)).toContain('importar-clientes')
    })

    // F22-65
    it('Ajuda_Clientes_ExplicaInativarEAnonimizarOQuePermaneceEQueNaoTemVolta', async () => {
        comPerfil(['cliente.ver'])
        await abrir('/ajuda')
        const secao = await screen.findByRole('region', { name: 'Clientes' })
        for (const trecho of [
            /Inativar tira o acesso ao portal e os avisos, mas guarda os dados dele, e dá para reativar/,
            /Anonimizar .* apaga o nome, o e-mail, o telefone e o cargo, e não tem volta/,
            /o histórico continua, com "Contato removido" e um número no lugar do nome/,
            /O que está escrito nas solicitações e nas mensagens, os anexos e os dados do cliente ficam como estão/,
        ])
            expect(secao).toHaveTextContent(trecho)
        // Só as dicas deste assunto: as outras da seção já citam o produto.
        const novas = SECOES_AJUDA.find((x) => x.id === 'clientes')!.dicas!.filter((d) => /anonimiz/i.test(d))
        expect(novas).toHaveLength(3)
        expect(novas.join(' ')).not.toContain(FORNECEDOR.nome)
        expect(novas.join(' ')).not.toMatch(/\{\{/)
    })

    // F20-73
    it('Ajuda_MinhaConta_ExplicaSenhaEmailSessoesESegundoFatorComMarcadorDoFornecedor', async () => {
        comPerfil([])
        await abrir('/ajuda')
        const secao = await screen.findByRole('region', { name: 'Minha conta' })
        for (const trecho of [
            /"Trocar senha"/,
            /"Trocar e-mail"/,
            /"Sessões abertas"/,
            /Serve qualquer aplicativo autenticador/,
            /Guarde os códigos de recuperação/,
            /Perdeu ou trocou o celular\?/,
        ])
            expect(secao).toHaveTextContent(trecho)
        // O único lugar com o nome do fornecedor é o do marcador (ADR 0017).
        const semSaida = within(secao).getByText(/^Sem o aplicativo e sem os códigos/)
        expect(semSaida).toHaveTextContent(textoDoFornecedor('só {{a fornecedor}} pode desligar o segundo fator'))
        // Marcador cru na tela é texto que esqueceu o `textoDoFornecedor`.
        expect(JSON.stringify(SECOES_AJUDA)).not.toContain('{{')
    })
})

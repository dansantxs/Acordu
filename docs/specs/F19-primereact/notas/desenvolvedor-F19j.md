# Notas do desenvolvedor — F19j (auditoria na Tabela)

Cenários: F19-40, F19-46, F19-59, F19-60, F19-61, F19-62; e a parte da tela do F19-64 (decisão do Daniel em 21/12: `de` depois de `até` → `400` em `errors.ate`). Só web, ajuda e documentos; nada de API (a `ordem`, a `frase` e o `/auditoria.csv` vieram no F19c, F19d e F19f).

## O que entrou

- `SecaoAuditoria` na `Tabela` ("Registros da auditoria"): **Quando** (ordena; filtro "Período" com De e Até), **Quem** (filtro pela pessoa da equipe), **O que** (fixa; a `frase` da API, o botão "Detalhes" e o filtro "Ação" com as áreas de antes) e **Item** (`md`; o link "Solicitação", "Contrato" ou "Contato", o tipo por extenso nos outros alvos e "Histórico deste item"). "Colunas", "Restaurar colunas" e "Exportar CSV" (`exportarAuditoria`, com `filtrosNaApi` comum à lista e ao `.csv`). Os campos de período, ação e pessoa de cima saíram; o aviso "Só o histórico de um item. Ver tudo" continua acima da tabela.
- Detalhes: a linha que se expande do invólucro (F19a), com o conteúdo de antes (campos alterados, outros dados, IP), começando por "Detalhes: <frase>" para o leitor de tela (`sr-only`).
- `?ordem=` no endereço da auditoria (`ORDENS_AUDITORIA` em `features/auditoria/ordens.ts`, lido por `lerOrdem`); a padrão (o mais recente primeiro) fica fora.
- Período recusado (F19-64): `consultaAuditoria` devolve a página vazia com `erroDoPeriodo` quando a API responde `400` em `errors.de` ou `errors.ate`; a tabela continua, o erro aparece no lugar das linhas e no campo do filtro de Quando (`aria-invalid`, `aria-describedby`). `useExportacao` ganhou `camposDoFiltro` (padrão, nenhum): o `400` num desses campos avisa a mensagem do campo; o de outro campo (`coluna`, `ordem`, que a pessoa não escolheu) continua no aviso genérico ("Não deu para concluir."). A auditoria passa `de` e `ate` (devolução do revisor, rodada 1: antes, qualquer campo de qualquer `400` virava aviso).
- `SISTEMA`, `PESSOA_REMOVIDA` e `rotuloAlvo` em `features/auditoria/acoes.ts`; "Sistema" conferido contra a fixture (`rotulosListas.test.ts`, prometido no F19h).
- `LISTAGENS_TROCADAS` com a auditoria: todos os testes parametrizados valem nela, menos o F19-16 (`it.runIf(clienteNoCabecalho)`: a auditoria não tem filtro de cliente). Testes novos no mesmo `describe.each`: F19-40 (o item do menu some sem a permissão, nas seis) e o `400` no campo do filtro (`it.runIf(campoDoFiltro)`, só a auditoria); no F19-37, o caso "400 com errors" passou a ser o de um campo que não é filtro (`coluna`), que cai no aviso genérico.
- F19-46: no `portal.test.tsx`, a lista e o extrato sem grade, ordem, "Colunas", "Exportar CSV" nem filtro de cabeçalho, e só rotas do portal; e as telas do portal não importam `shared/tabela`, `shared/listagens` nem a exportação.
- Fumaça: a auditoria no passeio da tabela (ordena por Quando, abre "Filtrar Período" e "Colunas", com a CSP e o axe) e a 375 px; "Detalhes" aberto com o axe depois da entrada com a senha certa (o segundo teste: a conta nova ainda não tem registro na trilha no primeiro).
- Ajuda: o passo "Auditoria" das Configurações descreve a tabela, a ordem, os filtros do cabeçalho, "Detalhes" e "Histórico deste item"; dica nova de "Colunas" e "Exportar CSV" da auditoria (sem IP nem Detalhes; o erro do período). A captura `configuracoes` é a seção Empresa: não muda, e não há `.github/ajuda-request`.
- Convenções §4 ("tabela de listagem", parte do F19j).

## Premissas

1. **Generalização do teste parametrizado.** A auditoria não tem link na coluna fixa (a frase) nem visão de cima. `ListagemTrocada` ganhou `identificaPor: 'rowheader'` (a linha se acha pela célula de cabeçalho da linha, com a frase), `linkDaLinha` (o link que as setas alcançam no F19-87: o do Item, à direita do filtro; o teste tenta as setas para a esquerda e, sem achar, para a direita), `aba` opcional (sem ela, o endereço e as conferências do F19-12, F19-14 e F19-33 ficam sem a aba), `ultimoDeCima` com papel `link` (na auditoria, o último controle antes de "Colunas" é o link "Auditoria" do menu das seções) e `menu` (F19-40). Os nomes e o que os testes das outras cinco conferem não mudaram.
2. **Filtro de teste da auditoria: Quem.** É o que tem campo de escolha como os das outras listas (o período é por datas, testado à parte, F19-60). Coluna escondível nos testes: Quem; secundária: Item (`md`).
3. **Rótulos dos filtros.** "Filtrar Período" (Quando) e "Filtrar Ação" (O que) em vez de "Filtrar Quando" e "Filtrar O que", que soam mal; "Filtrar Quem" é o da coluna. O aviso de filtro em coluna escondida usa o rótulo da coluna (F19-13).
4. **Quando com o ano.** `dataHoraComAno` (dd/mm/aaaa hh:mm), como o CSV e como a convenção para registro consultado meses depois; antes era `dd/mm hh:mm`.
5. **Item na tela.** O DTO da lista não traz o número da solicitação (notas do F19f, premissa 2), então o link diz o tipo ("Solicitação", "Contrato"); o do contato leva ao cliente, na seção de contatos, como antes ("Abrir o cliente"), com o texto "Contato" (o mesmo nome do Item do CSV). Os outros tipos aparecem por extenso, sem link; sem alvo, "—". Os nomes vêm da mesma lista do `CsvAuditoria`.
6. **"Detalhes" com o rótulo fixo.** O botão diz sempre "Detalhes" e o estado vai no `aria-expanded` (antes trocava para "Esconder detalhes"); fechar pelo próprio botão deixa o foco nele (F19-61).
7. **Período recusado como página vazia.** Se a consulta falhasse, a tela trocaria a tabela pelo alerta e o *popover* do filtro aberto sumiria junto, com o foco. Com a página vazia e os erros, a tabela fica, e a pessoa corrige no mesmo lugar. Outros erros da lista continuam como antes (alerta).
8. **`ORDENS_AUDITORIA` fora do `consultas.ts`.** O `validateSearch` roda na entrada; com o mapa no `consultas.ts`, a entrada subia 0,29 kB gzip. Num arquivo só dele, sobe 0,03 kB (92,34 kB; teto 97,13).
9. **Sem abas na auditoria.** Nada a corrigir para o axe além do que a tabela já faz; a fumaça passou com o axe no passeio, no filtro de período aberto, em "Colunas", nos Detalhes e a 375 px.
10. **F19-40 numa tela só.** O teste abre a auditoria (com ou sem a permissão dela), que mostra a barra lateral e o menu das seções, com as permissões de todas as listagens menos a da listagem testada.

## Fica para depois

- A conferência com NVDA e VoiceOver da linha de Detalhes (design R1b) é do F19n.
- Novidades: nenhum item (o design deixa a nota da equipe para o F19n).

## Tamanho

Entrada 92,34 kB gzip (92,31 no F19i; teto 97,13). `tabela` 23,70 kB gzip.

## Verificado localmente

- `pnpm test` (1185 passaram, 3 pulados: o F19-16 parametrizado não vale em clientes, na fila e na auditoria), `pnpm lint`, `pnpm format:check`, `pnpm build`, `pnpm csp:conferir`, `pnpm tamanho:conferir` e `node scripts/conferir-specs.mjs`.
- Bancada (10 passaram) e fumaça (`chromium`, 3 passaram) com o Chromium de `/opt/pw-browsers` (config temporária, apagada), API em Release na 5080 e o `docker-compose.dev.yml`, tudo parado no fim.

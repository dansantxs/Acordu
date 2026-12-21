# Notas do desenvolvedor — F19h (colunas, exportação, clientes e recorrências na Tabela)

Cenários: F19-18, F19-19, F19-20, F19-21, F19-22, F19-23, F19-24, F19-25, F19-26, F19-33, F19-35, F19-37, F19-48, F19-54, F19-55, F19-58; e o F19-87 completo (com "Colunas" e "Exportar CSV" nas telas). Só web, ajuda e documentos; nada de API (as rotas `.csv` vieram no F19e e no F19f).

## O que entrou

- `shared/tabela/colunasEscolhidas.ts`: `useColunasEscolhidas(listagem, usuarioId, colunas)` e `lerEscolha`. Chave `acordu.colunas.<listagem>.<usuarioId>`, valor `{ versao: 1, ocultas, mostradas }` (premissa 6 do arquiteto). Id desconhecido, id da coluna fixa, outra versão ou JSON quebrado viram o padrão; a escolha sem nada escondido nem mostrado apaga a chave.
- `shared/tabela/exportacao.ts`: `nomeDoCsv`, `baixarArquivo` e `useExportacao(listagem, fuso, buscar)`.
- `Tabela`: `mostradas` (a secundária que a pessoa mostrou aparece em qualquer largura), `restaurarColunas` ("Restaurar colunas" dentro de "Colunas"), `exportar` ("Exportar CSV" depois de "Colunas") e a largura `sm` (40rem, a do Documento dos clientes de antes). O marcador de cada coluna em "Colunas" mostra se ela está à vista agora (escolha e largura).
- `exportar<Listagem>` no `consultas.ts` de projetos, contratos, clientes e recorrências, com os parâmetros da lista numa função só (`filtrosNaApi`), sem `pagina`, mais `coluna`.
- Clientes e recorrências na `Tabela`: ordem no endereço (`ORDENS_CLIENTES`, `ORDENS_RECORRENCIAS`, lidos por `lerOrdem` no `validateSearch`); Responsável e Etiquetas dos clientes no cabeçalho (o `CampoSelecao` de hoje num *popover*; ganhou `autoFocus`); o cliente das recorrências no cabeçalho de Tarefa (`useFiltroClienteNaColuna`, "Tarefa por cliente").
- Abas das recorrências corrigidas para o axe como no F19g: tabela e paginação dentro do `TabPanel`; texto das abas não escolhidas `text-tinta/80`.
- `LISTAGENS_TROCADAS` com as quatro listagens; testes novos de colunas e exportação no mesmo `describe.each`; F19-87 com "Colunas" e "Exportar CSV" entre os filtros de cima e a tabela.
- `src/testes/rotulosListas.test.ts`: o Vitest da fixture `tests/fixtures/rotulos-listas.json` prometido no F19e.
- Fumaça: clientes e recorrências no passeio da tabela; "Colunas" aberto com o axe e Esc devolvendo o foco ao botão, nas quatro; clientes e recorrências a 375 px sem a página rolar de lado.
- Ajuda: dicas comuns das quatro listas (`DICAS_DA_TABELA`: colunas, exportar, teclado); ordem e filtro de clientes e recorrências; a dica do funil de projetos e contratos agora diz que ele aparece para quem pode ver os clientes. Pedido de capturas em `.github/ajuda-request`.
- Convenções §4 ("tabela de listagem", parte do F19h) e estrutura do repositório.

## Premissas

1. **Coluna que só some por largura vai no arquivo.** O CSV leva as colunas que a pessoa não escondeu em "Colunas" (`noArquivo`), na ordem do catálogo. A secundária que some no celular por falta de espaço não foi escolha da pessoa; exportar no celular dá o mesmo arquivo que no computador. Confirmada pelo Daniel em 21/12/2026 (devolução do revisor, rodada 1): spec e design passaram a dizer "colunas não escondidas em Colunas", e a dica "Exportar CSV" da ajuda (`DICAS_DA_TABELA`) foi corrigida para "as colunas que você não escondeu em "Colunas"".
2. **Marcador de "Colunas" pela visibilidade de agora.** No celular, uma secundária que não cabe aparece desmarcada; marcá-la a põe em `mostradas` (aparece em qualquer largura, F19-26). Desmarcar põe em `ocultas` e tira de `mostradas`. "Restaurar colunas" apaga a chave.
3. **"Mostrar inativos" é a visão dos clientes.** "Limpar filtros" tira a busca, o Responsável e a Etiqueta e mantém "Mostrar inativos" e a ordem (F19-14 diz "a visão ou aba e a ordem ficam"; o estado vazio de hoje já não contava "inativos" como filtro). O efeito que leva a busca ao endereço só dispara quando o texto atrasado muda, senão ele devolvia a busca apagada.
4. **Filtro de Etiquetas sempre no cabeçalho.** Antes o campo só aparecia com etiquetas em uso; no cabeçalho o botão fica sempre, e sem etiquetas a lista do *popover* diz "Nada encontrado". O resumo do Responsável é o nome da pessoa na equipe (ou "pessoa escolhida" enquanto a equipe carrega).
5. **Clientes vazios dentro da tabela.** Como no F19g (premissa 8), o `EstadoVazio` vai no `renderEmptyState`, inclusive o "Nenhum cliente ainda" com "Cadastrar o primeiro cliente"; "Colunas" e "Exportar CSV" ficam à vista (F19-34).
6. **Ordem dos clientes.** A única ordenável é Nome, que é também a ordem padrão: o primeiro clique põe `ordem=nome` no endereço (mesmo resultado, coluna marcada), o segundo `-nome`, o terceiro volta ao padrão. Nas recorrências, a padrão é situação e próxima data; Próxima ordena só pela data (o desempate da API segue a ordem padrão).
7. **Sessão encerrada na exportação.** O `401` que sobra depois do refresh recusado não vira aviso: o cliente HTTP encerra a sessão e o app vai ao login (`abrirComoNaProducao` no teste). Os outros erros, inclusive o `422` do limite, pelo `avisarErro` com o `detail` da API.
8. **Arquivo parcial.** O `blob` é lido inteiro antes do `<a download>`; conexão que cai no meio rejeita o `blob()` e nada é baixado (testado com um corpo que falha depois do primeiro pedaço).
9. **Fixture dos rótulos.** O handoff fala em "rótulos das colunas", mas a fixture guarda os rótulos dos enums (status, prioridade, tipo, situação, periodicidade…) e os textos soltos; os cabeçalhos das colunas da tela e os do CSV não são iguais por desenho (Vigência → "Início da vigência", "Fim da vigência"), e o F19-28 já os confere na API. O teste compara os mapas do SPA com a fixture; a origem só no que a fila mostra (`ORIGEM_NA_LISTA`, "E-mail"; a tela não tem rótulo das outras); "Sem responsável", "O de cada cliente" e "Pessoa que saiu" viraram constantes em `recorrencias/consultas.ts`. "Pausado" e "Sistema" são textos soltos da fila e da auditoria: entram no teste no F19i e no F19j.
10. **Teste parametrizado generalizado.** Para clientes e recorrências, `LISTAGENS_TROCADAS` ganhou `filtro` (coluna, campo, valor, parâmetro no endereço e na API, no lugar do `filtroCliente`), `aba.papel` (`tab` ou `switch`: "Mostrar inativos" faz o papel da aba nos clientes), `ordenavel.inverte` (nos clientes e nas recorrências a crescente começa pela mesma linha da padrão) e o catálogo das colunas. O F19-03 passou a procurar a marca de ordem fora do botão de filtro (o funil também é `svg` e está em colunas não ordenáveis: Tarefa, Responsável, Etiquetas). O F19-87 e o F19-88 andam pelas setas até o filtro, onde quer que ele esteja. Os nomes dos testes do F19g não mudaram.
11. **Testes antigos ajustados.** `clientes.test.tsx` ("filtrar por etiqueta…": o filtro agora abre pelo cabeçalho) e `recorrencias.test.tsx` (`cell` → `gridcell`, `table` → a grade "Recorrências").
12. **F19-13 numa tela.** Nos clientes, Responsável (`md`) e Etiquetas (`lg`) são secundárias com filtro: no celular, o aviso "Filtros em colunas escondidas" aparece de verdade. O cenário continua testado no invólucro (F19g); a fila (F19i) também o terá.
13. **F19-16 nas recorrências.** O filtro do cabeçalho de Tarefa só existe com `cliente.ver`, como o de cima de antes; o cenário é do F19i pela divisão.

## Tamanho

Entrada 92,34 kB gzip (92,28 no F19g; teto 97,13): `ORDENS_CLIENTES` faz a rota dos clientes importar o `consultas.ts` deles, como projetos e contratos. `tabela` 23,65 kB gzip (22,82).

## Capturas

`.github/ajuda-request` pede `recorrencias` (a lista virou tabela) e `projetos` (ganhou "Colunas" e "Exportar CSV"). O bot refaz todas; só essas duas importam. A de clientes é a ficha, e a do contrato, a página do contrato.

## Verificado localmente

- `pnpm test`, `pnpm lint`, `pnpm format:check`, `pnpm build`, `pnpm csp:conferir`, `pnpm tamanho:conferir` e `node scripts/conferir-specs.mjs`.
- Fumaça (`chromium`) e bancada (`bancada`) com o Chromium de `/opt/pw-browsers` (config temporária, apagada), API em Release na 5080 e o `docker-compose.dev.yml`.

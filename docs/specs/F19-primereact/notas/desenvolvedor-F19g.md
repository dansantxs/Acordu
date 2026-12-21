# Notas do desenvolvedor — F19g (Tabela em projetos e contratos)

Cenários: F19-01, F19-02, F19-03, F19-04, F19-07, F19-10, F19-11, F19-13, F19-14, F19-15, F19-56, F19-57, F19-87, F19-88, F19-90, F19-91. Só web, ajuda e documentos; nada de API (a `ordem` veio no F19c).

## O que entrou

- `shared/tabela/Tabela`: coluna secundária por `largura` (`md`, `lg`; a classe `hidden md:table-cell` sai do invólucro), `limparFiltros` ("Limpar filtros" na barra de cima, só com filtro ativo; depois o foco vai para a grade), `linhaAtual` (`data-atual`, o destaque da linha aberta no painel dos projetos), `pagina` (a página entra no texto da região viva só para o leitor de tela) e `filtro.rotulo` (o que o botão diz depois de "Filtrar" quando o filtro não é a própria coluna).
- `shared/listagens/ordem.ts`: `lerOrdem` (do `validateSearch`), `ordemDaTabela` e `ordemDoEndereco`, com o mapa coluna → campo da API de cada listagem (`ORDENS_PROJETOS`, `ORDENS_CONTRATOS`).
- `features/clientes/filtroClienteNaColuna.tsx`: o filtro de cliente do cabeçalho (o `CampoCliente` de hoje num *popover*, com foco ao abrir e o nome do cliente como resumo). O `CampoCliente` ganhou `autoFocus`.
- `TelaProjetos` e `TelaContratos` na `Tabela`; o filtro de cliente saiu de cima e foi para o cabeçalho (Projeto, Cliente).
- Testes de "todas as listagens trocadas" em `src/testes/listagensTrocadas.test.tsx`, parametrizados por `LISTAGENS_TROCADAS` (`src/testes/listagensTrocadas.ts`), com uma API simulada que filtra, ordena e pagina 120 linhas.
- Fumaça: projetos e contratos no passeio (ordenar, abrir o filtro, Esc), com a CSP de produção e o axe.
- Ajuda: dicas de ordem, filtro, "Limpar filtros" e teclado em projetos e contratos; pedido da captura `projetos` em `.github/ajuda-request` (a receita não muda).

## Premissas

1. **Ordem fora de `shared/tabela`.** O `validateSearch` fica no arquivo da rota que a entrada importa (o `autoCodeSplitting` só separa o componente). Se a rota importasse `shared/tabela`, a tabela iria para a entrada. Por isso o leitor da ordem está em `shared/listagens/ordem.ts` (entrada +0,15 kB gzip, 92,28 de 97,13 kB). A `Tabela` reexporta os tipos `Ordem` e `Direcao` de lá.
2. **`ordem` como texto em todas as rotas.** Com `ordem` em projetos e contratos, o roteador juntou os tipos, e a fila (`ordem` como união de valores) deixou de compilar (`to: '.'`). O `FiltrosFila.ordem` passou a `string`, como a convenção §4 manda; o `validateSearch` da fila continua conferindo os valores. Nenhum comportamento da fila muda (ela entra na tabela no F19i).
3. **Ordem padrão.** Contratos: a coluna Vigência ordena pelo `inicio` (crescente no primeiro clique); a ordem padrão da API (cliente, início desc) fica sem coluna marcada (premissa 3 do arquiteto). Mapa: `cliente` → `clienteNome`, `vigencia` → `inicio`; projetos: `nome` → `nome`, `prazo` → `prazo`.
4. **F19-13 testado no invólucro.** Em projetos e contratos, o único filtro de coluna é o de cliente, e ele fica na coluna fixa (Projeto, Cliente), que não se esconde nem some por largura. O cenário é testado na `Tabela` (escondida pela pessoa e por largura, e "Limpar filtros" tirando), e a primeira listagem em que ele acontece na tela é a fila (F19i: Responsável, Prioridade e Prazo). "Por largura" usa `matchMedia` com os limites do Tailwind (48rem e 64rem). Sem `matchMedia` (jsdom), tudo cabe.
5. **F19-87 sem "Colunas" e "Exportar CSV" nas telas.** Os dois botões são do F19h. Neste PR a ordem é: as abas de cima, a tabela (Tab entra na primeira linha; setas para o cabeçalho, o filtro e o link) e a paginação. A posição de "Colunas" antes da tabela está no teste do invólucro. O F19h acrescenta os dois botões ao teste parametrizado. Se o revisor entender que o cenário só fecha com os botões na tela, o F19-87 passa para o F19h.
6. **F19-90 e a página.** Trocar de página não muda o total, e a região viva não repetiria nada. Por isso a região diz também a página (", página 2 de 3"), só para o leitor de tela (`sr-only`). Na tela, a `Paginacao` já mostra.
7. **"Limpar filtros" na tabela.** Fica na barra da tabela, antes de "Colunas", só com filtro ativo. Nas duas listas, o único filtro é o cliente; a aba (`situacao`, `estado`) e a ordem ficam (F19-14). Quando o botão some, o foco vai para a grade, para não se perder no fim da página.
8. **Estado vazio dentro da tabela (F19-15).** O `EstadoVazio` de hoje vai no `renderEmptyState`, com os mesmos textos. A tabela aparece também na lista vazia sem filtro (empresa nova), com o cabeçalho e o texto de sempre dentro dela.
9. **Violações antigas que o passeio revelou** (design R4), nas abas de situação de projetos e contratos:
   - `aria-valid-attr-value`: o `aria-controls` da aba apontava para um painel que não existia. A tabela e a paginação passaram para o `TabPanel` da aba.
   - `color-contrast`: o texto das abas não escolhidas (`text-suave` sobre `bg-trilho`) tem 4,41:1 no tema claro. Passou a `text-tinta/80`.

   As outras telas com abas iguais (fila, recorrências, tarefas, agenda, panorama, relatório, ficha do cliente, conversa, janela da recorrência, área de operação) têm o mesmo par de cores e não estão no passeio. Não mexi nelas, porque são fora do escopo. Cada PR que puser uma delas no passeio (F19h recorrências, F19i fila, F19n o conjunto) vai encontrar o mesmo achado; a correção é a mesma classe e, onde as abas filtram uma lista, o `TabPanel`. Até lá, as abas de projetos e contratos ficam um pouco mais escuras que as das outras telas.
10. **`aria-current` da linha aberta.** O `Row` do React Aria não repassa `aria-current`. O destaque vem do `data-atual`, e o `aria-current="page"` já sai no link da linha pelo próprio `Link` do roteador. O F19i (painel da fila) trata o foco de volta à linha.
11. **Novidades.** Nenhum item neste PR: o design (§1.2, "Ajuda, capturas e Novidades") deixa a nota da equipe para o F19n.

## Verificado localmente

- Vitest inteiro, lint, `format:check`, build, `csp:conferir`, `tamanho:conferir` (entrada 92,28 kB gzip; `tabela` 22,82 kB gzip, agora no build), `conferir-specs`.
- Bancada (`--project bancada`) e fumaça (`--project chromium`) com o Chromium de `/opt/pw-browsers` (config temporária, apagada depois), API em Release na 5080 e o `docker-compose.dev.yml`.
- A captura `projetos` não foi gerada aqui: o bot gera o arquivo.

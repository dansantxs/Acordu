# ADR 0019 — PrimeReact sem estilo nas tabelas de listagem e nos gráficos, ao lado do React Aria

- **Status:** Proposto (design do F19, 17/12/2026, issue #185). Passa a Aceito no F19a, se a prova do D1 do design passar; se não passar, volta ao Daniel antes de qualquer listagem ser trocada.
- **Data:** 17/12/2026
- **Contexto do projeto:** Acordu (app da equipe, `apps/web`)
- **Emenda:** convenções §4, "Stack do front" (F1: React Aria Components como única biblioteca de componentes), e a decisão 6 do F6 (Panorama com barras desenhadas à mão, "sem biblioteca de gráficos"). O resto da convenção do F1 continua valendo.

## Contexto

O front foi montado no F1 sobre o React Aria Components (comportamento e acessibilidade, sem estilo), com o visual dos tokens de `shared/tema/tokens.css` aplicado pelo Tailwind. As listagens são tabelas HTML escritas à mão, com filtros acima e paginação no servidor; os gráficos do Panorama são barras de CSS.

A issue #185 pede, nas listagens da equipe, ordenação e filtro pelo cabeçalho, escolha de colunas e exportação, e gráficos no Panorama e no contrato. Em 13/11 o Daniel decidiu: PrimeReact só onde poupa mais código, sem trocar os componentes de `shared/ui`; modo sem estilo com *passthrough* para os tokens; CSP por hash conferida; medir o tamanho do app e a acessibilidade; e um ADR que emende a convenção do F1 com a fronteira entre as duas bibliotecas.

Três restrições pesam:

- **CSP do SPA** (segurança §9, RNF-SEG-12): `style-src 'self'` com hashes, sem `'unsafe-inline'` nem `'unsafe-eval'`. Todo `<style>` que uma biblioteca cria em tempo de execução precisa ter texto fixo, para caber num hash; hoje são dois, do React Aria, conferidos pelo `pnpm csp:conferir`.
- **Tamanho** (RNF-DES-04): o arquivo de entrada (93,0 kB gzip em 17/12/2026) não pode crescer mais que 5 kB por causa disso; tabela e gráficos só baixam onde são usados, nunca no portal nem na área de operação.
- **Duas bibliotecas de componentes** no mesmo app dividem foco, teclado, camadas por cima (menus, janelas) e estilo. Sem uma fronteira, cada tela escolhe uma e o comportamento diverge.

## Decisão

1. **Fronteira.** O React Aria (com os componentes de `shared/ui`) continua dono de tudo que é controle ou se abre por cima: botões, campos, listas de escolha (`CampoSelecao`), marcadores, abas, menus, *popovers*, janelas, painel lateral, confirmação e paginação. O PrimeReact entra só com dois componentes de dado:
   - **`DataTable`/`Column`**, para a estrutura das tabelas de listagem paginadas no servidor: cabeçalho ordenável (com `aria-sort`), linhas, linha que se expande e estado vazio; em modo sob demanda (`lazy`), sem ordenar, filtrar nem paginar no navegador;
   - **`Chart`**, para os gráficos (sobre o Chart.js, D3 do design do F19).

   Ficam fora, mesmo vindo junto no pacote: filtro em menu do `DataTable`, `Paginator`, `Dropdown`, `MultiSelect`, `Calendar`, `Dialog`, `OverlayPanel`, `Tooltip`, `ContextMenu` e a exportação do próprio `DataTable` (que só vê as linhas carregadas). O filtro do cabeçalho e o menu "Colunas" são *popovers* do React Aria dentro do cabeçalho. Usar outro componente do PrimeReact é emenda a este ADR.
2. **Sem estilo, com passthrough para os tokens.** `PrimeReactProvider` com `unstyled: true` e o *passthrough* (`pt`) escrito do zero com as classes dos tokens, num arquivo por componente (`shared/tabela/passthrough.ts`, `shared/graficos/passthrough.ts`). Nenhuma folha de tema do PrimeReact (`primereact/resources/**`) e nenhum *preset* pronto: o lint barra a importação. As cores do gráfico vêm dos tokens lidos do documento e são relidas quando o tema ou o couro mudam.
3. **Só pelos invólucros.** O PrimeReact e o Chart.js são importados só em `shared/tabela` e `shared/graficos`; as telas usam os invólucros (`Tabela`, `Grafico`). O `PrimeReactProvider` fica dentro do invólucro, nunca na casca. O portal (`portal/*`, `routes/portal`) e a área de operação (`src/areaOperacao`) não importam os invólucros. O lint barra os três casos.
4. **CSP por hash, com versão presa.** A política continua sem `'unsafe-inline'` e sem `'unsafe-eval'`. Cada `<style>` de texto fixo que o PrimeReact ou o Chart.js cria entra em `style-src` pelo hash, ao lado dos dois do React Aria, e no `conferir-csp.mjs` (texto esperado, trecho no bundle e a contagem de `<style>` criados). Recurso que monta `<style>` com seletor ou valor gerado em tempo de execução não é usado (no `DataTable`: pilha responsiva, redimensionar, reordenar e congelar colunas). As versões do `primereact` e do `chart.js` ficam presas sem `^`; atualizar é um PR próprio que recalcula os hashes e as medidas. Além da conferência estática do build, a CSP é conferida no navegador: a fumaça e a bancada dos componentes rodam com a política de produção e falham em qualquer violação.
5. **Sob demanda e com teto.** Tabela e gráficos ficam em arquivos próprios do build, baixados pela rota que os usa. O teto do arquivo de entrada fica em `apps/web/tamanho.json` (base medida na `main` logo antes do PR que traz o PrimeReact e o Chart.js, o F19a, mais 5 kB gzip) e a CI barra quem passar; subir o teto é decisão escrita no PR que o sobe.
6. **Acessibilidade é requisito do componente, não da tela** (RNF-ACE-01): tabela com nome, cabeçalhos de coluna, direção da ordem e total anunciado; gráfico (desenhado em `<canvas>`) sempre com nome e alternativa em texto com todos os números, e toda ação do gráfico (abrir cliente, mês) também por link na alternativa. Verificação automática (axe) na bancada e na fumaça, sem violação séria ou crítica.
7. **Saída.** Se uma versão nova exigir `'unsafe-inline'`, estilo gerado ou passar do teto, fica a versão anterior até haver solução. Trocar de biblioteca é mexer só nos dois invólucros: a tabela volta ao `Table` do React Aria e os gráficos ao Chart.js direto ou a SVG.

## Consequências

**Positivas**
- Cabeçalho ordenável acessível, linha que se expande e gráficos prontos, sem escrever a lógica de ordenação de cabeçalho nem um desenhista de gráficos.
- O visual continua o dos tokens nos dois temas e nos três couros; o resto do app não muda.
- A CSP continua fechada e passa a ser conferida também no navegador, para toda a fumaça.
- O tamanho do app passa a ter teto conferido pela CI.

**Negativas / riscos**
- Duas bibliotecas de componentes para manter e atualizar; o PR de atualização do PrimeReact passa a recalcular hashes.
- O pacote do `DataTable` traz código que não usamos (filtro em menu, paginador), pago só nas telas com tabela.
- Gráfico em `<canvas>` não é lido pelo leitor de tela: a alternativa em texto é obrigatória e tem de ficar em sincronia com o gráfico (o invólucro monta as duas do mesmo dado).
- Foco e clique dentro do cabeçalho do `DataTable` (o botão de filtro do React Aria não pode disparar a ordenação) dependem de como as duas bibliotecas tratam o evento; a bancada do F19a prova, e um teste de unidade guarda.

## Alternativas consideradas

- **`Table` do React Aria** (do pacote que já é dependência, sem CSP nova): menos código baixado, mas a ordenação de três estados, a linha que se expande e o estado vazio seriam escritos à mão. Fica como saída do item 7 e como plano B se a prova do F19a falhar. Com a fronteira do item 1 (filtros, colunas e paginação no React Aria, `DataTable` em modo sob demanda), o código que o `DataTable` poupa é pouco (ordem de três estados, linha que se expande); a prova compara as duas na bancada, em linhas e em kB, e para se o PrimeReact não poupar código (design do F19, D1 critério 6 e D2).
- **TanStack Table** (sem interface, pequeno, do mesmo ecossistema do roteador): resolve estado de ordem e colunas, mas a marcação, o `aria-sort` e o teclado continuam nossos; poupa menos código que o `DataTable`.
- **PrimeReact com tema** (modo com estilo): visual pronto, mas diferente dos tokens, com dezenas de `<style>` injetados (um por componente) e uma folha de tema por couro.
- **PrimeReact em tudo** (filtros em menu, `Paginator`, `MultiSelect` de colunas): mais código poupado, mas dois gerenciadores de foco e de camadas no mesmo cabeçalho e listas de escolha com comportamento diferente do `CampoSelecao` (busca sem acento, Esc volta ao valor anterior).
- **Gráficos sem biblioteca** (barras de CSS e SVG à mão, como a decisão 6 do F6): nada a baixar e acessível por construção, mas a evolução de 12 meses com duas séries, marcas e escolha de mês vira um desenhista próprio.
- **Recharts** (SVG): sem `<canvas>`, mas outra dependência fora do PrimeReact, maior que o Chart.js.

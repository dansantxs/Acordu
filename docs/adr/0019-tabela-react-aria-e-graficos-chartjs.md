# ADR 0019 — Tabelas de listagem com o `Table` do React Aria e gráficos com o Chart.js direto

- **Status:** Aceito. Decidido pelo Daniel no chat em 17/12/2026 ("Plano B React Aria"), com os números da prova do F19a (abaixo), depois que a prova com o PrimeReact parou no critério 3. O F19a é o PR que traz o código e registra este ADR na lista do `README.md` e do `CLAUDE.md`.
- **Data:** 17/12/2026 (rascunho com o PrimeReact no design do F19; reescrito no mesmo dia, depois da prova); medidas finais do F19a em 18/12/2026
- **Contexto do projeto:** Acordu (app da equipe, `apps/web`); marco F19, issue #185
- **Emenda:** convenções §4, "Stack do front" (F1): o React Aria Components continua a única biblioteca de componentes, e o Chart.js entra só para desenhar gráficos; e a decisão 6 do F6 (Panorama com barras desenhadas à mão, "sem biblioteca de gráficos"). O resto da convenção do F1 continua valendo.

## Contexto

O front foi montado no F1 sobre o React Aria Components (comportamento e acessibilidade, sem estilo), com o visual dos tokens de `shared/tema/tokens.css` aplicado pelo Tailwind. As listagens são tabelas HTML escritas à mão, com filtros acima e paginação no servidor; os gráficos do Panorama são barras de CSS.

A issue #185 pede, nas listagens da equipe, ordenação e filtro pelo cabeçalho, escolha de colunas e exportação, e gráficos no Panorama e no contrato. Em 13/11 o Daniel decidiu experimentar o PrimeReact só onde poupasse mais código, sem estilo, sem trocar `shared/ui`, com CSP por hash conferida e o tamanho e a acessibilidade medidos. O design do F19 (D1) pôs uma prova com parada antes de qualquer tela: o F19a montou os invólucros `Tabela` e `Grafico` com o PrimeReact 10, uma bancada servida com a CSP de produção e um esboço da mesma `Tabela` com o `Table` do React Aria, para comparar.

Três restrições pesam:

- **CSP do SPA** (segurança §9, RNF-SEG-12): `style-src 'self'` com hashes, sem `'unsafe-inline'` nem `'unsafe-eval'`. Todo `<style>` criado em tempo de execução precisa de texto fixo, para caber num hash; hoje são dois, do React Aria, conferidos pelo `pnpm csp:conferir`.
- **Tamanho** (RNF-DES-04): o arquivo de entrada (92,99 kB gzip na `main` em 28351e9, 17/12/2026) não cresce mais que 5 kB por causa disso; tabela e gráficos só baixam onde são usados, nunca no portal nem na área de operação.
- **Uma dona do foco e do teclado.** Duas bibliotecas de componentes no mesmo cabeçalho dividem foco, clique e camadas por cima.

### O que a prova mediu (F19a, 17/12/2026; detalhes em `docs/specs/F19-primereact/notas/desenvolvedor-F19a.md`)

| | PrimeReact 10.9.9 (`DataTable` sem estilo + *passthrough*) | `Table` do React Aria (esboço) |
|---|---|---|
| Arquivo da tabela | **107,42 kB gzip** (orçamento da prova: 80): o `DataTable` importa junto `dropdown`, `inputnumber`, `icons`, `paginator`, `virtualscroller`, `tooltip` e `react-transition-group`, que o modo sob demanda não tira | 22,36 kB gzip (invólucro com o `Table`) + ~6,9 kB de peças de grade do React Aria |
| O que uma listagem baixa além da entrada | 175,8 kB (zlib) | 96,2 kB (zlib) |
| Código próprio (sem testes nem linhas em branco) | 192 linhas | 211 linhas |
| `<style>` novos na CSP | três hashes (estilo base, `virtualscroller` montado mesmo desligado, um `<style>` vazio) | nenhum |
| Teclado | `<th>` focável; Tab passa pelos links das linhas | grade: Tab entra na tabela e as setas andam pelas células |

Gráficos: o `Chart` do PrimeReact, que carrega o `chart.js/auto`, deu 101,5 kB gzip (orçamento 90); o Chart.js direto, registrando só barras, eixos, legenda e dica, deu **58,91 kB gzip**, com 15 linhas a mais no invólucro (187 × 172). O Chart.js não cria `<style>`. A entrada ficou em +0,19 kB com os dois invólucros carregados sob demanda. Nos dois casos, a bancada com a CSP de produção não registrou violação, o axe não acusou violação séria nem crítica nos dois temas e nos três couros, e nenhum aviso apareceu no console.

### Medidas finais do F19a (18/12/2026, com o invólucro final)

Refeitas depois da decisão, com a `Tabela` sobre o `Table` do React Aria e o `Grafico` sobre o Chart.js 4.6.3 (detalhes na seção "Plano B" das notas do desenvolvedor do F19a):

| Medida | Resultado |
|---|---|
| Entrada sem tela usando os invólucros (o build que vai à `main`) | 302,09 kB, **92,99 kB gzip**, igual à base |
| Entrada com uma rota de medida que usa os dois invólucros (descartada) | 93,29 kB gzip (+0,30 kB; teto da prova: +5 kB) |
| Arquivo `tabela` (invólucro, `Table` e as peças de tabela e de grade que só a tabela usa) | 74,15 kB, **22,50 kB gzip** |
| Arquivo `graficos` (Chart.js registrado só com barras, eixos, legenda e dica, mais o invólucro) | 173,87 kB, **60,47 kB gzip** |
| O que uma rota com a tabela baixa além da entrada | 76,4 kB (zlib; 96,2 kB no esboço da prova) |
| `<style>` criados pelo bundle | 2, os do React Aria já na política; nenhum hash novo |
| Código próprio da `Tabela` (sem linhas em branco nem comentários) | 263 linhas, 238 sem os tipos comuns (211 no esboço) |

Na bancada com a CSP de produção, nenhuma `securitypolicyviolation` nem aviso no console ao ordenar (clique, Enter, Espaço), abrir o filtro e "Colunas", abrir a linha, desenhar, passar o mouse e clicar no gráfico e trocar tema e couro; o axe não acusou violação séria nem crítica em nenhum desses estados, nos dois temas e nos três couros; o teclado em grade (Tab entra e sai numa parada, as setas chegam aos cabeçalhos, ao botão de filtro e às células, Esc devolve o foco ao botão de filtro) foi conferido no Chromium.

Leitura: com a fronteira escolhida (filtros, "Colunas", paginação, ordem no endereço e exportação nossos nos dois casos), o PrimeReact poupava 19 linhas (9%) e custava ~80 kB gzip a mais por listagem e três hashes novos na CSP.

## Decisão

1. **Tabela com o `Table` do React Aria, sem biblioteca nova.** As tabelas de listagem paginadas no servidor usam o `Table` do React Aria Components (`Table`, `TableHeader`, `Column`, `TableBody`, `Row`, `Cell`), do pacote que já é dependência, só pelo invólucro `shared/tabela/Tabela`. O invólucro faz o que a biblioteca não faz: a ordem de três estados (o terceiro volta à ordem padrão, que não marca coluna), com `sortDescriptor` controlado pelo endereço; a linha que se expande (uma `Row` extra logo abaixo, com uma `Cell` que ocupa todas as colunas, aberta por um botão com `aria-expanded`); o total anunciado numa região viva fora da tabela. O estado vazio vem do `renderEmptyState`, o nome da tabela do `aria-label`, e o estilo das classes dos tokens no próprio JSX, como as tabelas de hoje. A tabela não ordena, não filtra nem pagina no navegador: tudo vem da API. Filtro de coluna e menu "Colunas" são *popovers* do React Aria no cabeçalho, com os campos de `shared/ui`; a paginação continua a `Paginacao`.
2. **Teclado de grade.** O `Table` do React Aria é uma grade (`role="grid"`): Tab entra na tabela e sai dela numa parada só, as setas andam pelas células e pelos controles dentro delas (cabeçalho, botão de filtro, links da linha), Enter e Espaço no cabeçalho ordenável ordenam. É outro modelo que o das listas não trocadas (tarefas, triagem), onde Tab passa por cada link; os dois são acessíveis, e a ajuda de cada listagem trocada diz como navegar.
3. **Gráficos com o Chart.js direto.** Os gráficos usam o Chart.js, com versão presa, só pelo invólucro `shared/graficos/Grafico`, que cria, atualiza e destrói o gráfico. Registra só o que usa (hoje: controlador e elemento de barras, eixos de categoria e linear, legenda e dica), nunca o `chart.js/auto`; tipo novo de gráfico é registrado no invólucro, no PR que o usa, com a medida de tamanho. Os traços de 80% e 100% são um *plugin* de desenho nosso, sem pacote de anotação. As cores vêm dos tokens, por `shared/graficos/cores.ts`, relidas quando o tema ou o couro mudam.
4. **Fronteira e lint.** O `chart.js` só é importado em `shared/graficos`; os componentes de tabela do React Aria (`Table`, `TableHeader`, `Column`, `TableBody`, `Row`, `Cell`), só em `shared/tabela`; a bancada dos componentes (`src/bancada`) pode importar os dois. As telas usam os invólucros. O portal (`portal/*`, `routes/portal`) e a área de operação (`src/areaOperacao`) não importam os invólucros. Nenhuma folha de estilo de biblioteca (tema pronto) é importada: o React Aria e o Chart.js não têm, e biblioteca que exija uma é emenda a este ADR. O lint (`no-restricted-imports`) barra os casos acima.
5. **CSP sem afrouxar.** A política continua sem `'unsafe-inline'` e sem `'unsafe-eval'`, e a decisão não acrescenta hash: os dois `<style>` do React Aria já estão na política, e o Chart.js não cria `<style>`. Os três hashes do PrimeReact que a prova pôs no `_headers` saem. O `conferir-csp.mjs` continua contando os lugares do bundle que criam `<style>` (inclusive o build da bancada, que já usa os invólucros) e falha se a contagem ou o texto mudar. A versão do `chart.js` fica presa sem `^`; atualizar é um PR próprio que roda a bancada e refaz as medidas. Além da conferência estática do build, a CSP é conferida no navegador: a bancada e a fumaça rodam com a política de produção e falham em qualquer violação.
6. **Sob demanda e com teto.** Tabela e gráficos ficam em arquivos próprios do build (`tabela` e `graficos`, nomes fixos pelo agrupamento de pacotes), baixados pela rota que os usa. O teto do arquivo de entrada fica em `apps/web/tamanho.json` (base medida na `main` logo antes do F19a, 92,99 kB gzip, mais 5 kB) e a CI barra quem passar, e também a entrada, o portal ou a área de operação que alcançarem a tabela ou os gráficos; subir o teto é decisão escrita no PR que o sobe.
7. **Acessibilidade é requisito do componente, não da tela** (RNF-ACE-01): tabela com nome, cabeçalhos de coluna, direção da ordem (`aria-sort`) e total anunciado; gráfico (desenhado em `<canvas>`) sempre com nome e alternativa em texto com todos os números, e toda ação do gráfico (abrir cliente, mês) também por link na alternativa. Verificação automática (axe) na bancada e na fumaça, sem violação séria ou crítica.
8. **Saída.** Trocar de biblioteca é mexer só nos dois invólucros. Se uma versão nova do Chart.js exigir `'unsafe-inline'` ou passar do teto, fica a anterior até haver solução; os gráficos podem ir a SVG desenhado no `Grafico` sem mudar as telas.

## Consequências

**Positivas**
- Nenhuma biblioteca de componentes nova: foco, teclado, camadas por cima e cabeçalho com um dono só, o React Aria.
- ~80 kB gzip a menos por listagem que com o PrimeReact, e nenhum `<style>` novo para manter no hash.
- Gráficos prontos (eixos, dica, escala, toque) sem um desenhista próprio, com o pacote pago só nas telas com gráfico.
- O visual continua o dos tokens nos dois temas e nos três couros; a CSP passa a ser conferida também no navegador; o tamanho do app ganha teto conferido pela CI.

**Negativas / riscos**
- A ordem de três estados, a marca de direção e a linha que se expande são código nosso no invólucro (19 linhas a mais que com o PrimeReact, na prova), guardado por testes de unidade.
- A linha que se expande é uma `Row` a mais dentro da grade: o leitor de tela a conta como linha e as setas passam por ela. O botão leva `aria-expanded` e `aria-controls`, e a conferência com NVDA e VoiceOver do F19 inclui a auditoria.
- Listas trocadas (grade) e não trocadas (Tab por link) navegam diferente pelo teclado até as outras listas trocarem.
- O `react-aria-components` segue com a faixa de versão de hoje (`^`): uma atualização pode mudar a grade ou um dos dois `<style>`; o `conferir-csp.mjs`, a bancada e os testes do invólucro pegam.
- Gráfico em `<canvas>` não é lido pelo leitor de tela: a alternativa em texto é obrigatória e sai do mesmo dado, montada pelo invólucro.

## Alternativas consideradas

- **PrimeReact 10 sem estilo (`DataTable`/`Column` e `Chart`), com *passthrough* para os tokens** (o rascunho deste ADR e a recomendação do design até a prova): tabela de 107,42 kB gzip (orçamento 80), 175,8 kB baixados por listagem além da entrada (contra 96,2 kB), três `<style>` novos na CSP (um deles do `VirtualScroller`, montado mesmo desligado) e 192 linhas de código próprio contra 211; o `Chart` com o `chart.js/auto` deu 101,5 kB gzip (orçamento 90). Rejeitada pelo Daniel em 17/12/2026: poupa 9% do código e custa ~80 kB por listagem.
- **PrimeReact 10 com o orçamento da tabela subido para ~110 kB:** era o caminho já pronto na branch da prova; rejeitado pelo mesmo motivo.
- **PrimeReact 11** (`latest` em 17/12/2026, 11.2.4): não tem o `Chart` e trocou o `DataTable` por peças compostas (`DataTableRoot`, `DataTableTHeadCell`…), sem `removableSort`, `rowExpansionTemplate` nem `PrimeReactProvider` com `unstyled`/`pt`. As peças que a tabela usaria mediram ~44 kB gzip (173 kB sem comprimir), mas o estilo que ele injeta (`@primeuix/styled`) não foi conferido na CSP, e o design e este ADR teriam de ser refeitos sobre outra API.
- **PrimeReact com tema** (modo com estilo): visual diferente dos tokens, dezenas de `<style>` e uma folha de tema por couro.
- **PrimeReact em tudo** (filtros em menu, `Paginator`, `MultiSelect` de colunas): dois gerenciadores de foco e de camadas no mesmo cabeçalho e listas de escolha diferentes do `CampoSelecao`.
- **TanStack Table** (sem interface): resolve estado de ordem e colunas, que já são nossos (endereço e navegador); a marcação, o `aria-sort` e o teclado continuariam nossos.
- **Gráficos sem biblioteca** (barras de CSS e SVG à mão, como a decisão 6 do F6): nada a baixar, mas a evolução de 12 meses com duas séries, marcas e escolha de mês vira um desenhista próprio. Fica como saída do item 8.
- **Recharts** (SVG): sem `<canvas>`, mas maior que o Chart.js registrado só com barras.

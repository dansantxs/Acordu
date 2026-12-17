# F19a — notas do desenvolvedor (prova do D1, 17/12/2026)

Resultado: **a prova para no critério 3** (arquivo da tabela 107,4 kB gzip, orçamento 80 kB). Os outros cinco critérios passam (o dos gráficos depois da troca automática do D3 para o Chart.js direto). O ADR 0019 continua Proposto; segurança §9, deploy-ci §3, estrutura, `CLAUDE.md`, `README.md` e a coluna Teste da spec não foram mexidos, como o handoff pede para o caso de parada. O código da prova fica na branch, para o Daniel decidir com os números.

## Versões (presas, sem `^`)

- `primereact` **10.9.9** (dist-tag `v10-stable`; peer `react ^17 || ^18 || ^19`). A `latest` é a 11.2.4, mas a 11 não tem o `Chart` e trocou o `DataTable`/`Column` por peças compostas (`DataTableRoot`, `DataTableTHeadCell`…), sem `removableSort`, `rowExpansionTemplate` nem `PrimeReactProvider` com `unstyled`/`pt` como o ADR e o design descrevem. Fiquei na 10 (premissa 1 do arquiteto: "a estável compatível com o React 19").
- `chart.js` **4.6.3** (a mais nova, de 06/12/2026).
- `@axe-core/playwright` 4.14.1 (dev).
- `pnpm add` sem aviso de peer, sem `--force` e sem `overrides`. O PrimeReact 10 traz `react-transition-group` 4.4.5, que só usa `findDOMNode` (removido no React 19) quando falta `nodeRef`; o caminho da tabela não passa por ele.

## Base do tamanho (D8)

`main` em 28351e9 (merge do #296), antes de qualquer mudança: entrada `index-Bod1FVlY.js` **302,09 kB, 92,99 kB gzip** (relatório do Vite; 92,13 kB com zlib nível 6). É a base que o F19b gravaria no `tamanho.json`.

## Medidas por critério

Números de gzip do relatório do Vite, salvo onde diz "zlib" (soma dos arquivos que o `import()` baixa, medida com zlib nível 6, um pouco abaixo do Vite).

1. **`<style>` com texto fixo e sem violação — passa.** Com a tabela na tela, o PrimeReact cria três `<style>` (o React Aria continua com os dois de antes):
   - `base` (`.p-hidden-accessible`, `.p-overflow-hidden`): `'sha256-JE1tcvlXH6qavyMOZvuChCPlHOJ0eVdh7xKpJhkbzww='`;
   - `virtualscroller`: o `DataTable` monta o `VirtualScroller` mesmo desligado, e ele carrega o próprio estilo mesmo no modo sem estilo: `'sha256-1fFFcb4ZF24nQzkqQbsVdu2s4Wnl//C7TpkEI8SRH5k='`;
   - vazio: todo `<style>` do PrimeReact entra no documento **antes** de receber o texto (`useStyle.load`), e o `global` fica vazio sem `pt.global.css`; o navegador confere o vazio: `'sha256-47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU='`.
   Os três são literais da biblioteca (iguais em duas cargas, conferido pelo Playwright, e em todos os builds da sessão). Estilos com seletor gerado (`createInlineStyle`: pilha responsiva, redimensionar e reordenar colunas) só aparecem com recursos que o ADR proíbe. O Chart.js não cria `<style>`. Bancada com a CSP de produção: nenhuma `securitypolicyviolation` ao ordenar, abrir filtro e "Colunas", abrir linha, desenhar, passar o mouse, clicar no gráfico e trocar tema e couro.
2. **Entrada ≤ base + 5 kB — passa.** Com a rota de medida (os dois invólucros por `lazy()`): 93,18 kB gzip (+0,19 kB); com o esboço do plano B junto, 93,28 kB. Sem a rota (o build que fica), 92,99 kB: nenhuma tela usa os invólucros ainda.
3. **Tabela ≤ 80 kB, gráficos ≤ 90 kB — FALHA na tabela.**
   - `tabela`: **407,33 kB, 107,42 kB gzip**. Sem minificar, o próprio `primereact/datatable` tem 284 kB; ele importa direto `dropdown` (62 kB), `inputnumber` (49 kB), `icons` (49 kB), `paginator` (41 kB), `virtualscroller` (36 kB), `tooltip` (25 kB), `react-transition-group` (19 kB) e outros, que o modo `lazy` não tira (o módulo é um só, sem como podar). Mais 2,2 kB do invólucro. Tudo o que a listagem baixa além da entrada, contando os pedaços do React Aria (popover, diálogo, marcador) que a entrada não tem: 175,8 kB (zlib).
   - `graficos` com o `Chart` do PrimeReact (D3 (a)): 75,74 kB + 25,79 kB do núcleo do PrimeReact (`api`, `componentbase`, `hooks`, `utils`) = **101,5 kB**, acima de 90. Troca automática do D3 (b): **Chart.js direto, registrando só barras, eixos, legenda e dica: 170,00 kB, 58,91 kB gzip** (63,6 kB zlib com o invólucro). Passa.
4. **Instala sem forçar e sem aviso — passa.** Ver versões. Nos testes de unidade da tabela e do gráfico, `console.warn` e `console.error` espionados e não chamados; na bancada, nenhum aviso nem erro no console (o teste falha se houver).
5. **Teclado, filtro e axe — passa.** Enter e Espaço no `<th>` focado ordenam (crescente → decrescente → padrão, `aria-sort` `ascending`/`descending`/`none`); o botão "Filtrar Prioridade" (React Aria) dentro do `<th>` ordenável abre o *popover* pelo clique e pelo Enter sem ordenar, e Esc devolve o foco a ele. Para isso o filtro fica num `<span>` que para a propagação do clique: o `DataTable` ordena em qualquer clique dentro do `<th>` ordenável, salvo no botão de filtro dele (`data-pc-section="filtermenubutton"`). Axe (WCAG 2 A e AA) sem violação séria nem crítica em todos os estados, nos dois temas e nos três couros.
6. **A tabela com PrimeReact poupa código frente ao plano B — passa, por pouco.** Esboço com o `Table` do React Aria fazendo o mesmo na bancada (ordem de três estados com a marca, filtro e "Colunas" no cabeçalho, linha que se expande por uma `Row` extra com `Cell colSpan`, estado vazio, total anunciado, nome), conferido por um teste do Playwright com axe limpo. Linhas de código próprio sem brancas nem comentários, sem os tipos comuns (`Ordem`, `ColunaTabela`, `PropsTabela`, 24 linhas, que o esboço importava):

   | | PrimeReact (`Tabela.tsx` + `passthrough.ts`) | Plano B (`Table` do React Aria) |
   |---|---|---|
   | Linhas | **192** (173 + 19) | **211** |
   | Arquivo próprio da tabela | 107,42 kB gzip (`tabela`) + 2,16 kB (invólucro) | 22,36 kB gzip (invólucro com o `Table`) + ~6,9 kB (zlib) de pedaços de grade do React Aria |
   | O que a listagem baixa além da entrada | 175,8 kB (zlib) | 96,2 kB (zlib) |
   | Teclado | `<th>` focável, Tab passa pelos links | grade: Tab entra na tabela e as setas andam pelas células |

   Cerca de 90 linhas são iguais nas duas (filtro no cabeçalho, "Colunas", marca da ordem, ícone); a diferença está no miolo. O PrimeReact poupa 19 linhas (9%) e custa ~80 kB gzip a mais por listagem.

   Gráfico (só registro, sem parada): `Chart` do PrimeReact 172 linhas (168 + 4 do *passthrough*) × Chart.js direto 187 (+15, o design estimava 40).

## Para o Daniel decidir (o que muda com cada caminho)

- **Subir o orçamento da tabela para ~110 kB gzip** e seguir com o PrimeReact 10: a entrada não muda (a tabela só baixa nas listagens), e o F19b segue como planejado. É o caminho que já está na branch: falta só aceitar o ADR, documentar e preencher a coluna Teste.
- **Plano B, `Table` do React Aria**: ~80 kB a menos por listagem e nenhum `<style>` novo na CSP, com 19 linhas a mais e o teclado de grade (F19-87 admite setas). O ADR 0019 seria reescrito sem o PrimeReact; o `Grafico` com Chart.js direto fica como está.
- **PrimeReact 11** (peças compostas do `DataTable`): medi à parte, só para referência, as peças que a tabela usaria (`Root`, `Table`, `THead…`, `Sort`, `SortIndicator`, `TBody`, `Row`, `Cell`, `RowExpansion`, `RowToggle`, `EmptyTBody`), com o React de fora: 173 kB, ~44 kB gzip. É outra API, o estilo que ele injeta (`@primeuix/styled`) não foi conferido na CSP, e o ADR e o design teriam de ser refeitos sobre ela.

Em qualquer caminho, os gráficos ficam no Chart.js direto (D3 (b)), e o item 1 do ADR ("`Chart`, para os gráficos") muda para "Chart.js direto no invólucro".

## O que ficou na branch

- `apps/web/package.json` e lockfile: `primereact` 10.9.9 e `chart.js` 4.6.3 presos; `@axe-core/playwright`; scripts `bancada:build`, `bancada:preview`, `e2e:bancada`; o `csp:conferir` confere também o build da bancada.
- `src/shared/tabela/Tabela.tsx` e `passthrough.ts`: `DataTable` com `lazy`, `removableSort`, ordem controlada, filtro de coluna e "Colunas" em *popover* do React Aria, linha que se expande, estado vazio, total numa região viva, "Filtros em colunas escondidas".
- `src/shared/graficos/Grafico.tsx` e `cores.ts`: Chart.js direto (barras, eixos, legenda, dica), traços de 80% e 100% por um *plugin* nosso, destaque do mês que passou, alternativa em texto com todos os números e ações, cores dos tokens relidas quando `data-tema` ou `data-couro` mudam.
- Bancada: `bancada.html`, `src/bancada/` (dados fixos: 23 projetos em 3 páginas, filtro em coluna escondida, linha aberta, lista vazia, gráfico de 12 meses com o mês que passou e gráfico empilhado horizontal), só no modo `bancada` (`dist-bancada`), nunca no build de produção.
- `vite.config.ts`: *plugin* que põe os cabeçalhos do bloco `/*` de `public/_headers` no `vite preview` (só no modo `bancada` por ora; o F19b o liga na fumaça) e o agrupamento `tabela`/`graficos`.
- `playwright.config.ts`: projeto `bancada` (porta 5174) ao lado da fumaça; `e2e/bancada.e2e.ts`.
- `public/_headers` e `scripts/conferir-csp.mjs` com os três hashes do PrimeReact; `scripts/conferir-csp.test.mjs`.
- Testes de unidade: `src/shared/tabela/Tabela.test.tsx`, `src/shared/graficos/Grafico.test.tsx`.
- Removidos antes de devolver: a rota de medida (`src/routes/medida-f19a.tsx`) e o esboço do plano B (`src/bancada/planoB/`) com o teste dele.

## Decisões não óbvias

1. **Agrupamento sem levar as dependências** (`codeSplitting.includeDependenciesRecursively: false`). Com o padrão (`true`), o grupo `tabela` capturava o módulo `react` (que o PrimeReact importa) e o gráfico passava a baixar a tabela inteira para ter o `react`. Sem a recursão, o `react` fica na entrada. Custo: o pedaço `tabela` importa da entrada, e uma importação **estática** dos invólucros a partir da entrada cria um ciclo que quebra na carga (`require_react_dom is not a function`, visto na bancada). Por isso a bancada carrega o conteúdo com `lazy()`, como as telas vão fazer; o lint do F19b (invólucros fora da entrada, do portal e da operação) passa a guardar isso.
2. **`conferir-csp.mjs` confere também a `dist-bancada`.** No build de produção do F19a nenhuma tela usa a tabela, então o PrimeReact não está no bundle e o script não teria onde achar os textos. O script ganhou a pasta como argumento, acha o literal de cada estilo do PrimeReact no bundle pela marca e confere o hash (o texto é longo demais para ficar no script); sem o PrimeReact no bundle, só exige os hashes na política. A contagem de lugares que criam `<style>` passa de 2 para 4 com o PrimeReact (`useStyle` e `DomHandler.createInlineStyle`).
3. **Projeto `bancada` no mesmo `playwright.config.ts`**, com `webServer` em lista: o `pnpm e2e` do job E2E passa a rodar também a bancada (o segundo servidor compila o modo `bancada` e serve na 5174). Rodar só a bancada (`pnpm e2e:bancada`) ainda sobe o `vite preview` da fumaça, que precisa do `dist` (como hoje).
4. **`reducedMotion: 'reduce'` na bancada**: o botão do React Aria tem transição de cor; o axe, rodado logo depois de trocar o tema, media a cor do meio da transição e acusava contraste. O `estilos.css` já desliga transições nesse modo.
5. **Filtro do cabeçalho sem ordenar**: `stopPropagation` no clique do `<span>` que envolve o filtro (em vez de usar o atributo interno `filtermenubutton` do PrimeReact).
6. **Localmente**, o Chromium da máquina (`/opt/pw-browsers/chromium`) por uma config temporária fora do repositório (o Playwright 1.56 do projeto procura outra versão). A conferência manual no Firefox e no Safari (design, "Conferências manuais") não foi feita: não há esses navegadores nesta sessão.

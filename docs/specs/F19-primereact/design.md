# Design — F19: listagens com ordenação, filtro por coluna, colunas e exportação; Panorama e consumo do contrato em gráficos

Spec: [spec.md](spec.md). Processo: skill `fabrica:processo` §3.3 (plugin `fabrica`) e `docs/processo.md`. ADRs: 0001, 0002, 0004, 0008, 0009, 0010, 0015, 0017; **ADR novo: [0019](../../adr/0019-primereact-sem-estilo-em-tabelas-e-graficos.md)** (fronteira React Aria × PrimeReact, modo sem estilo, CSP e tamanho; Proposto até a prova do F19a). Notas e premissas: [notas/arquiteto.md](notas/arquiteto.md).

| | |
|---|---|
| **Status** | Proposto |
| **Data** | 17/12/2026 |
| **Issue** | #185 |

Os comportamentos estão nos cenários; aqui fica o **como**. Enquanto o G2 não decide as perguntas da spec §4, valem as recomendações; a §1.1 diz o que muda com cada resposta. Decidido pelo Daniel em 13/11 (issue #185) e não reaberto aqui: PrimeReact só onde poupa mais código, sem trocar `shared/ui`; modo sem estilo com *passthrough* para os tokens; ADR novo com a fronteira; CSP por hash conferida; medir tamanho e acessibilidade.

O marco só lê: nenhuma entidade, evento ou gravação nova. A API ganha `ordem` em cinco listas, uma rota `.csv` por listagem, a frase no registro da auditoria e a evolução do consumo do contrato; o resto é front e CI.

## 1. Decisões

Proposto. O G2 (merge do PR de spec e design) registra a escolha de cada D; "seguindo as recomendações" vale para todas.

1. **D1 — Prova de conceito no F19a, com parada, antes das cercas** (F19-81, F19-82, F19-84; ADR 0019).
   - (a) **Recomendado.** O primeiro PR só prova: instala o PrimeReact e o Chart.js (versões presas), monta os dois invólucros (`shared/tabela/Tabela`, `shared/graficos/Grafico`) com o *passthrough* dos tokens e o agrupamento de pacotes do build (arquivos `tabela` e `graficos`), **sem trocar nenhuma tela**, e põe os hashes novos no `_headers` e no `conferir-csp.mjs`. Eles são exercitados numa **bancada**: entrada própria do Vite (`apps/web/bancada.html`, `src/bancada/`), construída só no modo `bancada` (nunca no build de produção), com dados fixos (várias páginas, filtro em coluna escondida, linha aberta, gráfico com mês que passou), servida pelo `vite preview --mode bancada` com a CSP lida do `public/_headers` e percorrida por um projeto `bancada` do Playwright que escuta `securitypolicyviolation` e passa o axe. As cercas permanentes (CSP de produção na fumaça, axe na fumaça, conferência de tamanho, lint da fronteira) ficam para o F19b, depois da parada. **Passa** se tudo abaixo for verdade; senão o PR para, registra a medida e volta ao Daniel com o plano B (o `Table` do React Aria e o Chart.js direto ou SVG, ADR 0019, alternativas), sem trocar listagem nenhuma:
     1. cada `<style>` criado pelo PrimeReact e pelo Chart.js tem texto fixo (o mesmo em duas cargas e em dois builds), cabe num hash, e a bancada servida com a CSP de produção não registra violação ao ordenar, abrir filtro e "Colunas", expandir linha, desenhar o gráfico, passar o mouse e trocar tema e couro;
     2. o arquivo de entrada fica ≤ base + 5 kB gzip, medido no build de produção com uma rota de medida que carrega os dois invólucros com `lazy()` (descartada antes do merge); a base é a entrada medida na `main` logo antes do F19a (D8), ≈ 93,0 kB;
     3. o arquivo da tabela fica ≤ 80 kB gzip e o dos gráficos ≤ 90 kB gzip (orçamento da prova, estimado sem medição; não vira teto da CI, pergunta 9). Gráficos acima do orçamento com o `Chart` do PrimeReact: troca para o Chart.js direto dentro do invólucro (D3 (b)) e mede de novo, sem voltar ao G2;
     4. o pacote instala sem forçar dependência com o React 19 e não registra aviso no console nos testes nem na bancada;
     5. na bancada, Enter e Espaço no cabeçalho ordenam; o botão de filtro (React Aria) dentro do `<th>` abre o *popover* sem disparar a ordenação; o axe não acusa violação séria nem crítica;
     6. **a tabela com PrimeReact poupa código frente ao plano B.** No mesmo PR, um esboço da `Tabela` com o `Table` do React Aria faz na bancada as mesmas coisas (ordem de três estados com a marca de direção, filtro e "Colunas" no cabeçalho, linha que se expande, estado vazio, total anunciado, nome da tabela). Mede-se, nas duas, o código próprio (invólucro, *passthrough* ou classes, sem testes nem linhas em branco) e o arquivo da tabela em kB gzip. Para se a versão com PrimeReact não tiver menos linhas que o esboço. O mesmo para o `Grafico` (com o `Chart` do PrimeReact × Chart.js direto), só registrado, sem parada (o D3 já troca pelo tamanho). O esboço não entra no merge; ficam os números no registro.

     Passou: o F19a marca o ADR 0019 como Aceito, com as medidas e a comparação do critério 6 no registro, e a série segue com as cercas (F19b).
   - (b) Sem prova: trocar direto a primeira listagem. Mais rápido se tudo der certo, mas uma CSP que não fecha ou um pacote pesado só aparece com a tela pronta, e voltar atrás desfaz tela, testes e ajuda.
   - (c) Prova num ramo descartável, fora da série: nada da bancada fica, e cada PR seguinte reconstrói a conferência no navegador.
   - (d) Prova e cercas num PR só (a primeira versão deste design): um PR grande, e as cercas (fumaça com CSP, axe, tamanho, lint) seriam escritas antes de saber se a prova passa.

2. **D2 — Fronteira entre React Aria e PrimeReact.** Vira o ADR 0019 (itens 1 a 3); aqui o resumo e a comparação com o plano B.
   - (a) **Recomendado.** PrimeReact só com `DataTable`/`Column` (estrutura, cabeçalho ordenável, linha que se expande, estado vazio; modo `lazy`) e `Chart`. Filtro de coluna e "Colunas" são *popovers* do React Aria no cabeçalho, com os campos de `shared/ui` (`CampoSelecao`, `CampoCliente`, `Marcador`, datas); paginação continua a `Paginacao` de hoje (página no endereço). Porque: um dono só para foco, teclado e camadas por cima; os filtros continuam iguais aos de hoje (busca sem acento, Esc volta ao valor anterior), o que os F19-50, F19-54 e F19-60 pedem; e o PrimeReact injeta menos `<style>`.
   - (b) PrimeReact completo no cabeçalho e no rodapé (filtro em menu, `MultiSelect` de colunas, `Paginator`): mais código poupado, com dois gerenciadores de foco no mesmo `<th>`, filtros diferentes dos de hoje e mais estilos para conferir.
   - (c) Sem PrimeReact (`Table` do React Aria): contra a decisão de 13/11; é o plano B do D1.

   **Comparação honesta com o plano B** (para o G2; a recomendação não muda, e o critério 6 do D1 mede). Com a fronteira (a), o que o PrimeReact faz por nós é pouco: filtros, "Colunas", paginação, ordem no endereço, total anunciado, catálogo de colunas e exportação são nossos nos dois casos, e em modo `lazy` o `DataTable` não ordena, não filtra nem pagina. Sobra:

   | Parte | `DataTable` (a) | `Table` do React Aria (plano B) |
   |---|---|---|
   | Marcação `table`/`thead`/`tbody` e `aria-sort` | pronto | pronto |
   | Ordem de três estados e marca de direção | pronto (`removableSort`, ícone) | o terceiro estado e o ícone, umas 15 a 25 linhas |
   | Linha que se expande (Detalhes da auditoria) | pronto (`rowExpansionTemplate`, `expandedRows`) | uma linha extra com o botão, umas 30 a 50 linhas |
   | Estado vazio | pronto | pronto (`renderEmptyState`) |
   | Estilo | *passthrough* (`pt`) escrito do zero, umas 40 a 80 linhas | classes no próprio JSX, como as tabelas de hoje |
   | Teclado | `<th>` focável e tabela comum: Tab passa pelos links das linhas | *grid*: Tab entra na tabela e as setas andam pelas células (outro modelo, também acessível) |
   | CSP e tamanho | `<style>` novos a pôr no hash; arquivo `tabela` novo (orçamento 80 kB gzip) | nenhum `<style>` novo; só o código do `Table`, do pacote que já é dependência |

   Estimativa minha, sem medição: o PrimeReact poupa de 50 a 80 linhas na tabela e custa de 40 a 80 no *passthrough*, ou seja, perto de zero de saldo; o ganho real é a linha que se expande e a tabela comum (sem *grid*). No gráfico, o `Chart` do PrimeReact poupa umas 40 linhas (criar, atualizar e destruir o `Chart.js`, D3 (b)). Por isso o critério 6 do D1: se a bancada mostrar que a tabela com PrimeReact não poupa código, o Daniel decide com os números.

3. **D3 — Como os gráficos usam o Chart.js** (F19-65 a F19-79, F19-92, F19-93; perguntas 5 e 6).
   - (a) **Recomendado.** O `Chart` do PrimeReact dentro do invólucro `Grafico`, que recebe as séries, monta o gráfico e a alternativa em texto do mesmo dado (lista ou tabela com todos os números e os links) e relê as cores dos tokens quando `data-tema` ou `data-couro` mudam (F19-86). Os traços de 80% e 100% do consumo são um *plugin* de desenho nosso, de poucas linhas, sem pacote de anotação. O `Chart` carrega o `chart.js/auto` sob demanda, num arquivo próprio. Porque: é a decisão de 13/11 e o invólucro isola a troca.
   - (b) Chart.js direto no invólucro, registrando só barras, eixos e dica: arquivo menor (sem os outros tipos de gráfico), com umas 40 linhas de invólucro a mais. É a troca automática do D1 se os gráficos passarem do orçamento.
   - (c) Sem biblioteca (barras de CSS e SVG, decisão 6 do F6): nada a baixar, mas a evolução de 12 meses com duas séries, marcas e escolha de mês vira um desenhista próprio.

4. **D4 — Onde nasce o CSV das listagens** (F19-27 a F19-39, F19-41 a F19-43, F19-45, F19-47, F19-63, F19-64, F19-102, F19-103; pergunta 4). Estende a convenção §3, "Exportação CSV".
   - (a) **Recomendado.** **Na API**, uma rota por listagem, como o F16: `GET /solicitacoes.csv`, `/clientes.csv`, `/contratos.csv`, `/projetos.csv`, `/recorrencias.csv` e `/auditoria.csv`, com os mesmos parâmetros, permissão e erros da lista (sem `pagina` e `tamanhoPagina`), mais `coluna` repetido (`?coluna=numero&coluna=titulo…`, enum por listagem no OpenAPI), que diz quais colunas e em que ordem. Sem `coluna`, as colunas padrão; a coluna que identifica a linha sai sempre; coluna desconhecida → `400` em `errors.coluna` com as aceitas (F19-102). Linhas lidas **numa consulta só**, a da lista sem paginação, com `LIMIT máximo + 1`: mais que o máximo → `422 exportacao-grande-demais` (tipo novo, contrato §13), sem arquivo (F19-103; F19-35 na tela); o arquivo sai do mesmo instantâneo do banco (F19-39). Escritor do F16 (`EscritorCsv`) movido para `Application/Common/Csv`, sem mudar o formato. Porque: o arquivo e a tela vêm da mesma consulta e do mesmo DTO, a permissão e o isolamento são os da lista sem depender do front, e o instantâneo é um só.
   - (b) CSV montado no front, paginando a lista de 200 em 200: rótulos iguais aos da tela por construção, mas 50 chamadas para 10.000 linhas, linhas que se repetem ou somem entre páginas se a lista muda no meio (contra o F19-39), e a regra contra fórmula no navegador, contra a convenção §3.
   - (c) Rota JSON sem paginação e CSV no front: uma chamada, mas a convenção §3 e o F16 ficam com dois jeitos de exportar.

5. **D5 — A frase da auditoria nasce na API** (F19-59, F19-63; convenção §3 nova, "Frase da trilha").
   - (a) **Recomendado.** `FraseAuditoria` na Application (pura, com os rótulos de status, tipo de contrato e motivo da triagem e o `1h30` das durações), e o `RegistroAuditoriaDto` ganha `frase` (aditivo). A tela passa a mostrar `r.frase`, e o `fraseAuditoria` do front sai. Num PR próprio (F19d), sem cenário, antes da tabela e do CSV: a prova é uma *fixture* de paridade (`tests/fixtures/frases-auditoria.json`, um caso por ação, com nomes de quem está e de quem saiu da equipe) que o Vitest confere contra a função de hoje e o xUnit contra a nova; só depois o front troca. Porque: o "O que" da tela e o do arquivo saem de um lugar só, e a próxima ação auditada ganha a frase num lugar só.
   - (b) Frase duplicada: a de hoje na tela e uma cópia na Application para o CSV, com a mesma *fixture* nos dois lados para sempre. Menos mudança agora, duas fontes para manter.
   - (c) CSV com o rótulo da ação e os campos crus, sem frase: contra o F19-63 ("O que" = a frase), o cenário teria de mudar.

6. **D6 — Evolução do consumo do contrato** (F19-73 a F19-80, F19-104; pergunta 5; convenção §1, "Consumo do contrato numa fórmula só").
   - (a) **Recomendado.** Rota nova `GET /contratos/{id}/evolucao?ate=yyyy-MM` (`contrato.ver`; padrão o mês corrente no fuso da empresa), com uma linha por mês do intervalo `[ate − 11, ate]` que cai na vigência (F19-76), cada uma igual ao `GET /contratos/{id}/consumo` daquele mês: as duas consultas agrupadas por mês que o relatório de horas já faz (apontamentos faturáveis e ajustes, F16 D2) e toda conta pelo `CalculoConsumo`. `404` como o contrato (F19-80); `ate` inválido → `400` em `errors.ate` (F19-104). Porque: a convenção §1 proíbe uma consulta por contrato e mês, e o teste compara rota com rota.
   - (b) Doze chamadas do front ao `/consumo`: sem rota nova, mas 24 consultas por página aberta, contra a convenção §1.
   - (c) `?meses=12` no próprio `/consumo`, devolvendo lista: uma rota a menos, com duas formas de resposta na mesma operação (o OpenAPI e o cliente gerado lidam mal, como no D1 do F16).

7. **D7 — CSP, acessibilidade e visual conferidos** (F19-81 a F19-86, F19-94; ADR 0019, itens 2, 4 e 6; convenção §6 nova, "Conferência no navegador").
   - (a) **Recomendado.** Quatro camadas:
     - **No build (todo PR, job Frontend; F19a):** o `conferir-csp.mjs` ganha os estilos do PrimeReact e do Chart.js na lista que já existe (texto aplicado, trecho no bundle, contagem de `createElement('style')`) e diz qual mudou (F19-81, F19-82).
     - **Na bancada (job E2E; F19a):** o projeto `bancada` do Playwright, sobre o `vite preview --mode bancada` com a CSP do `public/_headers` (lida do arquivo por um *plugin* do Vite, sem cópia), falha em qualquer `securitypolicyviolation` e em violação séria ou crítica do axe (`@axe-core/playwright`, WCAG 2 A e AA). É a medida da parada do D1 e fica para conferir estados que a fumaça não alcança.
     - **Na fumaça (job E2E, PR pronto e `main`; F19b):** o mesmo *plugin* passa a valer no `vite preview` da fumaça, para todo o app; a fumaça escuta `securitypolicyviolation` e passa o axe em cada tela e estado, com a mesma regra. Cada PR que troca uma tela a põe no passeio; o F19n fecha o passeio pelas seis listagens e pelos dois gráficos, com os menus abertos e os dois temas e três couros (F19-83, F19-94).
     - **Pelos tokens (Vitest; F19n):** para o F19-85, um teste lê `shared/tabela/passthrough.ts`, `shared/graficos/passthrough.ts` e `shared/graficos/cores.ts` e falha em cor ou medida fixa (`#…`, `rgb(`, `px` em `style`, valor arbitrário do Tailwind `-[…]`) e em classe de cor, fonte, borda ou raio que não seja dos tokens; confere também que o anel de foco é a classe de `shared/ui` (`ring-2 ring-acento` no `data-[focus-visible]`). Para o F19-86, `cores.ts` mapeia cada papel do gráfico (texto, eixo, grade, barra, âmbar, vermelho, traço de 80% e de 100%, destaque do mês que passou) para uma variável de `tokens.css`; o teste lê o `tokens.css`, resolve as seis combinações (`data-tema` claro e escuro × `data-couro` café, conhaque, bordô, com a herança dos seletores) e calcula o contraste WCAG 2 de cada papel contra o fundo do cartão (`--superficie`): texto ≥ 4,5:1; eixo, barras, traços e destaque ≥ 3:1; a grade só precisa vir dos tokens (não é marca). "Muda junto sem recarregar" é um teste de unidade do `Grafico` (troca de `data-tema` e `data-couro` relê as cores) e o passeio da fumaça trocando tema e couro. A comparação lado a lado nos dois temas e três couros fica como conferência manual do F19n.

     Porque: o hash certo no `_headers` não prova que nenhum estilo ficou de fora (só o navegador vê o `<style>` criado de verdade), e "parece igual" e "tem contraste" viram números conferidos pela CI em vez de olho.
   - (b) Só a conferência estática e a manual: o F19-83 dependeria de alguém abrir o console a cada atualização, e o F19-85 e o F19-86 de comparação a olho.
   - (c) Axe no Vitest (jsdom): rápido e em todo PR, mas sem contraste, sem CSP e sem `<canvas>`.

8. **D8 — Conferência de tamanho na CI** (F19-95 a F19-99; pergunta 9; convenção §4 nova, "Tamanho do app").
   - (a) **Recomendado.** Script próprio `apps/web/scripts/conferir-tamanho.mjs` (`pnpm tamanho:conferir`, F19b), depois do build no job Frontend e no `ci-local.sh`: lê o manifesto do Vite (`build.manifest`), mede em gzip o arquivo de entrada e os arquivos `tabela` e `graficos` (nomes fixos pelo agrupamento de pacotes do F19a), escreve os números no resumo do job e falha se a entrada passar do teto de `apps/web/tamanho.json` (`base`, `teto`, data e motivo). **Base**: a entrada medida na `main` logo antes do PR que traz a tabela e os gráficos, o F19a (o que põe o PrimeReact e o Chart.js no repositório e no agrupamento do build), registrada no F19a (critério 2 do D1) e gravada no `tamanho.json` pelo F19b, com `teto = base + 5,0 kB`; os 93,0 kB de 17/12 ficam como referência. Pelo grafo de importação do manifesto, falha também se a entrada, o portal, a área de operação ou as rotas Hoje e Tarefas alcançarem a tabela ou os gráficos (F19-96, F19-98), ou se uma listagem alcançar os gráficos (F19-97). Porque: um arquivo só, sem pacote, com a regra do Acordu (portal e operação) que um medidor genérico não conhece; e a base antes do F19a não conta como crescimento nada que o marco trouxe.
   - (b) Pacote de medição (`size-limit`): pronto, mas outra dependência, sem a conferência do grafo.
   - (c) Só medir e registrar: pergunta 9 (a).

9. **D9 — Desempenho das ordens novas** (F19-09, F19-36; convenção §6).
   - (a) **Recomendado.** Medir antes de indexar. No F19c, um `[FatoDeDesempenho]` semeia ~50 mil solicitações, ~200 mil apontamentos e o resto proporcional, mais outras empresas, e mede cada lista em cada ordem com e sem filtro (p95 < 800 ms); no F19f, a exportação de 10.000 linhas de cada listagem (< 10 s). Índice novo só para a ordem que passar, com o teste de plano do `EXPLAIN` dela no mesmo PR. Hoje a auditoria já tem `(tenant_id, ocorrido_em)` nos dois sentidos, e as outras ordenam poucas linhas por empresa (clientes, contratos, projetos, recorrências) ou já filtram pelos índices da fila.
   - (b) Índice para cada ordem nova já no F19c (`(tenant_id, nome)` em clientes e projetos, `(tenant_id, prazo)`…): custo de gravação e de migração sem medida que o justifique.

### 1.1 Perguntas da spec §4 e o que cada resposta move

As perguntas são de produto e ficam com o Daniel; as D seguem as recomendações. O que muda com cada alternativa:

1. **Lista inteira × página.** (a) Só a página: o F19c some, o `DataTable` ordena e filtra no navegador (sem `lazy`), e os F19-01, F19-06, F19-10 mudam. (b) Lista inteira no navegador: inviável com 50 mil solicitações (RNF-DES-01); não recomendo.
2. **Colunas ordenáveis e filtros.** (a) Toda coluna ordenável: o F19c cresce com uma ordem por coluna (status, responsável, tipo, estimativa, repete), com desempate e medida de cada uma. (b) Filtros novos: parâmetros novos nas listas, no F19c, e colunas novas no catálogo da §1.2.
3. **Colunas.** (a) Na conta: rota e tabela novas (`preferencias_colunas`, migration aditiva) e um PR a mais antes do F19h. (b) No endereço: parâmetro `colunas` em cada `validateSearch`, sem `localStorage`. (c) Sem guardar: o F19h perde o armazenamento e os F19-20, F19-23 a F19-25 mudam.
4. **Exportação.** (a) Só a página: as rotas `.csv` ganham `pagina`; o limite some (e o F19-103 sai). (b) Todas as colunas: o parâmetro `coluna` some (e o F19-102 sai). (c) Sem limite: o F19e escreve o arquivo em fluxo, sem `LIMIT`; o F19-35 e o F19-103 saem. (d) Registro na trilha: ação nova `exportacao.lista` (lista, filtros, linhas), RNF-AUD-01 e contrato §11a no F19e, frase no `FraseAuditoria`. (e) IP e Detalhes na auditoria: colunas a mais só no `/auditoria.csv`.
5. **Gráfico do contrato.** (a) Só trocar a régua: o F19l some e o F19m só troca a barra. (b) 6 meses: o intervalo do D6 vira `[ate − 5, ate]`. (c) Sem gráfico: F19l e F19m saem; o F19n confere só o Panorama.
6. **Panorama.** (a) Gráficos com dados novos: rota ou campos novos no `/dashboard`, um PR de API antes do F19k. (b) Gráfico no relatório de horas: um PR a mais, só front, depois do F19k.
7. **Auditoria.** Manter a lista de frases: o F19j vira só o botão de exportar; o D5 continua (o CSV precisa da frase).
8. **Celular.** Cartões empilhados: um modelo de linha a mais no invólucro da tabela e testes de largura em cada listagem.
9. **Tamanho.** (a) Só medir: o D8 não falha. (b) Teto também no total: segundo número no `tamanho.json`.
10. **Outras listas.** Incluir tarefas e triagem: dois PRs de front a mais depois do F19j, e `ordem` e `.csv` nas duas rotas no F19c e no F19f.

### 1.2 Decisões de implementação (sem portão)

- **Invólucro da tabela** (`shared/tabela`, F19a e F19g): `Tabela` recebe o catálogo de colunas da listagem, as linhas, a ordem e os filtros atuais (do endereço) e devolve eventos (`aoOrdenar`, `aoFiltrar`); por dentro, `DataTable` com `lazy`, `removableSort` (crescente → decrescente → padrão, F19-02), `sortField`/`sortOrder` controlados, sem paginador. Ordem padrão = sem coluna marcada (notas, premissa 3). Nome da tabela por `aria-label` (F19-89); total numa região `aria-live="polite"` fora da tabela ("N solicitações", F19-90). Filtro de coluna: botão do React Aria no cabeçalho com rótulo "Filtrar Prioridade" e, com filtro, ", filtrado: Alta" (F19-91), marca de filtro por ícone e texto (F19-11); abre um *popover* com o campo de hoje; Esc devolve o foco ao botão (F19-88). Uma linha "Filtros em colunas escondidas: Prioridade (Alta)" aparece acima da tabela quando a coluna filtrada não está à vista, por escolha ou por largura (F19-13). Recursos proibidos pelo ADR 0019, item 4, não são usados.
- **Ordem no endereço** (F19-04, F19-05, F19-07): parâmetro `ordem` em todas as listagens, com o mesmo tipo (`string`) em todas as rotas e a lista de valores conferida no `validateSearch` de cada uma (desconhecido some, não vai à API). É a emenda da convenção §4 (nome de parâmetro de busca) registrada neste PR. A fila perde o campo "Ordem" de cima: a ordem vai para o cabeçalho, e os endereços salvos continuam valendo.
- **Ordens da API** (F19c; convenção §3 nova, "Ordenação das listagens"). Mesmo nome do campo do DTO, `-` para decrescente, desempate pela ordem padrão e por fim o Id (F19-06), sem data no fim nos dois sentidos nas ordens novas; ordem desconhecida → `400` em `errors.ordem` com a lista aceita (F19-08):

  | Lista | Aceita | Padrão (sem `ordem`) |
  |---|---|---|
  | `GET /solicitacoes` | `abertaEm`, `numero`, `prioridade`, `prazoResolucao` (já aceitas; o desempate ganha o `numero` onde falta) | `-abertaEm` |
  | `GET /clientes` | `nome` | nome, Id |
  | `GET /contratos` | `clienteNome`, `inicio` | nome do cliente, início desc, Id |
  | `GET /projetos` | `nome`, `prazo` | nome, Id |
  | `GET /recorrencias` | `proximaData` | status, próxima data, Id |
  | `GET /auditoria` | `ocorridoEm` | `-ocorridoEm`, Id desc |

- **Catálogo de colunas** (front e API, ids iguais; nomes finais no contrato no F19e e no F19f). Coluna **fixa** não se esconde; a ordem é a de hoje. A última coluna dá os **cabeçalhos exatos do CSV** de cada coluna, na ordem em que saem (F19-28: cada coluna visível sai sempre nos mesmos campos, juntos; F19-32: marcas em texto, num campo próprio da coluna em que a tela as mostra). Onde a tela mostra "—", o campo sai vazio; datas `dd/mm/aaaa` e instantes `dd/mm/aaaa hh:mm` no fuso da empresa; tempos em minutos inteiros e `hh:mm` (convenção §3):

  | Listagem | Colunas (fixa em negrito) | Ordena | Filtra no cabeçalho | Cabeçalhos do CSV, por coluna |
  |---|---|---|---|---|
  | Fila | `numero` #, **`titulo` Solicitação**, `status`, `prioridade`, `responsavel` Responsável, `prazo`, `abertaEm` Aberta | #, Prioridade, Prazo, Aberta | Responsável (inclusive "Comigo" e "Sem responsável"), Prioridade, Prazo (situação do SLA) | `numero`: "#" · `titulo`: "Solicitação" (título), "Cliente", "Origem" (rótulo da origem) · `status`: "Status" · `prioridade`: "Prioridade" · `responsavel`: "Responsável" ("Sem responsável" como na tela) · `prazo`: "Prazo" (instante do prazo de solução), "Situação do prazo" (o texto da tela: "Em risco", "Violado", "Pausado", "Cumprido"…) · `abertaEm`: "Aberta" |
  | Clientes | **`nome` Nome**, `documento`, `responsavel` Responsável, `etiquetas` | Nome | Responsável, Etiquetas | `nome`: "Nome", "Razão social", "Inativo" (Sim/Não), "Exemplo" (Sim/Não) · `documento`: "Documento" (formatado como na tela) · `responsavel`: "Responsável" · `etiquetas`: "Etiquetas" (separadas por vírgula) |
  | Contratos | **`cliente` Cliente**, `tipo`, `vigencia` Vigência, `horas`, `situacao` Situação | Cliente, Vigência | Cliente | `cliente`: "Cliente" · `tipo`: "Tipo" · `vigencia`: "Início da vigência", "Fim da vigência" (vazio sem fim) · `horas`: "Horas (min)", "Horas (hh:mm)", "Horas por mês" (Sim no MENSAL_FIXO, Não nos outros; vazio sem franquia) · `situacao`: "Situação" |
  | Projetos | **`nome` Projeto**, `status`, `prazo`, `estimativa` | Projeto, Prazo | cliente (em Projeto) | `nome`: "Projeto", "Cliente" · `status`: "Status" · `prazo`: "Início", "Prazo", "Atrasado" (Sim/Não) · `estimativa`: "Estimativa (min)", "Estimativa (hh:mm)" |
  | Recorrências | **`titulo` Tarefa**, `periodicidade` Repete, `proximaData` Próxima, `responsavel` Responsável, `status` | Próxima | cliente (em Tarefa) | `titulo`: "Tarefa", "Alvo" (Cliente/Etiqueta), "Cliente" (na por cliente), "Etiqueta" (na por etiqueta), "Clientes no alvo" (na por etiqueta), "Alvo vazio" (Sim/Não, na por etiqueta não encerrada) · `periodicidade`: "Repete" · `proximaData`: "Próxima" · `responsavel`: "Responsável" · `status`: "Status" |
  | Auditoria | `ocorridoEm` Quando, `quem` Quem, **`oQue` O que**, `item` Item | Quando | Quando (de, até), Quem, O que (ação) | `ocorridoEm`: "Quando" · `quem`: "Quem" · `oQue`: "O que" (a frase, D5) · `item`: "Item" (tipo e número da solicitação, ou tipo e Id; notas, premissa 7) |

  Nenhum cabeçalho se repete dentro de uma listagem, com todas as colunas visíveis; um teste de unidade do catálogo (Application) confere, e o teste do F19-28 compara os cabeçalhos do arquivo com esta tabela. O `responsavel` das recorrências sai pelo nome (`Nomes.DeUsuariosAsync`), como a tela ("O de cada cliente" na por etiqueta, "Pessoa que saiu"). Rótulos do CSV (status, prioridade, tipo, situação, origem, periodicidade, situação do prazo) numa classe só da Application (`Common/Csv/Rotulos`), conferida contra os rótulos do front por uma *fixture* (`tests/fixtures/rotulos-listas.json`) lida pelo xUnit e pelo Vitest.
- **Rotas `.csv`** (F19e, F19f): mapeadas no grupo interno (`/solicitacoes.csv`, sem conflito com `/{id:guid}`), mesma política da lista; ordem das conferências: permissão (`403`) → parâmetros (`400`: filtros, `ordem`, `coluna`) → `404` onde a lista já o dá → leitura com `LIMIT máximo + 1` (`422`) → arquivo. `Content-Disposition` com `<listagem>-<data no fuso da empresa>.csv` (F19-33), `Cache-Control: no-store`, `text/csv; charset=utf-8`. Máximo por configuração (`Exportacao__MaximoLinhas`, padrão 10.000; só os testes mudam, notas, premissa 9). O `422` leva `limite` e `detail` "A lista passou de 10.000 linhas. Filtre para exportar." (F19-103). Contato do portal e sessão de link → `403` pela regra das rotas internas (F19-45). Empresa só leitura exporta (é leitura, ADR 0015, F19-38).
- **Exportar no front** (F19h; convenção §4, "Baixar arquivo gerado pela API"): botão "Exportar CSV" (não é `grava`) em cada listagem, que chama a rota `.csv` com os filtros, a ordem e as colunas visíveis do endereço e do navegador; nome montado no front pela mesma regra; `422` mostra o `detail`; erro de rede ou da API pelo `avisarErro`, sem arquivo (F19-37); sessão encerrada no meio vai ao login pelo cliente HTTP (F19-48).
- **Colunas escolhidas** (F19h): `shared/tabela/colunasEscolhidas.ts`, chave `acordu.colunas.<listagem>.<usuarioId>` com `{ versao, ocultas, mostradas }` (notas, premissa 6): id desconhecido é ignorado, coluna nova segue o padrão (F19-25); "Restaurar colunas" apaga a chave (F19-22). Menu "Colunas": *popover* do React Aria com um `Marcador` por coluna; a fixa aparece marcada e indisponível, com "sempre visível" no texto (F19-21). Em tela estreita, as secundárias somem como hoje, a menos que a pessoa as tenha mostrado; a tabela rola dentro da caixa (F19-26).
- **Painel, tempo real e só leitura** (F19i): o painel lateral continua um `<Outlet>` da rota da lista; a linha aberta leva `aria-current` pelo *passthrough* da linha (F19-51); o sinal de tempo real invalida a chave da lista, e ordem, filtros e página vêm do endereço, então não se perdem (F19-52).
- **Auditoria** (F19j): linha que se expande do `DataTable` para os Detalhes, aberta por um botão do React Aria na coluna O que, com `aria-expanded` e o foco de volta ao botão ao fechar (F19-61); "Histórico deste item" continua acima da tabela.
- **Gráficos** (F19a, F19k, F19m): `shared/graficos/Grafico` com `tipo` (barras horizontais ou verticais, empilhadas ou não), séries, rótulos, marcas (80% e 100%) e `aoEscolher(indice)`; cores só por `shared/graficos/cores.ts` (D7); a alternativa em texto é uma tabela visualmente discreta abaixo do gráfico (ou dentro de um "Ver os números" do React Aria), com os links (cliente, contrato, mês) e o "passou" em texto (F19-68, F19-77). O `<canvas>` tem `role="img"` e o nome do gráfico (F19-92). Panorama: mesmos números e ordem do `GET /dashboard`; sem dado, o texto de hoje no lugar do gráfico (F19-69); o comentário da decisão 6 do F6 no `TelaPanorama` passa a citar o ADR 0019. Contrato: componente `EvolucaoConsumo` num arquivo próprio, carregado com `lazy()`, para a ficha do cliente (que importa o `Regua`) não baixar os gráficos; chave `['contratos', id, 'evolucao', ate]`, invalidada pelos mesmos sinais do consumo (F19-79); escolher um mês navega para `?mes=` (F19-78).
- **Tamanho** (F19a e F19b): no F19a, o agrupamento de pacotes do build com nomes fixos (`tabela` para `primereact`, `graficos` para `chart.js`) e a medida da base na `main` antes do PR; no F19b, `tamanho.json` com essa base e `teto = base + 5,0 kB`, e o `conferir-tamanho.mjs` (D8).
- **Lint** (F19b): `no-restricted-imports` para `primereact/resources/**`, para `primereact/*` e `chart.js` fora de `shared/tabela`, `shared/graficos` e `src/bancada`, e para os dois invólucros em `portal/`, `routes/portal` e `src/areaOperacao` (ADR 0019, itens 2 e 3).
- **Ajuda, capturas e Novidades**: cada PR que troca uma tela atualiza a seção dela em `features/ajuda/conteudo.ts` (convenção §4) e pede a captura nova ao bot (`.github/ajuda-request`); o F19n fecha o F19-100 conferindo todas e escreve a nota de Novidades da equipe (F19-101).

### 1.3 Riscos

- **R1 — O PrimeReact não fecha na CSP, pesa demais ou não poupa código.** É o que o D1 prova antes de tudo, inclusive contra o esboço do plano B (critério 6); o plano B está no ADR 0019.
- **R2 — Clique e teclado no cabeçalho.** O botão de filtro do React Aria dentro do `<th>` ordenável pode disparar a ordenação ou ser lido como elemento interativo aninhado. Prova no F19a (critério 5) e teste de unidade no F19g.
- **R3 — Atualização do PrimeReact muda um `<style>`.** A versão fica presa; a CI falha e diz qual estilo mudou (F19-82); o PR de atualização recalcula.
- **R4 — Fumaça com a CSP de produção revela violação antiga.** Corrigida no F19b e registrada (notas, premissa 12).
- **R5 — Frase da auditoria diferente na API.** A *fixture* de paridade do F19d prova antes de a tela trocar.
- **R6 — Ordem nova lenta numa empresa grande.** D9: medição no F19c; índice só com medida.
- **R7 — Canvas e leitor de tela.** A alternativa em texto é montada pelo invólucro do mesmo dado do gráfico; a conferência manual com NVDA e VoiceOver das tabelas e dos gráficos fica no F19n.
- **R8 — Um par de tokens sem contraste para o gráfico.** O teste do F19-86 pode mostrar que um token de hoje (ex.: `--ambar` sobre `--superficie` no tema claro) não chega a 3:1. Saída no F19n: o gráfico usa outro token já existente para aquele papel (ex.: `--ambar-texto`); token novo ou mudança de token é emenda à convenção do Tema, registrada no PR.

## 2. Impacto nos documentos

Cada documento muda no PR que muda o comportamento; neste PR entram o ADR 0019 (Proposto) e as convenções novas.

- **ERS:** RF-LIS-01 a RF-LIS-04, RF-DAS-06, RF-CTR-08, RNF-ACE-01, RNF-SEG-12 e RNF-DES-04 já entraram com a spec. Nada mais, a não ser que o G2 escolha outra alternativa (RF muda no mesmo PR).
- **Contrato da API e OpenAPI:** §1, Ordenação: quais listas aceitam `ordem` e a regra de desempate (F19c); §4.1, §5, §8.2, §10 e §11a, os valores de `ordem` (F19c) e as rotas `.csv` com `coluna` e os cabeçalhos do arquivo (F19e: fila, clientes, contratos; F19f: projetos, recorrências, auditoria); §11a, o campo `frase` (F19d) e o que o CSV da auditoria não leva (F19f); §5, `GET /contratos/{id}/evolucao` (F19l); §13 e §14, o tipo `exportacao-grande-demais` (`422`) (F19e). `openapi/interno.json` e os tipos do SPA regerados no F19c, F19d, F19e, F19f e F19l. `portal.json` e `operacao.json`: sem mudança.
- **Modelo de domínio:** nenhum.
- **Read side:** §6c nova, "Listagens: ordem e exportação" (ordens, desempate, `LIMIT máximo + 1`, o CSV da mesma consulta; F19c, F19e); §3, a evolução do consumo com as somas agrupadas por mês e o `CalculoConsumo` (F19l); §9, as medições do D9 (F19c, F19f) e o índice, se algum entrar; §11, bordas (empate entre páginas, sem data no fim, mês fora da vigência na evolução).
- **Segurança:** §9, a política com os hashes novos (F19a) e a conferência no navegador (bancada no F19a, fumaça no F19b); §3.1, exportação com a permissão da lista, sem permissão nova (F19e); §6, o CSV das listas com documento e contato do cliente, sem registro na trilha (pergunta 4) e com `no-store` (F19e).
- **Deploy e CI:** §3, job E2E com o projeto `bancada` (CSP de produção e axe; F19a); job Frontend com `tamanho:conferir` depois do `csp:conferir`, e job E2E com a CSP de produção no `vite preview` da fumaça e o axe (F19b); §3.1, o `ci-local.sh` roda o `tamanho:conferir` junto com o `csp:conferir` (F19b). Nenhuma variável nova no `deploy.yml`.
- **Setup da infra:** nenhum.
- **Estrutura do repositório:** `shared/tabela`, `shared/graficos`, `src/bancada` e `bancada.html` (F19a); `apps/web/tamanho.json` e `scripts/conferir-tamanho.mjs` (F19b); `tests/fixtures/` (F19d); `Application/Common/Csv` (F19e).
- **Convenções** (registradas neste PR; o código vem nos PRs):
  - §4, "Stack do front": o PrimeReact nos limites do ADR 0019 (Proposto até o F19a);
  - §4, nome de parâmetro de busca: parâmetro comum às listagens (`ordem`, `pagina`) com o mesmo tipo em todas as rotas, validado por rota (F19g);
  - §4 novos: "Tabela de listagem" (invólucro, ordem no endereço, filtro no cabeçalho, colunas no navegador; F19g e F19h), "Gráficos" (invólucro, alternativa em texto, cores dos tokens por `cores.ts`; F19a), "Tamanho do app" (teto em `tamanho.json`; F19b);
  - §3: "Ordenação das listagens" (F19c), "Exportação CSV" estendida às listagens (`coluna`, cabeçalhos por coluna sem repetir, limite, `422`; F19e), "Frase da trilha" (F19d);
  - §6: "Conferência no navegador" (CSP e axe na bancada, F19a, e na fumaça, F19b).
- **Fluxo BPMN:** nenhum (só leitura; nenhum passo, papel ou status muda).
- **ADRs:** 0019 novo (Proposto; Aceito no F19a, que também atualiza a lista de ADRs do `README.md` e do `CLAUDE.md`). Conferência com os aceitos (nenhuma D contradiz):
  - 0001: CQRS-lite sem MediatR; SQL só pelo `ConsultaSql` ou EF na Infrastructure (D4, D6); o 0001 não trata do front;
  - 0002: rotas novas só da equipe, contato e link com `403` (F19-45), DTOs do portal intocados, portal sem invólucros (lint);
  - 0004: minutos inteiros na API e no CSV, `hh:mm` só na apresentação; evolução calculada pelo `CalculoConsumo` (D6);
  - 0008: a trilha não muda; o CSV da auditoria não leva IP nem `dados` (F19-63); `frase` é derivada, não gravada;
  - 0009: tempo real só invalida as chaves; ordem, filtros e colunas vêm do endereço e do navegador (F19-52, F19-79);
  - 0010: nenhum SDK de provedor; configuração nova só por variável (`Exportacao__MaximoLinhas`, com padrão);
  - 0015: exportar é leitura e funciona na empresa só leitura (F19-38);
  - 0017: nome dos arquivos, cabeçalhos do CSV e textos novos sem o nome do fornecedor (F19-33); "Acordu" na frase "entrou no Acordu" é o produto, como hoje.
- **`CLAUDE.md`:** tabela "Onde está cada decisão" (ADRs 0001–0019) e o resumo de engenharia (PrimeReact sem estilo nas tabelas e gráficos, ADR 0019), no F19a.
- **Manual e ajuda:** seções das seis listagens, do Panorama e do contrato, cada uma no PR da tela; conferência de todas e Novidades no F19n.
- **`README.md`, `docs/specs/README.md` e `docs/estado.md`:** marco em andamento, coluna Design e estado (orquestrador); lista de ADRs do `README.md` no F19a.

## 3. Divisão em PRs

Cada PR contra a `main`, sem empilhar, com testes e CI verde. **A cadeia é em série:** um PR por vez, na ordem da tabela, cada um com a branch criada da `main` depois do merge do anterior (G3). Cada cenário está em um PR só.

| PR | Entrega | Camadas | Cenários |
|---|---|---|---|
| F19a | Prova (D1): PrimeReact e Chart.js com versão presa, invólucros `Tabela` e `Grafico` com *passthrough* dos tokens, agrupamento `tabela`/`graficos` no build, bancada com o projeto `bancada` do Playwright (CSP de produção e axe), hashes novos no `_headers` e no `conferir-csp.mjs`, medidas de parada e comparação com o esboço do plano B (critério 6). **Para se a prova falhar.** ADR 0019 Aceito | web, CI; segurança §9, deploy-ci §3, estrutura, `CLAUDE.md`, `README.md` | F19-81, F19-82, F19-84 |
| F19b | Cercas (D7, D8): `vite preview` da fumaça com a CSP de produção, violação e axe na fumaça; `conferir-tamanho.mjs` e `tamanho.json` (base do F19a); lint da fronteira; violação antiga que aparecer, corrigida | web, CI; segurança §9, deploy-ci §3 e §3.1, estrutura | F19-95, F19-99 |
| F19c | API: `ordem` em clientes, contratos, projetos, recorrências e auditoria; desempate da fila; `400` em `errors.ordem`; medição do D9 | Application, Infrastructure, Api; contrato §1 e listas, OpenAPI, read side §6c e §9 | F19-06, F19-08, F19-09, F19-44 |
| F19d | API e web: `FraseAuditoria` na Application, `frase` no `RegistroAuditoriaDto`, a tela da auditoria passa a mostrá-la (D5) | Application, Infrastructure, Api, web; contrato §11a, OpenAPI | nenhum (refatoração do D5; prova pela *fixture* de paridade) |
| F19e | API: escritor CSV comum, catálogo de colunas com os cabeçalhos, `coluna` e `400`, limite e `422`; `/solicitacoes.csv`, `/clientes.csv`, `/contratos.csv` | Application, Api; contrato §1, §4.1, §5, §7, §13, §14, OpenAPI, read side §6c, segurança §3.1 e §6, estrutura | F19-29, F19-30, F19-31, F19-34, F19-38, F19-39, F19-47, F19-102, F19-103 |
| F19f | API: `/projetos.csv`, `/recorrencias.csv`, `/auditoria.csv` (sem IP nem `dados`); as seis rotas contra a lista JSON, permissão, isolamento e portal; medição da exportação (D9) | Application, Api; contrato §8.2, §10, §11a, OpenAPI, read side §9 | F19-27, F19-28, F19-32, F19-36, F19-41, F19-42, F19-43, F19-45, F19-63, F19-64 |
| F19g | Web: `Tabela` completa (cabeçalho ordenável, filtro no cabeçalho, filtros em colunas escondidas, total anunciado, teclado) em **projetos** e **contratos** | web; convenções (já registradas), ajuda | F19-01, F19-02, F19-03, F19-04, F19-07, F19-10, F19-11, F19-13, F19-14, F19-15, F19-56, F19-57, F19-87, F19-88, F19-90, F19-91 |
| F19h | Web: **clientes** e **recorrências** na `Tabela`; "Colunas" e "Restaurar colunas"; "Exportar CSV" nas quatro listagens trocadas | web; ajuda | F19-18, F19-19, F19-20, F19-21, F19-22, F19-23, F19-24, F19-25, F19-26, F19-33, F19-35, F19-37, F19-48, F19-54, F19-55, F19-58 |
| F19i | Web: **fila** na `Tabela` (painel lateral, tempo real, Prazo, endereços salvos), com colunas e exportação | web; ajuda | F19-05, F19-12, F19-16, F19-17, F19-49, F19-50, F19-51, F19-52, F19-53 |
| F19j | Web: **auditoria** em tabela (Quando, Quem, O que, Item, Detalhes na linha), com colunas e exportação | web; ajuda | F19-40, F19-46, F19-59, F19-60, F19-61, F19-62 |
| F19k | Web: **Panorama** em gráficos (horas e contratos), com alternativa em texto | web; ajuda | F19-65, F19-66, F19-67, F19-68, F19-69, F19-70, F19-71, F19-72 |
| F19l | API: `GET /contratos/{id}/evolucao` (D6) | Application, Infrastructure, Api; contrato §5, OpenAPI, read side §3 e §11 | F19-76, F19-80, F19-104 |
| F19m | Web: **evolução do consumo** na página do contrato | web; ajuda | F19-73, F19-74, F19-75, F19-77, F19-78, F19-79 |
| F19n | Conferências do conjunto: passeio completo da fumaça (seis listagens e dois gráficos, menus, temas e couros) com CSP e axe; conferência pelos tokens e contraste calculado (D7); grafo de tamanho com tudo no lugar; leitor de tela; ajuda conferida e Novidades. Não troca tela | web, CI; ajuda | F19-83, F19-85, F19-86, F19-89, F19-92, F19-93, F19-94, F19-96, F19-97, F19-98, F19-100, F19-101 |

Notas da divisão:

- **Prova antes das cercas.** O F19a só prova e para se falhar; o F19b só investe nas cercas depois de a prova passar. Os F19-81, F19-82 e F19-84 ficam no F19a porque os hashes e o `conferir-csp.mjs` entram com a prova (a bancada não abre sem eles) e nenhuma folha de tema é importada desde o primeiro invólucro; o lint que guarda isso vem no F19b. O F19-95 e o F19-99 ficam no F19b: o teto passa a valer ali, com a base medida antes do F19a, e a CI o confere em todo PR seguinte.
- **Cenários de "todas as listagens trocadas"** ficam no PR que traz o mecanismo (ordem e filtro no F19g, colunas e exportação no F19h, API de ordem no F19c, API de exportação no F19e e no F19f), com um teste parametrizado pela lista de listagens trocadas (`LISTAGENS_TROCADAS` no front, `[Theory]` com as rotas na API). Cada PR seguinte acrescenta a sua listagem ao parâmetro; o revisor confere. Os que dependem de uma listagem específica (endereços salvos da fila, F19-05, F19-12, F19-17; cliente sem `cliente.ver` nas quatro listas, F19-16) fecham no PR dela.
- **F19-102 e F19-103 no F19e**: as recusas nascem com o mecanismo (catálogo e `coluna`, `LIMIT máximo + 1`), testadas nas três rotas do PR; o F19f acrescenta as outras três ao `[Theory]`. O F19-35 (a mesma recusa vista na tela) fica no F19h.
- **Cenários que olham o conjunto** fecham no F19n, PR próprio depois da última tela: F19-83, F19-94 (CSP e axe em todas as telas), F19-85 e F19-86 (tokens e contraste das tabelas e dos gráficos; a bancada do F19a mostra o invólucro com dado fixo, mas o cenário fala das listagens e dos gráficos em uso), F19-89, F19-92 e F19-93 (leitor de tela e teclado nas seis tabelas e nos dois gráficos), F19-96 a F19-98 (tamanho com tabela e gráficos em uso), F19-100 e F19-101 (ajuda de todas as telas e Novidades). As cercas ficam ligadas desde o F19b (a bancada desde o F19a), e cada PR de tela as mantém verdes e põe a sua tela no passeio.
- **F19d sem cenário**, como o F16c: a prova é a *fixture* de paridade (Vitest contra a função de hoje, xUnit contra a nova) e a suíte da auditoria passando sem mudar teste existente além da troca de `fraseAuditoria(r, nomes)` por `r.frase`. A descrição do PR diz "sem cenário: refatoração do D5".
- **F19-27 e F19-28 no F19f**: o teste compara, para cada uma das seis listagens, o CSV com as páginas da lista JSON nos mesmos filtros e ordem, e os cabeçalhos com o catálogo da §1.2. A parte do front (mandar os mesmos parâmetros e as colunas visíveis) tem teste de unidade no F19h, sem cenário próprio.
- **F19-76, F19-80 e F19-104 no F19l**: a regra dos meses da vigência, o `404` e o `400` do mês são da rota; o F19m só desenha o que ela devolve.

Dependências reais: F19a não depende de nada; F19b do F19a (bancada, *plugin* da CSP e a base medida); F19c, F19d e F19l não dependem de nada; F19e do F19c (a ordem vai ao arquivo); F19f do F19d (frase) e do F19e; F19g do F19b e do F19c; F19h do F19f e do F19g; F19i e F19j do F19h; F19k do F19b; F19m do F19k (invólucro de gráfico já usado) e do F19l; F19n do F19i, do F19j e do F19m. A série a → n respeita todas.

Conferências manuais:

- **F19a:** abrir a bancada com a CSP de produção no Chrome, no Firefox e no Safari (console sem violação), e anotar no registro as medidas e a comparação do critério 6; se a prova falhar, parar.
- **F19c:** rodar a categoria `Desempenho` das ordens e anotar o p95 de cada lista e ordem (F19-09).
- **F19f:** rodar a categoria `Desempenho` da exportação (D9) e anotar o tempo de 10.000 linhas de cada listagem (F19-36); abrir um CSV de cada listagem no Excel em português e no LibreOffice (acentos, colunas, cabeçalhos, apóstrofo, marcas em texto).
- **F19n:** comparar lado a lado tabelas trocadas e não trocadas (tarefas, triagem) e os gráficos nos dois temas e três couros, como complemento ao teste dos tokens (F19-85, F19-86); NVDA no Firefox e VoiceOver no Safari nas seis listagens e nos dois gráficos (F19-89, F19-92); depois do deploy do marco, abrir cada listagem e cada gráfico no ambiente publicado e conferir o console (F19-83), anotando na coluna Teste.

## 4. Registro

Uma linha por PR: o que entrou e as decisões não óbvias que surgiram na implementação.

- 17/12 — rascunho (arquiteto): D1 a D9, ADR 0019 Proposto, convenções novas, divisão em doze PRs.
- 17/12 — devolução do plano (arquiteto; itens 1, 3, 4, 5 e 7 aprovados pelo Daniel): cabeçalhos exatos do CSV por coluna no catálogo (§1.2); F19-102 e F19-103 no PR das três primeiras rotas `.csv` (F19e) e F19-104 no da rota da evolução (F19l); F19-85 e F19-86 no PR final, conferidos pelos tokens e pelo contraste calculado (D7, R8); F19a dividido em prova (F19a) e cercas (F19b), e as conferências do conjunto num PR final (F19n), série reletrada de a a n (catorze PRs); base do tamanho medida na `main` logo antes do F19a (D8); D2 com a comparação com o plano B e D1 com o critério 6 (código poupado), para o G2.

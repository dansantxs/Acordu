# F19 — notas do analista (etapa 2, 17/12/2026)

Premissas e o que foi conferido para escrever a spec. Não é decisão: o que é do Daniel está na seção 4 da spec; o como é do arquiteto.

## Fontes

- Issue #185: não li pelo `gh` (subagente não usa o `gh`, processo §2); usei o resumo do handoff do orquestrador (decisão de 13/11: DataTable nas seis listagens com ordenação, filtro por coluna, colunas e exportação; Chart no Panorama e no consumo do contrato; unstyled com passthrough para os tokens; ADR novo emendando o F1; CSP; bundle; acessibilidade).
- Código lido: `FilaSolicitacoes.tsx`, `ListaClientes.tsx`, `TelaContratos.tsx`, `TelaProjetos.tsx`, `TelaRecorrencias.tsx`, `SecaoAuditoria.tsx`, `TelaPanorama.tsx`, `PaginaContrato.tsx` (régua e consumo do mês), `shared/ui/Paginacao.tsx`, `scripts/conferir-csp.mjs`, `public/_headers`.
- Backend: ordem padrão de cada lista em `Persistence/Consultas/Consultas*.cs`; só o `GET /solicitacoes` aceita `ordem` hoje (`abertaEm`, `numero`, `prioridade`, `prazoResolucao`; desconhecida → `400` em `errors.ordem`).

## Premissas

1. Todas as listas são paginadas no servidor (50 por página, contrato §1, máx. 200). Por isso a pergunta 1 (lista inteira × página) é a principal: o DataTable ordena e filtra no navegador por padrão.
2. "Filtro por coluna" foi lido como levar os filtros que já existem para o cabeçalho da coluna correspondente, não criar filtros novos (pergunta 2). Os filtros sem coluna ficam acima da tabela.
3. Colunas padrão = as de hoje. A coluna que identifica a linha não se esconde (premissa minha, para a lista nunca ficar sem link para o item; cabe ao G2 discordar).
4. Exportação: formato igual ao CSV do F16 (RF-REL-02), para a pessoa ter um só tipo de arquivo. O CSV do relatório de horas continua com a rota dele; nada muda no F16. O limite (10.000 linhas, 10 s) é recomendação minha, sem medição: o arquiteto pode propor outro número com medida.
5. Sem registro de exportação na trilha (como o F16); está como opção (d) da pergunta 4 por causa da LGPD (lista de clientes com documento).
6. "Chart no consumo do contrato": a página mostra um mês por vez; trocar a régua por um gráfico com os mesmos números não acrescenta nada, então recomendei a evolução de 12 meses (pergunta 5). É a maior interpretação da spec: se o Daniel quis só a troca, valem a opção (a) e os F19-73 a F19-79 encolhem.
7. Panorama: a decisão 6 do F6 desenhou as barras à mão "sem biblioteca de gráficos"; o F19 reverte isso para as barras de horas e de contratos (pergunta 6). O texto da decisão não foi achado nos docs vivos (só citado no comentário do `TelaPanorama.tsx`).
8. Auditoria hoje é lista de frases (`<ol>`), não tabela; virar tabela é a pergunta 7.
9. Medida de base do bundle (17/12/2026, `pnpm build` na branch `docs/F19-spec`, igual à `main`): entrada `index-*.js` 302,09 kB (92,99 kB gzip); CSS 46,26 kB (9,41 kB gzip); 204 arquivos JS, ~447 kB gzip somados. `pnpm csp:conferir` ok (1 script e 2 estilos com hash). O teto de +5 kB é recomendação (pergunta 9).
10. A ERS não tinha requisito de acessibilidade nem de tamanho do app nem de CSP como requisito: entraram RNF-ACE-01, RNF-DES-04 e RNF-SEG-12 (este formaliza o que o F8d já faz). RF-CTR-08 é o próximo livre (não há 08 a 10).
11. Portal e área de operação fora; F19-98 exige que eles não baixem nada da tabela nem dos gráficos.
12. Os cenários de verificação manual (leitor de tela, CSP no navegador, visual) ficam com "—" na coluna Teste; o testador diz como e quando foram conferidos.

## Ajustes da revisão do plano (17/12/2026, aprovados pelo Daniel: itens 1, 3, 4 e 7)

- **1, CSV com campos por coluna.** F19-28 reescrito: cada coluna visível vira um ou mais campos fixos, juntos e na ordem da tela, com cabeçalho próprio derivado do rótulo e sem cabeçalho repetido (bate com o catálogo da §1.2 do design). F19-32 passa a dizer que a marca sai num campo próprio da coluna em que a tela a mostra. Os cabeçalhos exatos de cada campo ficam para o catálogo do design.
- **3, recusas da API.** Novos F19-102 (coluna desconhecida → `400` em `errors.coluna`, sem arquivo) e F19-103 (acima do limite → `422` com limite e mensagem, sem arquivo) na seção de exportação, no F19d; F19-104 (mês inválido na evolução → `400` em `errors`, sem número) na seção da evolução, no F19k. O F19-35 continua o caso da tela. O arquiteto confere os PRs.
- **4, cenários conferíveis.** F19-85: estilos só dos tokens, mesmo anel de foco, nada fixo fora dos tokens; passou a citar os gráficos também, mas a seção põe o F19-85 no F19i, antes de haver gráfico em tela (F19j, F19l): o arquiteto decide se a parte dos gráficos vai para o F19l ou se a bancada do F19a já serve. F19-86: cores do gráfico vindas dos tokens do tema e do couro, contraste ≥ 4,5:1 (texto) e ≥ 3:1 (marcas, eixos, barras) em cada uma das seis combinações, conferido pelos tokens. F19-09 e F19-36: o resultado é a medida registrada com a massa descrita.
- **7, base do tamanho.** F19-95, pergunta 9 e RNF-DES-04 (ERS) passam a usar a base medida na `main` logo antes do PR que traz a tabela e os gráficos; 93,0 kB de 17/12 fica como referência (premissa 9). Coerente com o `tamanho.json` do design.
- Total de cenários: 104.

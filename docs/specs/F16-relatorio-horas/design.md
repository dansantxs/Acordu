# Design — F16: relatório de horas por pessoa, cliente e contrato

Spec: [spec.md](spec.md). Processo: skill `fabrica:processo` §3.3 (plugin `fabrica`) e `docs/processo.md`. ADRs: 0001, 0002, 0004, 0015, 0017. Sem ADR novo: as duas decisões que valem além do marco viram convenção (D2 e D5, convenções §1 e §3).

| | |
|---|---|
| **Status** | Rascunho |
| **Data** | 07/12/2026 |
| **Issue** | #209 |

Os comportamentos estão nos cenários; aqui fica o **como**. Enquanto o G2 não decide as perguntas da spec §4, valem as recomendações; a §1.1 diz o que muda com cada resposta. O relatório só lê: nenhuma entidade nova, nenhum evento, nenhuma gravação.

## 1. Decisões

Proposto. O G2 (merge do PR de spec e design) registra a escolha de cada D; "seguindo as recomendações" vale para todas.

1. **D1 — Rotas, parâmetros e resposta** (F16-01 a F16-11, F16-43, F16-51).
   - (a) **Recomendado.** Duas rotas da equipe, com os mesmos parâmetros e a mesma leitura na Application (`LeituraRelatorioHoras`):
     - `GET /api/v1/relatorios/horas` → `200` JSON;
     - `GET /api/v1/relatorios/horas.csv` → `200 text/csv; charset=utf-8` (D5).

     Parâmetros: `de`, `ate` (datas civis `yyyy-MM-dd`; padrão o mês corrente no fuso da empresa, como o `GET /dashboard`), `agrupamento` (`PESSOA`, `CLIENTE` ou `CONTRATO`; padrão `PESSOA`), `clienteId`, `etiqueta`, `responsavelId`. Sem paginação: uma linha por pessoa, cliente ou contrato com apontamento no período, um número pequeno (o total geral precisa da lista inteira).

     Resposta (os nomes finais entram no contrato §11g e no OpenAPI no F16a; os campos da comparação no F16c):
     ```json
     { "de": "2026-10-01", "ate": "2026-10-31", "agrupamento": "CONTRATO",
       "total": { "totalMinutos": 9120, "faturavelMinutos": 7780, "naoFaturavelMinutos": 1340 },
       "comparacaoVisivel": true,
       "linhas": [
         { "pessoa": null,
           "cliente": { "id": "c1a...", "nome": "Padaria Bom Grão" },
           "contrato": { "id": "k9...", "tipo": "MENSAL_FIXO", "inicio": "2026-01-01" },
           "totalMinutos": 1215, "faturavelMinutos": 1035, "naoFaturavelMinutos": 180,
           "passou": true,
           "comparacoes": [ { "referencia": "MES", "mes": "2026-10", "ate": null,
                              "contratadoMinutos": 1200, "consumidoMinutos": 1260, "saldoMinutos": -60,
                              "percentual": 105, "passou": true } ] } ] }
     ```
     - `pessoa`, `cliente` e `contrato` dizem a linha conforme o agrupamento; `cliente: null` é "Sem cliente" (F16-15, F16-17), `contrato: null` com cliente é "Sem contrato" daquele cliente (F16-17). O rótulo é do front e do CSV.
     - `comparacoes` e `passou` só no agrupamento por contrato, só com `contrato.ver` e só em contrato com franquia ou saldo; senão nulos (F16-26, F16-28). `comparacaoVisivel` diz à tela se a pessoa tem `contrato.ver`, para não confundir "sem comparação" com "sem permissão".
     - `referencia`: `MES` (MENSAL_FIXO, uma por mês, D4) ou `ACUMULADO` (BANCO_HORAS, uma só, com `ate` = o corte do D3).

     Por quê: o mesmo padrão do Panorama (`de`/`ate`, mês corrente, 366 dias, `errors.ate`); a rota `.csv` separada é um link simples para quem chama a API direto e deixa o OpenAPI descrever cada resposta (como o `.ics` da agenda, contrato §11d).
   - (b) Uma rota só, com `Accept: text/csv` escolhendo o formato: menos uma rota, mas o OpenAPI e o cliente gerado lidam mal com duas respostas na mesma operação, e o download pelo navegador precisa mandar o cabeçalho.
   - (c) Três rotas, uma por agrupamento (`/relatorios/horas/pessoas`…): DTOs mais estreitos, com o triplo de rotas para a mesma leitura e os mesmos filtros.

2. **D2 — Como sai a comparação com o contrato** (F16-19 a F16-27; read side §3). Convenção nova (convenções §1, "Consumo do contrato numa fórmula só").
   - (a) **Recomendado.** **Fórmula única e SQL agrupado.** As contas do read side §3 (saldo, percentual, contratado de cada tipo) saem das funções privadas do `ConsultasContrato` (`Mensal`, `BancoDeHoras`, `Percentual`) para uma função pura da Application, `Contratos/CalculoConsumo`, usada pelo `GET /contratos/{id}/consumo`, pelo Panorama e pelo relatório. O relatório lê as somas com **duas consultas** pelo `ConsultaSql`, só para os contratos que aparecem nas linhas (`contrato_id = ANY(...)`, índice `(tenant_id, contrato_id, data)` do read side §3.5):
     - apontamentos faturáveis por `(contrato_id, mês)` nos meses comparados e, no BANCO_HORAS, o acumulado até o corte;
     - ajustes por `(contrato_id, mês)` e acumulados até o corte (índice `(tenant_id, contrato_id, data)` de `ajustes_saldo`).

     Por quê: os números são "iguais aos do consumo do contrato" por construção, porque a conta é a mesma função, e o teste do F16-19 e do F16-23 compara as duas rotas; e o custo é de duas consultas, não de uma por contrato e mês (até 13 meses × N contratos, contra o F16-59).
   - (b) Chamar o `IConsultasContrato.ConsumoAsync` para cada contrato e cada mês: igual por construção, sem refatorar, mas com 2 consultas por contrato e mês (50 contratos × 13 meses = 1.300 consultas), o que estoura os 800 ms do F16-59. O Panorama já faz isso para o mês corrente, e o read side §6 o marca como candidato a SQL único.
   - (c) Uma consulta SQL que já calcula saldo e percentual: menos código C#, com a fórmula duplicada em SQL (dois lugares para mudar e dois arredondamentos).

3. **D3 — Até quando vai o saldo do banco de horas** (F16-23 a F16-25; read side §3.2).
   - (a) **Recomendado.** Corte = o menor entre o `ate` do relatório e hoje, no fuso da empresa: saldo = franquia + ajustes com data ≤ corte − faturáveis do início do contrato até o corte. É o texto do F16-23 ("até o fim do período, ou até hoje se o período vai além") e do read side §3.2 ("até o fim do período consultado"). Quando o `ate` é o último dia de um mês, ou alcança hoje, o número é o mesmo do `GET /contratos/{id}/consumo` daquele mês, que corta no fim do mês; é com esse período que o teste do F16-23 compara as rotas. O `ate` da comparação vai na resposta, e a tela e o CSV dizem "saldo até 20/10".
   - (b) Corte no fim do mês do `ate` (ou hoje): igual à rota do contrato em qualquer período, mas conta dias depois do fim do relatório (relatório até 20/10 mostraria o saldo de 31/10).
   - Nota para o G2: o "iguais aos do `GET /contratos/{id}/consumo`" do F16-23 vale literalmente no (b) e, no (a), com o período que termina no fim do mês. Se o Daniel preferir o (b), o "até o fim do período" do cenário muda (volta ao analista).

4. **D4 — Período com mais de um mês** (F16-21, F16-22, F16-44; pergunta 4).
   - (a) **Recomendado.** A linha do contrato MENSAL_FIXO traz uma comparação por mês civil que o período toca **e** que cai na vigência do contrato (sem o mês antes do início nem depois do fim), cada uma igual ao consumo daquele mês inteiro; `passou` da linha = algum mês passou. Na tela, uma comparação aparece na própria linha; com mais de uma, a linha mostra "passou em out/26" (ou "dentro da franquia") e, abaixo, uma sublinha por mês com contratado, consumido, saldo e percentual, sem horas. O CSV repete exatamente isso (D5): a linha do contrato e as sublinhas dos meses, com as colunas de horas vazias nas sublinhas, de modo que somar a coluna de minutos da planilha continua dando o total (F16-43, F16-44). BANCO_HORAS tem sempre uma comparação só (acumulada), na própria linha.
   - (b) Só o pior mês na linha, com a lista dos meses que passaram: uma linha por contrato também no CSV, mas a tela e o arquivo escondem os outros meses, contra o "a comparação de cada mês" do F16-21.
   - (c) No CSV, uma linha por contrato e mês, com as horas do mês: a planilha fica tabular, mas as horas viram as do mês (não as do período) e a linha de total deixa de ser a soma das linhas, contra o F16-43.

5. **D5 — Exportação CSV** (F16-43 a F16-51; pergunta 5). Convenção nova (convenções §3, "Exportação CSV").
   - (a) **Recomendado.** **Gerado na API**, de um escritor próprio pequeno (`Application/Relatorios/EscritorCsv`, puro, sem pacote), sobre o mesmo DTO da tela, então linhas, ordem, total e comparação são os mesmos por construção:
     - **arquivo:** UTF-8 com BOM, separador `;`, quebra de linha `\r\n`, cabeçalho em português, uma linha por linha da tela (com as sublinhas do D4), a linha "Total" no fim;
     - **campos:** campo com `;`, aspas, `\r` ou `\n` vai entre aspas, com as aspas duplicadas (RFC 4180; F16-49). Todo campo de **texto** (nome de pessoa, cliente, etiqueta) que começa por `=`, `+`, `-`, `@`, tabulação ou `\r` ganha um apóstrofo na frente (`'=SOMA(1)`), recomendação da OWASP contra injeção de fórmula: a planilha mostra o texto, com o apóstrofo, e não executa nada (F16-48). Números (minutos, percentual, saldo negativo) são gerados pela API e nunca passam por essa regra;
     - **tempos:** cada tempo em duas colunas, minutos inteiros e `hh:mm` (horas sem limite de 24, `152:30`; saldo negativo `-01:00`) (F16-46);
     - **colunas:** pessoa | cliente | cliente, contrato (tipo) e início da vigência; depois Total, Faturável e Não faturável (minutos e `hh:mm`); no agrupamento por contrato com `contrato.ver`, Mês ou "Até" da comparação, Contratado, Consumido, Saldo (minutos e `hh:mm`), Percentual e Passou (`Sim`/`Não`; vazio sem comparação). Sem `contrato.ver`, essas colunas não existem no arquivo (F16-45);
     - **resposta:** `Content-Disposition: attachment; filename="horas-{de}-a-{ate}.csv"` (F16-50), `Cache-Control: no-store`; o nome e o conteúdo não têm o nome do fornecedor (ADR 0017);
     - **erros:** os mesmos `400`, `403` e `404` da rota JSON, em Problem Details, antes de qualquer byte do arquivo (F16-51, F16-36).

     Por quê: uma fonte só para a tela e o arquivo, regras de segurança (fórmula, aspas) testáveis por unidade, e a rota respeita as mesmas permissões sem depender do front. Um escritor próprio cabe em poucas linhas; um pacote de CSV traria configuração de cultura e de citação para um formato fixo.
   - (b) **CSV montado no front** com o JSON da tela: sem rota nova, mas a regra contra fórmula e o formato ficam no navegador (o F16-36 e o F16-51 viram só o `403`/`400` da rota JSON), e quem usa a API não tem a exportação.
   - (c) Pacote de CSV na API (CsvHelper): resolve citação, com uma dependência a mais para um arquivo de formato fixo.
   - Alternativa do apóstrofo: tabulação na frente do texto (a planilha mostra um espaço em vez do apóstrofo). Fica o apóstrofo, que é o que a OWASP recomenda e o que o Excel e o LibreOffice entendem como "isto é texto".

6. **D6 — Índice para o período da empresa inteira** (F16-59; read side §3.5 e §9).
   - (a) **Recomendado.** Migration aditiva no F16a com `apontamentos (tenant_id, data) INCLUDE (usuario_id, cliente_id, contrato_id, duracao_minutos, faturavel)`. A consulta do relatório é "a empresa inteira num intervalo de datas", e os três índices de hoje começam por contrato, cliente ou pessoa depois do tenant: sem este, o PostgreSQL 17 (sem *skip scan*) lê todos os apontamentos da empresa ou a tabela inteira de todas as empresas. Com ele, os três agrupamentos são um *index-only scan* do intervalo. Custo: um índice a mais na gravação do apontamento, que é rara perto da leitura.
   - (b) Sem índice, medindo primeiro: a medição do F16-59 é feita com uma empresa só no banco de teste, onde a tabela inteira é a empresa, e não mostraria o custo de produção com várias empresas.

7. **D7 — Como o F16-59 é verificado.**
   - (a) **Recomendado.** Teste de integração (Testcontainers, Postgres real) que semeia por SQL (`generate_series`) ~200 mil apontamentos numa empresa, espalhados em 13 meses, 20 pessoas, 200 clientes e 60 contratos, mais apontamentos de outra empresa, e mede a `LeituraRelatorioHoras` e a geração do CSV em cada agrupamento, 20 vezes depois de um aquecimento: p95 < 800 ms. Um segundo teste confere pelo `EXPLAIN` que o índice do D6 é usado. Os dois ficam no F16d, quando a leitura e o CSV estão completos.
   - (b) Medição manual numa base semeada, registrada na coluna Teste: não pega a regressão de um PR seguinte.
   - Risco: tempo de CI. A semeadura por SQL leva poucos segundos; se o teste passar de ~30 s, ele ganha a categoria `Desempenho` e roda no `dotnet test` só na `main` (decidido no F16d, anotado no registro).

### 1.1 Perguntas da spec §4 e o que cada resposta move

As perguntas são de produto e ficam com o Daniel; as D acima seguem as recomendações. O que muda com cada alternativa:

1. **Quem vê as horas dos outros.** Recomendação: nada novo (F16a usa `apontamento.ver`; F16c, `contrato.ver`). (a) Permissão nova que também restringe a tela Horas e o `GET /apontamentos`: segurança §3.1 e §3.2, semeadura dos papéis padrão com migration de dados para os papéis existentes, as duas leituras que já existem e um PR a mais antes do F16a, com cenários novos (volta ao analista). (b) Permissão nova só do relatório: catálogo, papéis padrão e migration de dados no F16a; F16-35 a F16-37 mudam de permissão; o menu (F16-52) e o atalho (F16-57) passam a olhar a permissão nova.
2. **Responsável e etiqueta.** (a) e (b): parâmetro `usuarioId` (quem apontou) no F16b, sem `404`: pessoa sem apontamento responde vazio, como o `responsavelId` (F16-34); no (a), o F16-32 muda. (c) Várias etiquetas: `etiqueta` repetido e `etiquetas=QUALQUER|TODAS`, no F16b, com `&&` ou `@>` sobre o `text[]`.
3. **Agrupamento em dois níveis.** O DTO ganha `sublinhas` por linha com subtotal; o CSV, as colunas dos dois níveis; a tela, linhas que abrem. F16b e F16e crescem, e o D4 precisa de outro desenho para as sublinhas dos meses (pelo menos um PR a mais).
4. **Comparação fora do mês.** (a) Só meses inteiros: `de` no dia 1 e `ate` no último dia, senão `400` (validação do F16a), e o D4 fica igual. (b) Franquia proporcional: fórmula nova no `CalculoConsumo`, só para o relatório, e o "igual ao do contrato" do F16-19 e do F16-22 deixa de valer. (c) Só o mês do `ate`: o D4 vira uma comparação por linha e o F16-21 muda.
5. **CSV.** (a) Lista de apontamentos: rota a mais (`/relatorios/horas/apontamentos.csv`), com a descrição interna (é da equipe), num PR a mais depois do F16d. (b) Só minutos ou horas decimais: só o escritor do D5 muda (`12,5` com vírgula, por causa do `;`). (c) Separador `,`: só o escritor, e números com vírgula decimal deixam de existir (são inteiros).
6. **Onde fica a tela.** Aba dentro de Horas trabalhadas: a rota vira `/horas?aba=relatorio`, e o item de menu do F16-52 some (o cenário muda). Só o atalho do Panorama: o F16-52 muda, e quem não tem `dashboard.ver` não chega à tela.

### 1.2 Decisões de implementação (sem portão)

- **Camadas.** Application `Relatorios/` (`LeituraRelatorioHoras`, DTOs, `IConsultasRelatorioHoras`, `EscritorCsv`), `Contratos/CalculoConsumo` (D2); Infrastructure `Persistence/Consultas/ConsultasRelatorioHoras.cs` (SQL pelo `ConsultaSql`); Api `Endpoints/RelatoriosEndpoints.cs`. Domain sem mudança. Registro em `Api/Composicao/CasosDeUso.cs`.
- **Validação** (F16-08 a F16-11): `de`, `ate` e `agrupamento` chegam como texto e são lidos na `LeituraRelatorioHoras`, para o erro sair no campo (`errors.de`, `errors.ate`, `errors.agrupamento`); hoje um `DateOnly?` inválido na query vira um `400` sem campo (`BadHttpRequestException`). Data só no formato `yyyy-MM-dd` (`TryParseExact`, cultura invariante); `agrupamento` sem diferenciar maiúsculas. Mensagens: "Data inválida.", "O fim do período não pode ser anterior ao início." e "O período vai até 366 dias." (as do Panorama), "Agrupe por pessoa, cliente ou contrato.".
- **Ordem das conferências** (contrato §2, ADR 0015): permissão (`403`, na política da rota e no `Exigir` da leitura) → `clienteId` que não existe na empresa (`404 nao-encontrado`, F16-30) → parâmetros (`400`). Nenhuma gravação: a empresa só leitura responde normalmente sem código algum (F16-42).
- **Isolamento** (F16-38): toda consulta pelo `ConsultaSql` (tenant obrigatório) e os joins com `clientes`, `contratos` e `ajustes_saldo` repetem `tenant_id`. Nomes de pessoas pela `Nomes.DeUsuariosAsync`, só para os Ids que aparecem nos apontamentos da empresa (pessoa que saiu continua com o nome, F16-13). O contato do portal recebe `403` pela regra das rotas internas (ADR 0002, item 4; F16-39, F16-40), coberto por teste nas duas rotas.
- **Filtros** (F16-29 a F16-34): join com `clientes` por `cliente_id`; `etiqueta` pela grafia exata (`= ANY(c.etiquetas)`, como a lista de clientes), `responsavelId` pelo `c.responsavel_id`, sem conferir se a pessoa ainda é da equipe. Com qualquer filtro de cliente, os apontamentos sem cliente ficam fora. A API aceita os filtros só com `apontamento.ver`: filtrar por cliente já é possível no `GET /apontamentos` com a mesma permissão. Quem esconde os filtros sem `cliente.ver` é a tela (F16-56), porque as listas de clientes e etiquetas pedem `cliente.ver`.
- **Ordem das linhas** (F16-12, F16-14, F16-16): total desc; empate pelo nome (pessoa ou cliente; no contrato, o nome do cliente, depois o início da vigência desc), depois o Id, no SQL (`ORDER BY`, com a colação do banco, como as listas). "Sem cliente" e "Sem contrato" entram na ordem pelo total, com o rótulo como nome.
- **Contrato da linha** (F16-16 a F16-18): o `contrato_id` do apontamento (congelado, ADR 0004), qualquer que seja o status do contrato hoje. Comparação nos meses do D4 também para contrato SUSPENSO ou ENCERRADO, se o mês cai na vigência.
- **Percentual e saldo** pelo `CalculoConsumo`, com os mesmos arredondamentos de hoje. `passou` = saldo < 0.
- **Total geral** (F16-04): soma das linhas, feita na Application; um teste de integração confere contra a soma direta dos apontamentos do período com os filtros.
- **Front** (F16e): rota `/_app/relatorios/horas` (`features/relatorios`), `validateSearch` com `de`, `ate`, `agrupamento` (`pessoa`, `cliente`, `contrato` no endereço; padrão omitido), `cliente`, `etiqueta`, `responsavel` (nomes que não colidem com outras rotas, convenções §4); chave de query `['relatorios', 'horas', filtros]`. Item "Relatório de horas" no grupo `acompanhamento` da `navegacao.ts`, depois de Panorama, com `permissoes: ['apontamento.ver']`. Tempos com `formatarDuracao`. Linha que passou com destaque e o saldo negativo em `hh:mm` (F16-54). Estado vazio com a exportação ativa (F16-58). Atalho "Ver relatório" no bloco "Horas no período" do Panorama, com o `de`/`ate` do `intervalo()` do Panorama (F16-57).
- **Download no front** (F16e; convenções §4): `api.GET('/api/v1/relatorios/horas.csv', { parseAs: 'blob' })` com o Bearer do cliente, `URL.createObjectURL` e um `<a download>` temporário. O nome do arquivo é montado no front pela mesma regra (`horas-{de}-a-{ate}.csv`): o `Content-Disposition` de outra origem só seria legível com `Access-Control-Expose-Headers`, que não vale mudar o CORS por isso. Erro da rota (`400`, `403`) aparece como os demais, sem arquivo.
- **Ajuda e Novidades** (F16e): seção nova "Relatório de horas" em `features/ajuda/conteudo.ts`, com `apontamento.ver`; nota de Novidades da equipe; captura nova pelo bot (receita com a empresa de demonstração, agrupada por contrato).
- **Portal** (F16-41): nenhuma rota em `/api/v1/portal`, nenhum item no portal. O teste confere que a navegação do portal não tem o relatório e que o extrato segue sem não faturáveis nem descrição interna dos não visíveis (os testes do RF-POR-07 continuam valendo; o do F16-41 roda com apontamentos dos três tipos).

## 2. Impacto nos documentos

Cada documento muda no PR que muda o comportamento.

- **ERS:** RF-REL-01 e RF-REL-02 já entraram com a spec (analista). Nada mais, a não ser que o G2 escolha outra alternativa numa pergunta (o RF muda no mesmo PR de spec e design).
- **Contrato da API e OpenAPI:**
  - §11g novo, "Relatório de horas": rota, parâmetros, padrão, limite de 366 dias, erros em campo, ordem das conferências, linhas e total (F16a); filtros e o `404` do cliente (F16b); comparação (`passou`, `comparacoes`, `comparacaoVisivel`) e as regras do D3 e do D4 (F16c); a rota `.csv`, colunas, formato e nome do arquivo (F16d);
  - §1: "Duas superfícies" já cobre o `403` do contato; sem mudança. §13 e §14: sem tipo nem código novo;
  - `openapi/interno.json` no F16a, F16b, F16c e F16d (regerado com `ACORDU_ATUALIZAR_OPENAPI=1`, mais os tipos do SPA). `portal.json` e `operacao.json`: sem mudança.
- **Modelo de domínio:** nenhum. O relatório é read model (ADR 0004, item 3); o `CalculoConsumo` é da Application, como as demais contas do read side.
- **Read side:** §6b nova, "Relatório de horas" (F16a): definição das somas por agrupamento, ordem, linhas "Sem cliente" e "Sem contrato", total = soma das linhas; filtros (F16b); comparação com o D2, o D3 e o D4 e a ligação com o §3 (F16c); §3 ganha a nota de que a fórmula está no `CalculoConsumo`, usada por consumo, Panorama e relatório (F16c); §3.5 e §9, o índice do D6 (F16a); §6 deixa de citar o "candidato a SQL único" se o Panorama passar a usar as somas agrupadas (não é deste marco); §11, os casos de borda do relatório (F16c: contrato sem apontamento fora; mês fora da vigência fora; período de 13 meses).
- **Segurança:** §3.1, uma nota: relatório e exportação com `apontamento.ver`, comparação com `contrato.ver`, sem permissão nova (F16a, completada no F16c). §6 ou §9: exportação CSV com a neutralização de fórmula, sem cache (`no-store`) e sem dado do portal (F16d). Se o G2 escolher (a) ou (b) na pergunta 1, também §3.1 e §3.2.
- **Deploy e CI:** nenhum (sem variável, job nem passo novo; a migration do D6 segue o deploy de sempre). Se o D7 levar o teste de desempenho para a `main`, o §3 diz isso no F16d.
- **Setup da infra:** nenhum.
- **Estrutura do repositório:** `Application/Relatorios/` e `features/relatorios` no front (F16a e F16e).
- **Convenções** (decisões D que valem além do F16, registradas neste PR; o código vem nos PRs):
  - §1: "Consumo do contrato numa fórmula só" (D2; código no F16c);
  - §3: "Exportação CSV" (D5; código no F16d);
  - §4: "Baixar arquivo gerado pela API" (download por `blob` com o Bearer, nome do arquivo montado no front; código no F16e).
- **Fluxo BPMN:** nenhum. O relatório é leitura: não muda passo, papel nem status.
- **ADRs:** nenhum novo. Conferência com os aceitos (nenhuma D contradiz):
  - 0001: CQRS-lite sem MediatR, SQL cru só pelo `ConsultaSql` na Infrastructure (D2, §1.2);
  - 0002: rotas só da equipe, contato com `403`, nenhum DTO do portal tocado, `TenantId` como parâmetro obrigatório do SQL (§1.2, F16-38 a F16-41);
  - 0004: minutos inteiros na API e no CSV, `hh:mm` só na apresentação (no CSV, coluna a mais, ao lado dos minutos), contrato congelado no apontamento, consumo calculado (D2, D5);
  - 0010: nenhum pacote de provedor; o D5 nem pacote usa;
  - 0015: o relatório só lê, então segue na empresa só leitura sem exceção na guarda (F16-42);
  - 0017: nome do arquivo e textos sem o nome do fornecedor (D5).
- **`CLAUDE.md`:** sem mudança (nenhum ADR novo).
- **Manual e ajuda:** seção "Relatório de horas", Novidades e captura (F16e); a seção do Panorama cita o atalho (F16e).
- **`README.md`, `docs/specs/README.md` e `docs/estado.md`:** a coluna Design do F16, o marco em andamento e o estado (orquestrador).

## 3. Divisão em PRs

Cada PR contra a `main`, sem empilhar, com testes e CI verde. **A cadeia é em série:** um PR por vez, na ordem da tabela, cada um com a branch criada da `main` depois do merge do anterior (G3).

| PR | Entrega | Camadas | Cenários |
|---|---|---|---|
| F16a | API: `GET /relatorios/horas` com período, validação em campo, totais, agrupamento por pessoa e por cliente (linha "Sem cliente"), ordem, permissão e isolamento; índice do D6 (migration aditiva) | Application, Infrastructure (migration), Api; contrato §11g, OpenAPI, read side §6b, §3.5, §9, segurança §3.1, estrutura | F16-01, F16-02, F16-03, F16-04, F16-05, F16-06, F16-07, F16-08, F16-09, F16-10, F16-11, F16-12, F16-13, F16-14, F16-15, F16-35, F16-37, F16-38 |
| F16b | API: filtros por cliente (`404` de outra empresa), etiqueta e responsável, combinados | Application, Infrastructure, Api; contrato §11g, OpenAPI, read side §6b | F16-29, F16-30, F16-31, F16-32, F16-33, F16-34 |
| F16c | API: agrupamento por contrato (congelado, "Sem contrato"), `CalculoConsumo` (D2) também no consumo e no Panorama, comparação MENSAL_FIXO por mês (D4) e BANCO_HORAS acumulado (D3), `passou`, sem `contrato.ver` | Application, Infrastructure, Api; contrato §11g, OpenAPI, read side §3, §6b, §11, segurança §3.1 | F16-16, F16-17, F16-18, F16-19, F16-20, F16-21, F16-22, F16-23, F16-24, F16-25, F16-26, F16-27, F16-28 |
| F16d | API: `GET /relatorios/horas.csv` (D5), mesmas permissões e erros; contato e sessão de link nas duas rotas; só leitura nas duas; desempenho (D7) | Application, Api, testes de integração; contrato §11g, OpenAPI, segurança | F16-36, F16-39, F16-40, F16-42, F16-43, F16-44, F16-45, F16-46, F16-47, F16-48, F16-49, F16-50, F16-51, F16-59 |
| F16e | Front: tela "Relatório de horas", menu, endereço, destaque do que passou, sublinhas dos meses, filtros por permissão, estado vazio, exportação, atalho do Panorama; portal sem relatório; ajuda, Novidades e captura | web; estrutura, ajuda | F16-41, F16-52, F16-53, F16-54, F16-55, F16-56, F16-57, F16-58 |

Notas da divisão:

- **Cenários que valem para as duas rotas** ficam no PR que traz a segunda: F16-39, F16-40 e F16-42 (relatório e exportação) e F16-59 (cada agrupamento e a exportação) no F16d. O F16a já segue a regra para a rota JSON (o `403` do contato vem do filtro das rotas internas, sem código novo) e testa o próprio caminho; o cenário é fechado no F16d com o teste que percorre as duas rotas.
- **F16-28 no F16c** (sem `contrato.ver` na rota JSON); o mesmo no CSV é o F16-45, no F16d.
- **O D2 mexe no consumo do contrato e no Panorama** (refatoração sem mudar número): os testes de hoje do `ConsultasContratoTests` e do Panorama continuam passando sem alteração, e são a prova.
- **F16-41 no F16e**: o portal não ganha nada; o teste é do front (navegação do portal) com o extrato que já existe.

Dependências reais: F16b e F16c dependem do F16a; F16d do F16c (o CSV traz a comparação) e do F16b (filtros); F16e do F16d (a exportação) e do F16c (destaque e sublinhas). A série a → b → c → d → e respeita todas.

Conferências manuais:

- **F16d:** abrir o CSV no Excel em português (Windows) e no LibreOffice: acentos, colunas, apóstrofo do nome com `=`, `hh:mm` acima de 24 h e saldo negativo (F16-47, F16-48). Anotar na coluna Teste.
- **F16e:** baixar o arquivo no Chrome, no Firefox e no Safari do celular (o `<a download>` com `blob:`), com a CSP de produção.

## 4. Registro

Uma linha por PR: o que entrou e as decisões não óbvias que surgiram na implementação.

- 07/12 — rascunho.

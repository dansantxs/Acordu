# Notas do arquiteto — F16 (etapa 3)

07/12/2026. Premissas do design, lidas no código da `main` (abc8825).

## O que o código de hoje decidiu

- `DateOnly?` na query de uma minimal API: valor inválido vira `BadHttpRequestException` → `400 validacao` sem `errors` (`ManipuladorExcecoes`). O F16-10 pede `errors.de`/`errors.ate`, por isso `de`, `ate` e `agrupamento` chegam como texto e são lidos na Application (design §1.2). O Panorama tem o mesmo comportamento sem campo; não muda neste marco.
- Consumo do contrato (`ConsultasContrato.ConsumoAsync`): no BANCO_HORAS o corte é `min(hoje, último dia do mês)`. O relatório corta em `min(ate, hoje)` (D3, recomendado); os números só coincidem com a rota do contrato quando o `ate` é fim de mês ou alcança hoje. Registrado como nota para o G2 no D3 (rascunho); resolvido na devolução 1, abaixo.
- As contas de saldo e percentual são `private static` no `ConsultasContrato` (Infrastructure). O D2 as move para a Application (`CalculoConsumo`) sem mudar número; os testes atuais do consumo e do Panorama são a prova.
- Índices de `apontamentos`: `(tenant_id, contrato_id, data) INCLUDE`, `(tenant_id, cliente_id, data)`, `(tenant_id, usuario_id, data)`. Nenhum serve a "empresa inteira num intervalo" sem *skip scan* (Postgres 17): D6.
- `clientes.etiquetas` é `text[]` (`PrimitiveCollection`): filtro por `= ANY(...)`.
- Não há teste de desempenho no repositório nem precedente de verificação do RNF-DES-01: D7 cria o primeiro.
- CORS só para a origem do SPA, sem `Expose-Headers`: o front monta o nome do arquivo (§1.2).
- Nenhuma exportação de arquivo existe hoje além do `.ics` da agenda (`Results.Text` com `text/calendar`), que é o precedente da rota `.csv`.

## Spec

- Só os títulos das tabelas mudaram (o PR de cada grupo). Nenhum texto de cenário mudou; nenhum cenário faltando encontrado.
- Pergunta 1 a 6 são de produto: ficam no G2, com o que cada alternativa move no design §1.1.

## A conferir na implementação

- F16e: o apóstrofo na frente do texto aparece na célula do Excel e do LibreOffice (é o esperado; a fórmula não roda). `-01:00` no saldo: conferir como o Excel em português mostra; a coluna de minutos é a calculável.
- F16f: `<a download>` com `blob:` no Safari do iOS.
- D7 (F16e): o `EXPLAIN` com poucos milhares de linhas pode escolher *seq scan* por estatística (tabela pequena). Semear o suficiente e rodar `ANALYZE` antes; não forçar com `enable_seqscan = off`, que esconderia o problema.

## Devolução 1 (conferência do plano, 07/12)

Daniel: "aceito suas recomendações, ajuste o 1, 2 e 3".

1. F16-23: "então" reescrito na spec ("até o `até` (ou até hoje, se o período vai além)", igual ao consumo do contrato daquele mês quando o `até` é o último dia do mês); o termo "Contratado e passou" acompanha. D3 (a) decidido, (b) descartada, nota para o G2 removida. Conferido no código: o `ConsumoAsync` corta o BANCO_HORAS em `min(hoje, fim do mês)`, então o caso do mês corrente também bate (os dois cortam em hoje); o design pede os dois casos no teste.
2. D7: `EXPLAIN` no `dotnet test` (CI de todo PR); p95 com ~200 mil apontamentos na categoria `Desempenho`, pulada sem `ACORDU_DESEMPENHO=1`, à mão. Conferido o deploy-ci §3 e o `ci.yml`: não há lugar só na `main` (o job Backend é o mesmo no PR e na `main`, `dotnet test Acordu.sln` sem filtro), e um teste de tempo na `main` quebraria o `CI ok` exigido pelo deploy. xUnit 2.9.3 sem *skip* dinâmico: atributo próprio que põe o `Skip` (precedente da variável: `ACORDU_ATUALIZAR_OPENAPI`). Virou convenção §6 ("Teste de desempenho"). Deploy-ci §3 ganha uma frase no F16e.
3. Refatoração do D2 no F16c, sem cenário; série F16a…F16f (antigos c, d, e → d, e, f). Callers do `ConsumoAsync` conferidos: contrato, Panorama, saldo do portal, agenda, alertas de consumo; a prova é a suíte sem alteração em teste existente mais os testes de unidade do `CalculoConsumo`. O `scripts/conferir-specs.mjs` só lê as tabelas de cenários da spec (Id único, padrão, Teste em spec Concluída) e não confere a divisão do design: PR sem cenário passa.

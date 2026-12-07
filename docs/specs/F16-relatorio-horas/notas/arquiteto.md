# Notas do arquiteto — F16 (etapa 3)

07/12/2026. Premissas do design, lidas no código da `main` (abc8825).

## O que o código de hoje decidiu

- `DateOnly?` na query de uma minimal API: valor inválido vira `BadHttpRequestException` → `400 validacao` sem `errors` (`ManipuladorExcecoes`). O F16-10 pede `errors.de`/`errors.ate`, por isso `de`, `ate` e `agrupamento` chegam como texto e são lidos na Application (design §1.2). O Panorama tem o mesmo comportamento sem campo; não muda neste marco.
- Consumo do contrato (`ConsultasContrato.ConsumoAsync`): no BANCO_HORAS o corte é `min(hoje, último dia do mês)`. O relatório corta em `min(ate, hoje)` (D3, recomendado); os números só coincidem com a rota do contrato quando o `ate` é fim de mês ou alcança hoje. Registrado como nota para o G2 no D3; não é erro do cenário (o F16-23 diz "até o fim do período"), mas o "iguais aos do consumo" depende do período do teste.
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

- F16d: o apóstrofo na frente do texto aparece na célula do Excel e do LibreOffice (é o esperado; a fórmula não roda). `-01:00` no saldo: conferir como o Excel em português mostra; a coluna de minutos é a calculável.
- F16e: `<a download>` com `blob:` no Safari do iOS.
- D7: se o teste de desempenho passar de ~30 s na CI, categoria `Desempenho` só na `main` (registrar no design §4).

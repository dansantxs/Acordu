# F16a — notas do desenvolvedor (etapa 4)

07/12/2026. Branch `feat/F16a-relatorio-horas`, a partir de 86ae345.

## Premissas (decisões técnicas sem portão)

1. **`CONTRATO` no F16a.** A validação aceita só `PESSOA` e `CLIENTE`; `CONTRATO` responde `400` em `errors.agrupamento` como qualquer valor desconhecido, com a mensagem "Agrupe por pessoa ou cliente.", até o F16d. Motivo: a linha do contrato sem o "Sem contrato" e sem a comparação seria um agrupamento pela metade, e o enum do OpenAPI (`AgrupamentoHoras`) fica fiel ao que a rota faz. O F16d acrescenta `Contrato` ao enum e volta a mensagem para a do design §1.2 ("Agrupe por pessoa, cliente ou contrato."). Registrado no contrato §11g.
2. **Nome da pessoa no SQL.** O design §1.2 pede a ordem no `ORDER BY` (colação do banco) e os nomes pela `Nomes.DeUsuariosAsync`. As duas coisas juntas não fecham: o empate pelo nome precisa do nome dentro da consulta. A consulta por pessoa faz `LEFT JOIN usuarios` (tabela global do Identity) só pelos `usuario_id` dos apontamentos da empresa, o mesmo recorte da `Nomes.DeUsuariosAsync`; quem saiu da equipe continua com o nome (F16-13). Nenhuma coluna além de `id` e `nome` é lida.
3. **Rótulo "Sem cliente" na ordem.** `LeituraRelatorioHoras.RotuloSemCliente` vai como parâmetro do `ORDER BY coalesce(c.nome, @rotulo)`, para a linha sem cliente entrar na ordem pelo total e, no empate, pelo rótulo (design §1.2). A resposta traz `cliente: null`; o rótulo é do front e do CSV.
4. **Período pela metade.** Só `de` ou só `ate` completa o outro lado com o mês corrente, como o `GET /dashboard` (então `?de=2025-01-01` sozinho passa de 366 dias e cai em `errors.ate`). Registrado no contrato §11g.
5. **Ordem das validações.** Permissão → `de` → `ate` → `agrupamento` → `ate < de` → 366 dias. O primeiro erro sai sozinho (o `ErroDeCampo` tem um campo por exceção, como nas outras rotas). O `404` do `clienteId` (F16b) entra entre a permissão e os parâmetros.
6. **Contato do portal.** A rota recusa com `403` pelo grupo interno; a consulta mesmo assim leva o `CAST({e.ClienteId} AS uuid) IS NULL OR a.cliente_id = …` do read side, para o `ConsultaSql` não recusar e o recorte valer por defesa (teste `SomarAsync_ContextoDeContato_SoOClienteDoContato`).
7. **Índice do D6.** Migration `IndiceDoRelatorioDeHoras`, gerada pelo `dotnet-ef` fixado (aditiva, só `CreateIndex`); `(tenant_id, data)` não é prefixo de nenhum índice existente (convenções §1). O `EXPLAIN` que confere o uso é do F16e (D7).

## Fora deste PR (conferido)

- Filtros (F16b), `CalculoConsumo` (F16c), agrupamento por contrato e comparação (F16d), CSV, só leitura nas duas rotas e desempenho (F16e), tela (F16f).
- O `403` do contato tem um teste próprio da rota JSON (`RelatorioHorasTests.Relatorio_ContatoDoPortal_403`); o F16-39 e o F16-40 fecham no F16e, com as duas rotas e a sessão de link.
- BPMN: nenhum passo, papel ou status mudou.

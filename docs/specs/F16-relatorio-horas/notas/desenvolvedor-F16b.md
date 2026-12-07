# F16b — notas do desenvolvedor (etapa 4)

07/12/2026. Branch `feat/F16b-filtros-relatorio`, a partir de 1e0c366 (main com o F16a). Cenários F16-29 a F16-34.

## Premissas (decisões técnicas sem portão)

1. **Identificadores como texto.** `clienteId` e `responsavelId` chegam à rota como `string?`, como `de`, `ate` e `agrupamento` no F16a, para o identificador malformado sair em `errors.clienteId` ou `errors.responsavelId` ("Identificador inválido.") em vez do `400` sem campo do `Guid?` (`BadHttpRequestException`). `Guid.Empty` também é inválido. O OpenAPI mostra os dois como `string` (sem `format: uuid`); os tipos do SPA são `string` de qualquer jeito.
2. **Ordem das conferências.** Permissão → `clienteId` (malformado: `400` no campo; bem formado e fora da empresa: `404`) → `de` → `ate` → `agrupamento` → `responsavelId` → `ate < de` → 366 dias. O `clienteId` malformado não pode ser procurado, e o `400` dele não revela nada; o resto segue o design §1.2 (o `404` antes do `400` dos outros parâmetros).
3. **Existência do cliente.** `IConsultasRelatorioHoras.ClienteExisteAsync`, uma consulta pelo `ConsultaSql` (`tenant_id` e o recorte do contato), conta o cliente inativo como existente (ele aparece no agrupamento por cliente, F16-14). Mensagem do `404`: "Cliente não encontrado.", a das outras rotas.
4. **Filtros no SQL.** `clienteId` direto em `a.cliente_id` (já deixa fora os sem cliente); `etiqueta` e `responsavelId` num `EXISTS` em `clientes` com o mesmo `tenant_id` e `id = a.cliente_id`, que também deixa fora os sem cliente. Parâmetros nulos tipados por `CAST`, como o recorte do contato. Uma consulta só por pedido, como no F16a.
5. **Etiqueta aparada.** A `LeituraRelatorioHoras` apara a etiqueta (vazia = sem filtro), como a `ConsultasCliente.ListarAsync`; a comparação é exata (`= ANY(c.etiquetas)`), sem diferenciar acento nem maiúscula: `varejo` não acha `Varejo`, como na lista de clientes.
6. **Responsável de outra empresa.** É só um Id que nenhum cliente da empresa tem: `200` vazio, sem `404` (F16-34), como o `GET /clientes?responsavelId=`.
7. **`SomarAsync` com filtro opcional.** O parâmetro `FiltroRelatorioHoras? filtro = null` entrou antes do `CancellationToken`, para as chamadas do F16a seguirem iguais; o falso do teste de unidade ganhou o filtro e a conferência de existência (sem mudar nenhuma asserção do F16a).

## Desempenho

A consulta mudou (filtros no `WHERE`). A categoria `Desempenho` da convenção §6 ainda não existe (vem no F16e, D7), então não há o que rodar à mão neste PR; o F16e mede com os filtros.

## Fora deste PR (conferido)

- `CalculoConsumo` (F16c), agrupamento por contrato (F16d), CSV (F16e), tela e filtros escondidos sem `cliente.ver` (F16f).
- BPMN: nenhum passo, papel ou status mudou. Segurança: os filtros só pedem `apontamento.ver` (design §1.2), sem mudança no documento.

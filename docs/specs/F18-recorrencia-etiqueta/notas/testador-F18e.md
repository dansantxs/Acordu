# Notas do testador — F18e

Cobertura: F18-01 a F18-04 e F18-06 a F18-16 já tinham teste funcional e de unidade que verificam o "então" (status, `errors.<campo>`, estado depois da recusa, nada gravado). Casos obrigatórios conferidos: 403 (Leitor, contato com conta e com link, antes do corpo), 404 de outra empresa e de id inexistente em cada rota com id (antes do corpo e do If-Match), 400 com `errors` por campo, 409 do If-Match nas quatro gravações, 422 de empresa só leitura (depois de permissão, 404 e corpo). Etiqueta vazia, só espaços, 31 caracteres e com espaços repetidos: cobertas.

Testes novos (`Api.FunctionalTests/RecorrenciasPorEtiquetaTests`):
- `Criar_TipoDeContratoVazioOuNumero_400EMinusculaAceita`: `""` dá `errors.tipoContrato`; minúscula é aceita e gravada em maiúsculas.
- `CriarEEditar_CampoDoOutroAlvo_400NoCampoENadaMuda`: `tipoContrato` na criação por cliente e na edição da por cliente; `contratoId` na edição da por etiqueta; nada muda.
- `Editar_PorClienteComClienteIdNoCorpo_IgnoraOClienteEDetalheContinuaPorCliente` (F18-17): `clienteId` no PATCH da por cliente segue ignorado; edição e detalhe com `tipoAlvo` CLIENTE, `etiqueta` e `tipoContrato` nulos.

Colunas Teste de F18-07 e F18-17 atualizadas. Resultado: funcional (filtro Recorrencias) e unidade da Application verdes.

Ressalva (sem defeito de cenário): `tipoContrato` enviado como número no JSON (`1`) é recusado pelo binding do corpo com `400` sem `errors.tipoContrato`; a nota do desenvolvedor diz que seria `errors.tipoContrato`. Só vale para valor fora do contrato da API (string); o teste afirma apenas o `400`.

Fora do escopo, sem teste: F18-05 (detalhe com zero clientes, `quantidadeClientes`) e F18-72 ficam para o F18f; a recorrência por etiqueta ainda não aparece em `GET /recorrencias` (F18f).

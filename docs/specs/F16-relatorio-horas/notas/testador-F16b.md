# F16b — notas do testador (etapa 5)

07/12/2026. Cenários F16-29 a F16-34: todos com teste que verifica o "então" (funcional, integração e unidade).

Testes novos (RelatorioHorasTests, funcionais):
- `Relatorio_FiltroPorClienteInativo_FiltraNormalmente` (F16-30)
- `Relatorio_ClienteIdMalformadoComOutrosParametrosInvalidos_400SoNoCampoDoCliente` (ordem das conferências)
- `Relatorio_FiltroPorEtiqueta_AcentoContaEEspacoNasPontasEAparado` (F16-31)
- `Relatorio_FiltroPorEtiquetaIgualEmOutraEmpresa_NaoEntra` (F16-31, isolamento pela rota)

Conferido sem mudança: F16-29 nos dois agrupamentos (funcional e integração); 404 igual para outra empresa e inexistente (type, title e detail); 403 antes do 404 antes do 400; responsável que saiu da equipe e de outra empresa; combinação dos três; vazio com totais zero e 200.
Observação: a ordem 400 do `clienteId` malformado antes do 404 é premissa do desenvolvedor (nota 2), coberta.

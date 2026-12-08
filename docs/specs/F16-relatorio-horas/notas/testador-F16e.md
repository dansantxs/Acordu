# F16e: notas do testador (etapa 5)

08/12/2026. Todos os cenários do F16e (F16-36, 39, 40, 42 a 51, 59) já tinham teste que verifica o "então". Os funcionais comparam a rota CSV com a JSON (F16-43/44), cobrem 403/400/404 sem corpo CSV, BOM, `;`, CRLF, bytes UTF-8, nome do arquivo e `no-store`.

Teste novo: `CsvRelatorioHorasTests.Escrever_PorPessoaComNomesDeFormula_ApostrofoSoNoNome` (F16-48: `+`, `-`, tab e `\r` no início de nome de pessoa; total e números sem apóstrofo). A coluna Teste do F16-48 o cita.

Ressalvas: conferência manual no Excel em português e no LibreOffice (F16-47, F16-48) pendente (Daniel); o teste de desempenho fica pulado sem `ACORDU_DESEMPENHO=1`, e o `PlanoRelatorioHorasTests` (EXPLAIN com índice, sem seq scan) roda no `dotnet test`.

# F16d — notas do testador (etapa 5)

08/12/2026. Cenários F16-16 a F16-28. Todos tinham teste que verifica o "então"; os do dev conferem contra o `GET /contratos/{id}/consumo` (setembro fechado, outubro corrente), `ate` no meio do mês, recarga, ajuste e apontamento depois do corte, não faturável, `contrato.ver`, SUSPENSO/ENCERRADO e isolamento.

Testes novos:
- `LeituraRelatorioHorasTests.ObterAsync_MensalFixoSemNenhumMesNaVigencia_ComparacoesVaziasENaoPassou` (premissa 5: `comparacoes []`, `passou false`).
- `RelatorioHorasContratoTests.Relatorio_PorContratoComFiltroDeClienteEEtiqueta_SoOsContratosDoFiltroComComparacaoDoContrato` (filtros do F16b com CONTRATO; "Sem cliente" fora; horas do período, comparação do contrato inteiro).
- `RelatorioHorasContratoTests.Relatorio_PorContrato_OutraEmpresaNaoEntraNasLinhasNemNaComparacao` (apontamento e recarga de outra empresa não entram, de ponta a ponta).

Observações (sem defeito): a premissa 5 não tem cenário na spec (só nota do dev e este teste); F16-26 e F16-27 dependem do mesmo teste funcional do F16-19 para o não faturável.

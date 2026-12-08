# F16c — notas do desenvolvedor (etapa 4)

08/12/2026. Branch `feat/F16c-calculo-consumo`, a partir de f1d8a8b (main com o F16a e o F16b). Sem cenário da spec: refatoração do D2 (design, linha F16c da divisão e a nota "F16c sem cenário novo").

## O que mudou

- Application: `Contratos/CalculoConsumo` (função pura, `static`) com `Calcular(contratoId, tipo, periodo, franquiaMinutos, SomasConsumo)` → `ConsumoContratoDto` e `Percentual(consumido, contratado)`; `Contratos/SomasConsumo` (as cinco somas que a consulta lê: consumido, não faturável, consumido acumulado, ajustes do mês, ajustes acumulados).
- Infrastructure: `ConsultasContrato.ConsumoAsync` segue com as mesmas duas consultas pelo `ConsultaSql` e passa as somas ao `CalculoConsumo`; as funções privadas `Mensal`, `BancoDeHoras` e `Percentual` saíram. O `PeriodoFechado` continua preenchido pela consulta (é dado do contrato, não conta).
- Read side §3: nota de que a fórmula está no `CalculoConsumo`, usada pelo consumo do contrato e por quem chama o `ConsumoAsync`. A parte do relatório entra no F16d.
- Nenhuma rota, DTO, OpenAPI, migration ou texto visível mudou. Estrutura do repositório: a pasta `Application/Contratos/` já existe, sem mudança.

## Premissas (decisões técnicas sem portão)

1. **Saída é o `ConsumoContratoDto`.** A função devolve o DTO de hoje, com `PeriodoFechado` falso, e a consulta preenche o fechamento com `with`, como já fazia. Assim o `ConsumoAsync` não muda nenhum campo. O F16d pode ler `SaldoMinutos`, `Percentual` e o contratado (franquia + ajustes) do mesmo resultado; se precisar de outro formato, ele decide lá, sem mexer na conta.
2. **Comportamento copiado sem correção.** AVULSO devolve franquia nula e ajustes 0 mesmo que o contrato tenha franquia ou ajustes; BANCO_HORAS sem franquia conta como 0 (e devolve `FranquiaMinutos = 0`); MENSAL_FIXO devolve os ajustes do mês, BANCO_HORAS os acumulados; percentual com divisão inteira em `long` (para baixo), nulo com base ≤ 0. Tipo desconhecido cai no ramo do AVULSO, como antes.
3. **`Percentual` público.** Fica exposto para o relatório e os testes usarem o mesmo arredondamento; as outras contas de percentual do código (capacidade, cumprimento de SLA do Panorama, relógio do SLA) não são consumo de contrato e ficam onde estão.
4. **`SomasConsumo` em arquivo próprio**, um tipo por arquivo; as classes privadas de leitura do SQL (`SomasApontamentos`, `SomaAjustes`) ficam na Infrastructure, porque o `ConsultaSql` preenche propriedades com `set`.

## Prova da refatoração

Nenhum arquivo de teste existente foi alterado (`git diff HEAD --stat -- tests/` só mostra o `CalculoConsumoTests.cs`, novo). Testes existentes que passam pelo `ConsumoAsync` e conferem os números:

- `Acordu.Infrastructure.IntegrationTests/ConsultasContratoTests`: `BancoDeHoras_SemApontamentos_SaldoEhAFranquia`, `BancoDeHoras_RecargaNoMeioDoMes_SaldoAcumulado`, `MensalFixo_Excedente_SaldoNegativoEPercentualAcimaDeCem`, `MensalFixo_FranquiaNaoAcumulaEntreMeses`, `MensalFixoSemFranquia_SemSaldoNemPercentual`, `Avulso_SoConsumidoENaoFaturavel`, `Contato_ProprioContrato_VeConsumo`, `ContatoDeOutroCliente_Nulo`, `OutroTenant_Nulo`.
- `Acordu.Api.FunctionalTests/ContratosTests` (consumo e detalhe do contrato): `Criar_BancoDeHoras_DetalheComSlaEConsumoDoMes`, `Editar_FranquiaFimESla_ComIfMatch`, `Ajuste_SomaNoSaldo_SoEmBancoDeHoras`, `Fechamento_MesEncerrado_MesCorrenteRecusa`.
- `Acordu.Api.FunctionalTests/ApontamentosTests.CaminhoCompleto_SolicitacaoTarefaApontamentoConsumo` (`GET /contratos/{id}/consumo`).
- `Acordu.Api.FunctionalTests/DashboardTests.Blocos_FilaSlaHorasContratosETarefas` (Panorama, percentual dos contratos).
- `Acordu.Api.FunctionalTests/PortalTests.ContratosEExtrato_TotalConferivelLinhaALinha` (saldo e percentual do portal).
- `Acordu.Api.FunctionalTests/AgendaTests.Agenda_TodosOsTiposEFiltroPorPessoa` (marco `CONSUMO_ALTO` e percentual).
- `Acordu.Api.FunctionalTests/AlertasConsumoTests`: `MensalFixo_AvisaAoCruzar80E100_UmaVezCada_ERearmaAoCair`, `SemPermissaoDeContrato_NaoRecebe`; `AvisosBloqueadosTests.AvisoInterno_EmpresaNaoLiberada_EmailSoAoCriadorESinoATodos` (cruza o consumo).
- `Acordu.Api.FunctionalTests/SomenteLeituraTests` (leitura do consumo pela empresa só leitura).

Testes novos de unidade: `Acordu.Application.UnitTests/Contratos/CalculoConsumoTests` (MENSAL_FIXO com e sem franquia, com ajuste no mês, excedente, ajuste que zera a base; BANCO_HORAS positivo, negativo e sem franquia; AVULSO; arredondamento do percentual, base zero ou negativa e minutos grandes sem estouro).

## Fora deste PR (conferido)

Agrupamento por contrato, comparação no relatório, SQL agrupado e a parte do relatório no read side §3 e §6b (F16d). BPMN, contrato da API, OpenAPI, segurança: sem mudança.

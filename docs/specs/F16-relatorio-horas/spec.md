# Spec — F16: relatório de horas por pessoa, cliente e contrato

O **quê** o marco entrega. O **como** fica em [design.md](design.md). Processo: skill `fabrica:processo` §3.2 (plugin `fabrica`) e `docs/processo.md`.

| | |
|---|---|
| **Status** | Aprovada |
| **Data** | 07/12/2026 |
| **Requisitos** | RF-REL-01 e RF-REL-02 (novos, 07/12); RF-DAS-03, RF-APT-01, RF-APT-03, RF-CTR-05, RF-CTR-06, RF-CLI-06, RF-CLI-07, RF-USR-03, RF-EMP-02, RF-POR-04, RF-POR-07, RNF-SEG-01, RNF-SEG-02, RNF-SEG-03, RNF-SEG-05, RNF-DES-01, RNF-LOC-01 (já existentes, tocados) |
| **ADRs** | 0001, 0002, 0004, 0015, 0017 |
| **Issue** | #209 |
| **Design** | [design.md](design.md) |

## 1. Objetivo

Quem gerencia o prestador vê, num período, quanto tempo a equipe apontou, agrupado por pessoa, por cliente ou por contrato, separando o faturável do não faturável, e enxerga de uma vez os contratos que passaram da franquia do mês ou do saldo do banco de horas; e leva o mesmo relatório para uma planilha (CSV).

## 2. Cenários de aceite

Termos usados nos cenários:

- **Relatório**: a leitura interna das horas do período, na tela "Relatório de horas" e na exportação CSV. Só a equipe; o portal não tem relatório.
- **Período**: `de` e `até`, datas civis comparadas com a data do apontamento (sem fuso, read side §2), as duas inclusive. Padrão: o mês corrente no fuso da empresa, como o Panorama (contrato §11).
- **Apontamentos do período**: os da empresa com data no período que passam nos filtros. Ninguém aponta pelo relatório: ele só lê (por isso não há `If-Match` nem `409` neste marco).
- **Agrupamento**: a dimensão escolhida para as linhas: **pessoa** (quem apontou), **cliente** ou **contrato** (o congelado no apontamento, ADR 0004). Um agrupamento por vez (pergunta 3).
- **Linha**: um grupo, com o **total**, o **faturável** e o **não faturável**, sempre em minutos inteiros (ADR 0004); a tela formata em horas e minutos.
- **Contratado** e **passou**: no agrupamento por contrato, a comparação com o consumo do contrato do read side §3, com os mesmos números do `GET /contratos/{id}/consumo`. MENSAL_FIXO com franquia: por mês civil (franquia + ajustes do mês × consumido do mês, pergunta 4). BANCO_HORAS: saldo acumulado até o `até` ou até hoje, o que vier antes; igual ao do consumo do contrato daquele mês quando o `até` é o último dia do mês. O contrato **passou** quando o saldo fica negativo. AVULSO e MENSAL_FIXO sem franquia não têm contratado.
- **Responsável**: o responsável interno do cliente (RF-CLI-06), como no filtro da lista de clientes (pergunta 2).
- **Só leitura**: empresa VENCIDA ou CANCELADA (RF-EMP-02).
- "Pergunta N" aponta para a seção 4; enquanto o G2 não decide, os cenários seguem a recomendação. Rotas, nomes de campo, formato da resposta, colunas exatas do CSV e consultas ficam para o design.

### Período e totais (F16a)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F16-01 | empresa com apontamentos em vários meses | alguém com `apontamento.ver` pede o relatório sem informar o período | o período é o mês corrente no fuso da empresa: entram os apontamentos do primeiro ao último dia dele, e a resposta diz o `de` e o `até` usados | `RelatorioHorasTests.Relatorio_SemPeriodo_MesCorrenteComTotaisDasLinhas`; `LeituraRelatorioHorasTests.ObterAsync_SemPeriodo_MesCorrenteNoFusoDaEmpresa`, `ObterAsync_SemPeriodo_ViradaDoMesNoFusoDaEmpresa` |
| F16-02 | apontamentos no dia `de`, no dia `até`, na véspera de `de` e no dia seguinte a `até` | pede o relatório desse período | entram os de `de` e de `até`; os da véspera e do dia seguinte ficam fora | `ConsultasRelatorioHorasTests.SomarAsync_BordasDoPeriodo_EntramDeEAteEFicamForaVesperaEDiaSeguinte`; `RelatorioHorasTests.Relatorio_PeriodoDe366Dias_EntramAsBordasEFicamForaOsVizinhos`; `LeituraRelatorioHorasTests.ObterAsync_PeriodoInformado_PassaDeEAteInclusivosAConsulta` |
| F16-03 | apontamentos faturáveis e não faturáveis no período | pede o relatório | cada linha traz o total, o faturável e o não faturável em minutos inteiros, com total = faturável + não faturável | `ConsultasRelatorioHorasTests.SomarAsync_FaturavelENaoFaturavel_SeparadosPorLinha`; `LeituraRelatorioHorasTests.ObterAsync_FaturavelENaoFaturavel_TotalDaLinhaEhASoma`; `RelatorioHorasTests.Relatorio_SemPeriodo_MesCorrenteComTotaisDasLinhas` |
| F16-04 | qualquer agrupamento e filtros | pede o relatório | o total geral (total, faturável e não faturável) é a soma das linhas e é igual à soma das durações dos apontamentos do período que passam nos filtros: nenhum apontamento conta duas vezes nem fica fora (read side §1, explicabilidade) | `ConsultasRelatorioHorasTests.SomarAsync_QualquerAgrupamento_SomaDasLinhasIgualASomaDiretaDosApontamentos` (pessoa e cliente), `SomarAsync_FiltrosCombinados_SoOQuePassaEmTodos` (com filtros); `ConsultasRelatorioHorasContratoTests.SomarAsync_PorContratoComFiltroDeCliente_SomaDasLinhasIgualASomaDireta` (contrato); `LeituraRelatorioHorasTests.ObterAsync_VariasLinhas_TotalGeralEhASomaDasLinhasNaOrdemDaConsulta` |
| F16-05 | período sem nenhum apontamento | pede o relatório | responde sem linhas e com os totais em zero; não é erro | `RelatorioHorasTests.Relatorio_PeriodoSemApontamentos_SemLinhasETotaisZero`; `LeituraRelatorioHorasTests.ObterAsync_SemApontamentos_SemLinhasETotaisZero` |
| F16-06 | um apontamento do período que foi editado (data movida para fora do período, ou duração alterada) e outro excluído | pede o relatório de novo | o relatório reflete o estado atual: o movido e o excluído saem, a duração nova conta | `RelatorioHorasTests.Relatorio_ApontamentoEditadoOuExcluido_RefleteOEstadoAtual` |
| F16-07 | período de exatamente 366 dias | pede o relatório | responde normalmente | `RelatorioHorasTests.Relatorio_PeriodoDe366Dias_EntramAsBordasEFicamForaOsVizinhos`; `LeituraRelatorioHorasTests.ObterAsync_Periodo366Dias_Responde` |
| F16-08 | período de mais de 366 dias | pede o relatório | `400 validacao` com o erro em `errors.ate`; nada é calculado | `RelatorioHorasTests.Relatorio_ParametroInvalido_400ComErroNoCampo`; `LeituraRelatorioHorasTests.ObterAsync_PeriodoAcimaDe366Dias_ErroEmAteSemConsultar`, `ObterAsync_SoDeHaMaisDeUmAno_ErroEmAte` |
| F16-09 | `de` depois de `até` | pede o relatório | `400 validacao` com o erro em `errors.ate` | `RelatorioHorasTests.Relatorio_ParametroInvalido_400ComErroNoCampo`; `LeituraRelatorioHorasTests.ObterAsync_DeDepoisDeAte_ErroEmAte` |
| F16-10 | `de` ou `até` que não é uma data válida (ex.: `2026-02-30`, texto) | pede o relatório | `400 validacao` com o erro no campo da data inválida (`errors.de` ou `errors.ate`) | `RelatorioHorasTests.Relatorio_ParametroInvalido_400ComErroNoCampo`; `LeituraRelatorioHorasTests.ObterAsync_DataInvalida_ErroNoCampoDaData` |
| F16-11 | agrupamento que não é pessoa, cliente nem contrato | pede o relatório | `400 validacao` com o erro em `errors.agrupamento` | `RelatorioHorasTests.Relatorio_ParametroInvalido_400ComErroNoCampo`; `LeituraRelatorioHorasTests.ObterAsync_AgrupamentoDesconhecido_ErroEmAgrupamento`, `ObterAsync_AgrupamentoSemDiferenciarMaiusculas_Aceita` |

### Agrupamento (F16a; F16-16 a F16-18 no F16d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F16-12 | três pessoas com apontamentos no período | agrupa por pessoa | uma linha por pessoa que apontou, com o nome dela; as linhas vêm do maior total para o menor, e o empate pelo nome | `ConsultasRelatorioHorasTests.SomarAsync_PorPessoa_MaiorTotalPrimeiroEEmpatePeloNome`, `SomarAsync_PorPessoa_EmpateNoTotalEntreMesmoNomeEPeloNome_DepoisPeloId`; `RelatorioHorasTests.Relatorio_PorPessoa_UmaLinhaPorPessoaDoMaiorTotalParaOMenor` |
| F16-13 | pessoa que saiu da equipe, com apontamentos no período | agrupa por pessoa | ela aparece com o nome e as horas dela contam no total | `ConsultasRelatorioHorasTests.SomarAsync_PessoaSemVinculoNaEmpresa_ApareceComONomeEConta`; `RelatorioHorasTests.Relatorio_PessoaQueSaiuDaEquipe_ApareceComONomeEAsHorasContam` |
| F16-14 | apontamentos de dois clientes, um deles inativo | agrupa por cliente | uma linha por cliente, com o nome; o cliente inativo aparece como os demais; mesma ordem do F16-12 | `ConsultasRelatorioHorasTests.SomarAsync_PorCliente_ClienteInativoComoOsDemaisNaMesmaOrdem`, `SomarAsync_PorCliente_EmpateNoTotalEntreMesmoNome_DesempataPeloId`; `RelatorioHorasTests.Relatorio_PorCliente_ClienteInativoComoOsDemaisESemCliente` |
| F16-15 | apontamento de tarefa sem cliente (tarefa avulsa) | agrupa por cliente | as horas dele vão numa linha "Sem cliente" | `ConsultasRelatorioHorasTests.SomarAsync_PorCliente_TarefaAvulsaNaLinhaSemCliente`, `SomarAsync_SemClienteEmpatado_OrdenaPeloRotulo`; `RelatorioHorasTests.Relatorio_PorCliente_ClienteInativoComoOsDemaisESemCliente`; `LeituraRelatorioHorasTests.ObterAsync_PorCliente_LinhaDoClienteESemCliente` |
| F16-16 | apontamentos de dois contratos do mesmo cliente | agrupa por contrato | uma linha por contrato, identificado pelo cliente, pelo tipo e pelo início da vigência; mesma ordem do F16-12 | `RelatorioHorasContratoTests.Relatorio_PorContrato_UmaLinhaPorContratoESemContratoDoClienteESemCliente`; `ConsultasRelatorioHorasContratoTests.SomarAsync_PorContrato_UmaLinhaPorContratoESemContratoDoClienteESemCliente`, `SomarAsync_EmpateNoTotalDoMesmoCliente_InicioMaisRecentePrimeiroESemContratoDepois`; `LeituraRelatorioHorasTests.ObterAsync_PorContrato_LinhaComClienteEContratoESemContratoESemCliente` |
| F16-17 | apontamento avulso (sem contrato, RF-APT-03) de um cliente | agrupa por contrato | as horas dele vão numa linha "Sem contrato" daquele cliente; o apontamento de tarefa sem cliente vai numa linha "Sem cliente" | `RelatorioHorasContratoTests.Relatorio_PorContrato_UmaLinhaPorContratoESemContratoDoClienteESemCliente`; `ConsultasRelatorioHorasContratoTests.SomarAsync_PorContrato_UmaLinhaPorContratoESemContratoDoClienteESemCliente`; `LeituraRelatorioHorasTests.ObterAsync_PorContrato_LinhaComClienteEContratoESemContratoESemCliente` |
| F16-18 | apontamento no período de um contrato hoje SUSPENSO ou ENCERRADO | agrupa por contrato | as horas contam na linha do contrato congelado no apontamento (ADR 0004), como as dos contratos ativos | `RelatorioHorasContratoTests.Relatorio_ContratoHojeSuspensoOuEncerrado_HorasNaLinhaDoContratoCongelado`; `ConsultasRelatorioHorasContratoTests.SomarAsync_ContratoHojeSuspensoOuEncerrado_ContaNoContratoCongelado` |

### Consumido × contratado (F16d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F16-19 | contrato MENSAL_FIXO com franquia e período de um mês civil | agrupa por contrato | a linha traz o consumido, o contratado (franquia + ajustes do mês), o saldo e o percentual do mês, iguais aos do `GET /contratos/{id}/consumo` daquele mês | `RelatorioHorasContratoTests.Relatorio_MensalFixoNumMes_ComparacaoIgualAoConsumoDoContrato` (setembro, fechado, e outubro, corrente, contra o `GET /contratos/{id}/consumo`); `LeituraRelatorioHorasTests.ObterAsync_MensalFixoNumMes_ComparacaoDoMesPeloCalculoConsumo`, `ObterAsync_MensalFixoDentroDaFranquia_NaoPassouComAjusteDoMesNoContratado`; `ConsultasRelatorioHorasContratoTests.SomarComparacaoAsync_MensalFixo_FaturaveisDeCadaMesInteiroSemOsNaoFaturaveis`; `CalculoConsumoTests.ContratadoEConsumidoDoSaldo_MensalFixo_FranquiaMaisAjustesDoMesEConsumidoDoMes` |
| F16-20 | contrato MENSAL_FIXO cujo consumido do mês passa da franquia | agrupa por contrato | a linha vem marcada como "passou", com o saldo negativo e o percentual acima de 100 | `RelatorioHorasContratoTests.Relatorio_MensalFixoNumMes_ComparacaoIgualAoConsumoDoContrato`; `LeituraRelatorioHorasTests.ObterAsync_MensalFixoNumMes_ComparacaoDoMesPeloCalculoConsumo` |
| F16-21 | contrato MENSAL_FIXO com franquia e período que cobre dois ou mais meses | agrupa por contrato | a linha traz a comparação de cada mês civil que o período toca; ela vem marcada como "passou" se algum desses meses passou, e diz qual (pergunta 4) | `RelatorioHorasContratoTests.Relatorio_MensalFixoEmTresMeses_ComparacaoDeCadaMesDaVigencia`, `Relatorio_PeriodoDe13Meses_UmaComparacaoPorMesDaVigencia`; `LeituraRelatorioHorasTests.ObterAsync_MensalFixoEmTresMeses_UmaComparacaoPorMesDaVigenciaEPassouSeAlgumPassou`, `ObterAsync_MensalFixoEncerradoNoMeio_SoOsMesesDaVigencia`, `ObterAsync_MensalFixoSemNenhumMesNaVigencia_ComparacoesVaziasENaoPassou` |
| F16-22 | contrato MENSAL_FIXO com franquia e período de 10 a 20 de outubro | agrupa por contrato | as horas da linha são só as de 10 a 20; a comparação é a de outubro inteiro, igual à do contrato, e a tela diz que é do mês (pergunta 4) | `RelatorioHorasContratoTests.Relatorio_MensalFixoDe10A20DeOutubro_HorasDoPeriodoEComparacaoDoMesInteiro`; `LeituraRelatorioHorasTests.ObterAsync_MensalFixoPeriodoDentroDoMes_ComparaOMesInteiroEAsHorasSaoAsDoPeriodo` (o "é do mês" na tela fica no F16f) |
| F16-23 | contrato BANCO_HORAS | agrupa por contrato | a linha traz o contratado (franquia + ajustes acumulados), o consumido acumulado e o saldo até o `até` (ou até hoje, se o período vai além), e esses números são iguais aos do `GET /contratos/{id}/consumo` daquele mês quando o `até` é o último dia do mês (read side §3.2) | `RelatorioHorasContratoTests.Relatorio_BancoDeHorasComRecarga_AcumuladoIgualAoConsumoDoContrato` (setembro, fechado, e outubro, corrente, contra o `GET /contratos/{id}/consumo`), `Relatorio_BancoDeHorasAteNoMeioDoMes_SaldoAteOAte`; `LeituraRelatorioHorasTests.ObterAsync_BancoDeHoras_SaldoAcumuladoAteOCorte`; `ConsultasRelatorioHorasContratoTests.SomarComparacaoAsync_BancoDeHoras_AcumuladoAteOCorteComAjustes`; `CalculoConsumoTests.ContratadoEConsumidoDoSaldo_BancoDeHoras_FranquiaMaisAjustesAcumuladosEConsumidoAcumulado` |
| F16-24 | contrato BANCO_HORAS com uma recarga (ajuste) dentro do período | agrupa por contrato | o contratado e o saldo incluem a recarga, como no consumo do contrato | `RelatorioHorasContratoTests.Relatorio_BancoDeHorasComRecarga_AcumuladoIgualAoConsumoDoContrato`; `ConsultasRelatorioHorasContratoTests.SomarComparacaoAsync_BancoDeHoras_AcumuladoAteOCorteComAjustes` |
| F16-25 | contrato BANCO_HORAS com o saldo acumulado negativo | agrupa por contrato | a linha vem marcada como "passou", com o saldo negativo | `RelatorioHorasContratoTests.Relatorio_BancoDeHorasNegativo_Passou`; `LeituraRelatorioHorasTests.ObterAsync_BancoDeHorasNegativo_Passou` |
| F16-26 | contrato AVULSO, ou MENSAL_FIXO sem franquia | agrupa por contrato | a linha traz só as horas, sem contratado, saldo nem percentual, e nunca vem marcada como "passou" | `RelatorioHorasContratoTests.Relatorio_AvulsoEMensalSemFranquia_SoAsHorasSemComparacao`; `LeituraRelatorioHorasTests.ObterAsync_AvulsoEMensalSemFranquia_SoAsHorasSemComparacaoNemConsulta`; `CalculoConsumoTests.Contratado_SemSaldo_Nulo` |
| F16-27 | contrato com apontamentos não faturáveis no período | agrupa por contrato | os não faturáveis contam no não faturável da linha e ficam fora do consumido da comparação (RF-CTR-05) | `RelatorioHorasContratoTests.Relatorio_MensalFixoNumMes_ComparacaoIgualAoConsumoDoContrato`; `ConsultasRelatorioHorasContratoTests.SomarComparacaoAsync_MensalFixo_FaturaveisDeCadaMesInteiroSemOsNaoFaturaveis`, `SomarComparacaoAsync_BancoDeHoras_AcumuladoAteOCorteComAjustes` |
| F16-28 | pessoa com `apontamento.ver` e sem `contrato.ver` (papel customizado) | agrupa por contrato | as linhas trazem as horas, sem contratado, saldo, percentual nem a marca "passou" (como o bloco de contratos do Panorama, contrato §11) | `RelatorioHorasContratoTests.Relatorio_SemContratoVer_HorasSemComparacao`; `LeituraRelatorioHorasTests.ObterAsync_SemContratoVer_HorasSemComparacaoNemConsulta` |

### Filtros (F16b)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F16-29 | apontamentos de vários clientes | filtra por um cliente | entram só os apontamentos daquele cliente, em qualquer agrupamento | `RelatorioHorasTests.Relatorio_FiltroPorCliente_SoOsApontamentosDeleEmQualquerAgrupamento`; `ConsultasRelatorioHorasTests.SomarAsync_FiltroPorCliente_SoOsApontamentosDele` (pessoa e cliente); `LeituraRelatorioHorasTests.ObterAsync_FiltroPorCliente_ConfereOClienteEPassaOFiltroAConsulta`; por contrato: `RelatorioHorasContratoTests.Relatorio_PorContratoComFiltroDeClienteEEtiqueta_SoOsContratosDoFiltroComComparacaoDoContrato`, `ConsultasRelatorioHorasContratoTests.SomarAsync_PorContratoComFiltroDeCliente_SomaDasLinhasIgualASomaDireta` |
| F16-30 | cliente de outra empresa, ou que não existe | filtra por ele | `404 nao-encontrado`, sem dizer se existe em outra empresa (RNF-SEG-01) | `RelatorioHorasTests.Relatorio_ClienteDeOutraEmpresaOuInexistente_404IgualSemRevelar`, `Relatorio_ClienteDeOutraEmpresa_403Antes404Antes400`, `Relatorio_ClienteIdMalformadoComOutrosParametrosInvalidos_400SoNoCampoDoCliente`, `Relatorio_FiltroPorClienteInativo_FiltraNormalmente`; `ConsultasRelatorioHorasTests.ClienteExisteAsync_DaEmpresaInativoDeOutraOuInexistente_SoOsDaEmpresa`, `SomarAsync_FiltroPorClienteDeOutraEmpresa_NaoSomaNada`, `SomarAsync_ContextoDeContatoComFiltroDeOutroCliente_NaoSomaNada`; `LeituraRelatorioHorasTests.ObterAsync_ClienteForaDaEmpresa_404SemConsultar`, `ObterAsync_ClienteForaDaEmpresaComParametroInvalido_404AntesDo400`, `ObterAsync_SemApontamentoVerComClienteDeFora_403SemConferirOCliente` |
| F16-31 | clientes com e sem a etiqueta "Varejo" | filtra pela etiqueta "Varejo" | entram só os apontamentos dos clientes com a etiqueta, comparada pela grafia exata, como na lista de clientes (contrato §4.1); os sem cliente ficam fora | `RelatorioHorasTests.Relatorio_FiltroPorEtiqueta_GrafiaExataESemOsSemCliente`, `Relatorio_FiltroPorEtiqueta_AcentoContaEEspacoNasPontasEAparado`, `Relatorio_FiltroPorEtiquetaIgualEmOutraEmpresa_NaoEntra`; `ConsultasRelatorioHorasTests.SomarAsync_FiltroPorEtiqueta_SoClientesComAGrafiaExataESemOsSemCliente`, `SomarAsync_FiltroPorEtiquetaNasDuasEmpresas_CadaEmpresaSoComOsClientesDela` |
| F16-32 | clientes com responsáveis internos diferentes | filtra por um responsável | entram só os apontamentos dos clientes de que ele é o responsável interno, mesmo que ele tenha saído da equipe; os sem cliente ficam fora (pergunta 2) | `RelatorioHorasTests.Relatorio_FiltroPorResponsavelQueSaiuDaEquipe_SoOsClientesDeleESemOsSemCliente`; `ConsultasRelatorioHorasTests.SomarAsync_FiltroPorResponsavel_SoClientesDeleMesmoSemVinculoESemOsSemCliente`, `SomarAsync_FiltroPorResponsavelDeOutraEmpresa_NaoSomaNada` |
| F16-33 | filtros de cliente, etiqueta e responsável juntos | pede o relatório | entram só os apontamentos que passam em todos | `RelatorioHorasTests.Relatorio_FiltrosCombinados_SoOQuePassaEmTodos`; `ConsultasRelatorioHorasTests.SomarAsync_FiltrosCombinados_SoOQuePassaEmTodos`; `LeituraRelatorioHorasTests.ObterAsync_FiltrosCombinados_PassaOsTresAConsultaComAEtiquetaAparada` |
| F16-34 | etiqueta ou responsável que nenhum cliente tem | filtra por ele | responde sem linhas e com os totais em zero, como no F16-05 | `RelatorioHorasTests.Relatorio_EtiquetaOuResponsavelQueNenhumClienteTem_SemLinhasETotaisZero` (etiqueta, responsável inexistente e de outra empresa); `ConsultasRelatorioHorasTests.SomarAsync_EtiquetaOuResponsavelQueNenhumClienteTem_SemLinhas`; `LeituraRelatorioHorasTests.ObterAsync_EtiquetaOuResponsavelSemCliente_VazioSemConferirExistencia` |

### Permissão, isolamento e portal (F16a; F16-36, F16-39, F16-40 e F16-42 no F16e; F16-41 no F16f)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F16-35 | pessoa da equipe sem `apontamento.ver` (papel customizado) | pede o relatório | `403 sem-permissao` | `RelatorioHorasTests.Relatorio_SemApontamentoVer_403`; `LeituraRelatorioHorasTests.ObterAsync_SemApontamentoVer_NegaAntesDeValidar` |
| F16-36 | pessoa da equipe sem `apontamento.ver` | pede a exportação CSV | `403 sem-permissao`; nenhum arquivo | — |
| F16-37 | Membro ou Leitor (papéis padrão, com `apontamento.ver`) | pede o relatório | vê as horas de toda a equipe, como na tela Horas com "Toda a equipe" (pergunta 1) | `RelatorioHorasTests.Relatorio_PapelPadraoComApontamentoVer_VeAsHorasDeTodaAEquipe` (Membro e Leitor) |
| F16-38 | empresas A e B, uma pessoa com vínculo nas duas | pede o relatório em cada uma | em cada empresa só entram os apontamentos, clientes, contratos e pessoas dela; a mesma consulta em A nunca soma nada de B (RNF-SEG-01) | `RelatorioHorasTests.Relatorio_PessoaNasDuasEmpresas_CadaEmpresaSoComOQueEDela`; `ConsultasRelatorioHorasTests.SomarAsync_PessoaNasDuasEmpresas_CadaEmpresaSoSomaOQueEDela`, `SomarAsync_ContextoDeContato_SoOClienteDoContato`; `ConsultasRelatorioHorasContratoTests.SomarAsyncESomarComparacaoAsync_OutraEmpresa_NaoSomamNada`, `SomarComparacaoAsync_ContextoDeContato_SoOClienteDoContato` (contrato); `RelatorioHorasContratoTests.Relatorio_PorContrato_OutraEmpresaNaoEntraNasLinhasNemNaComparacao` |
| F16-39 | contato do portal com conta | chama o relatório ou a exportação | `403`, como em toda rota interna (contrato §1) | — |
| F16-40 | contato numa sessão de link (RF-POR-08) | chama o relatório ou a exportação | `403`; nada é lido | — |
| F16-41 | apontamentos não faturáveis, não visíveis ao cliente e com descrição interna | o contato abre o portal | o portal não tem relatório nem link para ele, e o extrato continua como no RF-POR-07: sem os não faturáveis e sem a descrição interna dos não visíveis (RF-POR-04, RNF-SEG-03) | — |
| F16-42 | empresa só leitura | alguém com `apontamento.ver` pede o relatório e a exportação | os dois respondem normalmente: são leitura (RF-EMP-02) | — |

### Exportação CSV (F16e)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F16-43 | um período, um agrupamento e filtros | exporta em CSV | o arquivo tem as mesmas linhas, na mesma ordem, e o mesmo total geral da tela, numa linha de total no fim | — |
| F16-44 | agrupamento por contrato | exporta em CSV | o arquivo traz a comparação e a marca "passou" de cada contrato, com os mesmos valores da tela (F16-19 a F16-26) | — |
| F16-45 | pessoa sem `contrato.ver` | exporta agrupado por contrato | o arquivo não traz contratado, saldo, percentual nem a marca "passou", como no F16-28 | — |
| F16-46 | qualquer relatório | exporta em CSV | os tempos saem em minutos inteiros e também em horas no formato `hh:mm` (pergunta 5) | — |
| F16-47 | nomes com acentos e cedilha | abre o arquivo no Excel em português | os acentos aparecem certos e cada campo cai na sua coluna: UTF-8 com BOM, separador `;`, cabeçalho em português (pergunta 5) | — |
| F16-48 | cliente ou pessoa cujo nome começa por `=`, `+`, `-` ou `@` | exporta e abre o arquivo numa planilha | a célula mostra o nome como texto; nenhuma fórmula é executada | — |
| F16-49 | nome com `;`, aspas ou quebra de linha | exporta em CSV | o campo sai entre aspas, com as aspas duplicadas, e as colunas das linhas seguintes não se deslocam | — |
| F16-50 | período de 1 a 31 de outubro de 2026 | exporta em CSV | o arquivo se chama `horas-2026-10-01-a-2026-10-31.csv`; nem o nome nem o conteúdo trazem o nome do fornecedor (ADR 0017) | — |
| F16-51 | período inválido (como no F16-08 a F16-10) ou agrupamento inválido | exporta em CSV | o mesmo `400 validacao` da tela, com `errors` no campo; nenhum arquivo | — |

### Tela (F16f)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F16-52 | pessoa com `apontamento.ver` | abre o menu | vê "Relatório de horas" no grupo de acompanhamento, ao lado de Horas trabalhadas e Panorama (pergunta 6); sem `apontamento.ver`, não vê | — |
| F16-53 | relatório aberto | troca o período, o agrupamento ou um filtro | o endereço guarda as escolhas: recarregar a página ou abrir o mesmo endereço mostra o mesmo relatório, como nas telas Horas e Panorama | — |
| F16-54 | agrupamento por contrato com um contrato que passou | abre a tela | a linha dele aparece destacada, com o saldo negativo em horas e minutos, e o que não passou não tem destaque | — |
| F16-55 | qualquer relatório | abre a tela | os tempos aparecem em horas e minutos (como na tela Horas), calculados dos minutos inteiros da resposta | — |
| F16-56 | pessoa com `apontamento.ver` e sem `cliente.ver` | abre a tela | os filtros de cliente, etiqueta e responsável não aparecem; o relatório sem filtro funciona | — |
| F16-57 | pessoa com `apontamento.ver` e `dashboard.ver` | no Panorama, usa o atalho do bloco de horas | abre o relatório com o mesmo período do Panorama (pergunta 6) | — |
| F16-58 | período sem apontamentos | abre a tela | vê um estado vazio que explica que não há horas no período, e a exportação continua disponível com os totais em zero | — |

### Desempenho (F16e)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F16-59 | empresa com ~200 mil apontamentos e período de 366 dias | pede o relatório em cada agrupamento, ou a exportação | p95 abaixo de 800 ms (RNF-DES-01) | — |

## 3. Fora de escopo

- Gráficos das horas (barras, linhas, comparação entre períodos): é o #185; o relatório entrega os números e a tabela.
- Projeção do contrato ("no ritmo atual, o banco acaba dia 18") e relatório mensal de prestação de contas em PDF por cliente: v2 (ERS §1.2, estratégia §8). O CSV é interno, não é a prestação de contas ao cliente; para o cliente continua o extrato do portal (RF-POR-07).
- Relatório no portal do cliente.
- Valor em dinheiro (preço da hora, faturamento, custo por pessoa) e NFS-e: v2/v3 (estratégia §8.1).
- Mudar o que o Membro e o Leitor veem nas telas que já existem (Horas, Panorama, `GET /apontamentos`), a menos que o G2 escolha outra opção na pergunta 1.
- Lista detalhada dos apontamentos no relatório (a tela Horas já lista por semana e pessoa) e exportação de cada apontamento, a menos que o G2 escolha essa opção na pergunta 5.
- Agrupamento em dois níveis (ex.: pessoa › cliente), a menos que o G2 escolha essa opção na pergunta 3.
- Exportação em outros formatos (XLSX, PDF) e envio agendado do relatório por e-mail.
- Pró-rata da franquia em mês de vigência parcial: continua cheia (read side §3.1).
- Contratos sem apontamento no período: não aparecem no agrupamento por contrato, mesmo com o banco de horas negativo; o consumo deles segue no Panorama e na tela do contrato.

## 4. Perguntas ao Daniel (G2)

1. **Quem vê as horas dos outros.** Hoje todo papel com `apontamento.ver` (Dono, Membro e Leitor, por padrão) já vê as horas de toda a equipe na tela Horas e no `GET /apontamentos`, e o Panorama mostra as horas por cliente. Recomendo **usar o mesmo `apontamento.ver` no relatório** (F16-35 a F16-37), com a comparação de contrato só para quem tem `contrato.ver` (F16-28): uma permissão nova só para o relatório não esconderia nada que a tela Horas já mostra. Opções: (a) permissão nova `apontamento.ver_equipe` (ou `relatorio.horas`), só do Dono por padrão, e sem ela a pessoa vê só as próprias horas, **também** na tela Horas e no `GET /apontamentos` (muda o que o Membro e o Leitor veem hoje; mexe no catálogo de permissões da segurança §3.1 e nos papéis padrão); (b) permissão nova só para o relatório, deixando a tela Horas como está.
2. **"Responsável" no filtro e etiqueta.** Recomendo **responsável = o responsável interno do cliente** (RF-CLI-06) e **uma etiqueta por vez**, com a grafia exata, como os dois filtros da lista de clientes (RF-CLI-06 e RF-CLI-07; F16-31 e F16-32). Quem apontou já é o agrupamento por pessoa. Opções: (a) responsável = quem apontou (filtro por pessoa); (b) os dois filtros, responsável do cliente e pessoa; (c) várias etiquetas, com "qualquer uma" ou "todas".
3. **Agrupamento.** Recomendo **um agrupamento por vez** (pessoa, cliente ou contrato; F16-12 a F16-18): é a tabela que cabe na tela do celular e num CSV simples. Opções: dois níveis (pessoa › cliente, cliente › contrato, cliente › pessoa), com subtotal por grupo; os três agrupamentos na mesma tela, em abas.
4. **Consumido × contratado em período que não é um mês.** A franquia do MENSAL_FIXO é mensal e não acumula (read side §3.1). Recomendo **comparar por mês civil inteiro**, com os números do consumo do contrato, mostrando cada mês que o período toca e marcando o contrato que passou em algum deles (F16-21, F16-22); as horas da linha continuam só as do período. No BANCO_HORAS, o saldo acumulado até o fim do período ou até hoje (F16-23). Opções: (a) o período do relatório só por meses inteiros (de um mês a outro), sem datas livres; (b) franquia proporcional aos dias do período (contraria a franquia cheia do read side §3.1 e dá números diferentes da tela do contrato); (c) comparar só o mês de `até`.
5. **Conteúdo e formato do CSV.** Recomendo **exportar a tabela agrupada que está na tela** (F16-43), com os tempos em minutos inteiros (somáveis) e em `hh:mm` (legíveis), em UTF-8 com BOM, separador `;` e cabeçalho em português, que abre direto no Excel em português (F16-46, F16-47). Opções: (a) exportar também, ou só, a lista de apontamentos do período (data, pessoa, cliente, contrato, tarefa, solicitação, descrição, faturável, minutos), para quem monta a própria tabela dinâmica; (b) tempo só em minutos, ou só em horas decimais (`12,5`); (c) separador `,` (padrão internacional, mas o Excel em português abre tudo numa coluna).
6. **Onde fica a tela.** Recomendo **um item "Relatório de horas" no grupo de acompanhamento do menu** (F16-52), mais um atalho no bloco de horas do Panorama com o mesmo período (F16-57). Opções: uma aba dentro da tela Horas trabalhadas; só o atalho do Panorama (aí só quem tem `dashboard.ver` chega a ele).

# F16a — notas do testador (etapa 5)

07/12/2026. Cenários F16-01 a F16-15, F16-35, F16-37 e F16-38 conferidos contra o "então". Nenhum defeito de código.

## Testes acrescentados

- `LeituraRelatorioHorasTests.ObterAsync_SemPeriodo_ViradaDoMesNoFusoDaEmpresa` (F16-01): relógio fixo nos dois lados da meia-noite de Brasília (31/10 23:59:59 e 01/11 00:00), virada do ano e fevereiro bissexto.
- `ConsultasRelatorioHorasTests.SomarAsync_QualquerAgrupamento_...` (F16-04): agora com apontamentos de outra empresa (mesma pessoa, dentro do período) no banco; a soma das linhas continua igual à soma direta.
- `SomarAsync_PorPessoa_EmpateNoTotalEntreMesmoNomeEPeloNome_DepoisPeloId` (F16-12) e `SomarAsync_PorCliente_EmpateNoTotalEntreMesmoNome_DesempataPeloId` (F16-14): empate no total, no nome e, por fim, pelo Id.
- `RelatorioHorasTests.Relatorio_ParametroInvalido_400ComErroNoCampo`: caso `agrupamento=CONTRATO` (premissa do desenvolvedor: 400 em `errors.agrupamento` até o F16d).

## Ressalvas

- Ordem pelo Id no SQL é a do `uuid` do Postgres (bytes); o teste compara com a forma textual minúscula, que coincide.
- F16-39, F16-40, F16-36 e F16-42 ficam para o F16e (rota CSV e sessão de link); o 403 do contato na rota JSON já tem teste.

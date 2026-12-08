# F16c — notas do testador (etapa 5)

08/12/2026. Refatoração sem cenário da spec (D2). Parecer: aprovado.

- `git diff HEAD --stat -- tests/` vazio: nenhum teste existente alterado; só o `CalculoConsumoTests.cs` (novo).
- Comparação com o `ConsultasContrato` de HEAD: Mensal, BancoDeHoras, Percentual e o ramo AVULSO/desconhecido são idênticos linha a linha; única mudança é `franquia + ajustes` virar a variável `contratado` (mesmo valor). `PeriodoFechado` segue na consulta. Sem diferença de comportamento.
- Lista das notas confere: os testes de integração, funcionais e de alerta citados exercitam MENSAL_FIXO com e sem franquia, excedente, BANCO_HORAS acumulado, AVULSO, `PeriodoFechado` e percentual. Não rodei os de integração/funcionais (precisam do Postgres via Docker).
- Testes acrescentados em `CalculoConsumoTests`: ajuste negativo maior e menor que a franquia (mensal), franquia zero com consumo, BANCO_HORAS com ajuste negativo maior que a franquia e sem consumo, `PeriodoFechado` falso/identificação para os três tipos, somas nulas, limite de int no percentual.
- Ressalva menor: o ramo "tipo desconhecido cai no AVULSO" não tem teste (o enum só tem três valores).

# F19l — notas do desenvolvedor (etapa 4, 21/12/2026)

API da evolução do consumo do contrato (design D6): `GET /contratos/{id}/evolucao?ate=yyyy-MM`. Cenários F19-76, F19-80 e F19-104.

## Premissas (decisões técnicas sem portão)

1. **Forma da resposta.** `EvolucaoConsumoDto { contratoId, tipo, ate, meses }`, com `meses` uma lista de `ConsumoContratoDto`, o mesmo DTO do `/consumo`. Assim "cada mês igual ao `/consumo` daquele mês" vale por construção, e o teste funcional compara o JSON de cada mês com o da outra rota, campo a campo. `ate` volta na resposta (o mês usado, inclusive o padrão), para a tela saber qual mês foi lido sem calcular o fuso.
2. **Onde fica cada parte.** Infrastructure, `ConsultasContrato.SomasEvolucaoAsync` (método novo em `IConsultasContrato`): lê o contrato pelos filtros globais e faz as duas consultas agrupadas por mês (apontamentos e ajustes) pelo `ConsultaSql`, sem nenhuma conta. Application, `Contratos/LeituraEvolucaoConsumo`: permissão, `ate`, o mês padrão (pelo `RelogioDoTenant`), a janela, a vigência, os acumulados e o `CalculoConsumo` de cada mês. Api: a rota no grupo de contratos, com `contrato.ver`. O Domain não mudou.
3. **Acumulado sem uma consulta por mês.** O `ConsumoAsync` soma o acumulado do banco de horas até `min(fim do mês, hoje)`. As consultas agrupadas trazem, por mês, também a soma "até hoje" (`FILTER (WHERE data <= hoje)`), de qualquer data até o fim de `ate`; o acumulado do mês `m` é a soma dessas parcelas dos meses ≤ `m`. É o mesmo corte (cada dia ≤ `m.fim` e ≤ hoje) e por isso os números batem também no mês corrente e nos seguintes. A soma dos meses fica na `LeituraEvolucaoConsumo` (é soma, não conta de consumo); saldo, percentual e contratado continuam só no `CalculoConsumo`. Os acumulados são calculados para todos os tipos, como o `ConsumoAsync` faz; o `CalculoConsumo` só os usa no banco de horas.
4. **Mês na vigência:** o que tem algum dia dentro dela (o mês do início e o do fim contam), a mesma regra da comparação do relatório de horas (`NaVigencia` do F16d) e da franquia cheia no mês parcial (read side §3.1). Janela toda fora da vigência (antes do início ou depois do fim) → `200` com `meses: []`, sem erro: o cenário pede só os meses da vigência, e o erro ficaria para um caso que a tela não provoca.
5. **Ordem das recusas:** `403` (filtro da rota e `Exigir` na Application) → `400` em `errors.ate` (sem ler nada) → `404`. Parâmetro antes da leitura, como as rotas `.csv` (contrato §1). Contrato que não existe e `ate` inválido ao mesmo tempo → `400`.
6. **Formato aceito de `ate`:** exatamente `yyyy-MM` (aparado), pelo `DateOnly.TryParseExact`: `2026-1`, `2026-13`, `2026-00`, `0000-01`, `13/2026`, `2026-10-01` e `abc` → `400`. Mensagem: "Mês inválido: use o formato aaaa-mm, como 2026-09." O `/consumo` continua com a recusa dele (`400` sem campo), fora do escopo.
7. **Bordas do calendário.** `ate` em `0001-01` a `0001-11` → a janela começa em `0001-01`; `9999-12` → não pede o mês seguinte. Sem isso, a conta do mês daria `500`. Teste de unidade.
8. **Sem índice novo.** As duas consultas filtram por `(tenant_id, contrato_id, data <= fim)`, no prefixo dos índices de `apontamentos` e `ajustes_saldo` (read side §3.5 e §9). Não medi desempenho: um contrato tem, no máximo, alguns milhares de apontamentos, e o cenário não pede medida.
9. **Os três dublês de `IConsultasContrato`** nos testes de unidade (`ConversaoTriagemEmailTests`, `ComandosEntradaEmailTests`, `AberturaPeloContatoTests`) ganharam o método novo, com `NotSupportedException`, só para compilar. Nenhum teste mudou de comportamento.

## Testes

- Unidade: `Application.UnitTests/Contratos/LeituraEvolucaoConsumoTests` (janela, vigência, mês padrão no fuso, `ate` inválido, `404`, `403`, a conta pelo `CalculoConsumo` nos três tipos, acumulado desde antes da janela e cortado em hoje, bordas do calendário).
- Integração: `Infrastructure.IntegrationTests/EvolucaoConsumoTests` (cada mês igual ao `ConsumoAsync` no banco de horas com recargas, apontamento depois de hoje e ajuste negativo, no mensal fixo com mês fechado e no avulso; vigência curta e encerrada; outro tenant e contato de outro cliente → nulo; somas só até o último mês e só do contrato).
- Funcionais: `Api.FunctionalTests/EvolucaoConsumoContratoTests` (F19-76 rota com rota; F19-80 de outra empresa e inexistente; F19-104; `403` sem `contrato.ver` antes de validar e de procurar; o Leitor lê; o contato do portal recebe `403`).

## Documentos

Contrato §5 (rota, exemplo, regras e ordem das recusas); OpenAPI `interno.json` e `apps/web/src/shared/api/interno.d.ts` regerados; read side §3 (introdução e §3.6 nova) e §11 (bordas da evolução); segurança §3.1 (sem permissão nova, portal `403`, `404`); convenções §1 ("Consumo do contrato numa fórmula só" cita a evolução); spec, coluna Teste do F19-76, F19-80 e F19-104.

## Fica para depois

- A tela (F19m): o `EvolucaoConsumo` com `lazy()`, a chave `['contratos', id, 'evolucao', ate]` e a invalidação pelos sinais do consumo.

# F16d — notas do desenvolvedor (etapa 4)

08/12/2026. Branch `feat/F16d-contratos-relatorio`, a partir de 752995e (main com o F16a, o F16b e o F16c). Cenários F16-16 a F16-28.

## O que mudou

- Application: `AgrupamentoHoras.Contrato`; mensagem "Agrupe por pessoa, cliente ou contrato."; `RelatorioHorasDto.ComparacaoVisivel`; `LinhaRelatorioHorasDto` com `Contrato` (`ContratoDaLinhaDto`: id, tipo, início), `Passou` e `Comparacoes` (`ComparacaoContratoDto`, `ReferenciaComparacao` `MES`/`ACUMULADO`); `SomaHorasGrupo` com o `ContratoDaSoma` opcional (tipo, vigência e franquia); `IConsultasRelatorioHoras.SomarComparacaoAsync` e os tipos das somas (`SomasComparacao`, `SomaConsumoMes`, `SomaConsumoAcumulado`). `CalculoConsumo` ganhou `Contratado` e `ConsumidoDoSaldo`, para o contratado e o consumido da comparação também saírem da função (convenções §1); nenhuma conta existente mudou.
- Infrastructure: `ConsultasRelatorioHoras.PorContratoAsync` (agrupa por `contrato_id` e, sem contrato, por cliente) e `SomarComparacaoAsync` (duas consultas, apontamentos e ajustes, por `(contrato_id, mês)` só para os contratos das linhas).
- Api: nenhuma mudança de código (a rota já repassa o texto do `agrupamento`); OpenAPI e tipos do SPA regerados.
- Testes que esperavam `400` para `CONTRATO` (premissa do F16a): o `InlineData("?agrupamento=CONTRATO")` de `RelatorioHorasTests.Relatorio_ParametroInvalido_400ComErroNoCampo` e o `InlineData("CONTRATO")` de `LeituraRelatorioHorasTests.ObterAsync_AgrupamentoDesconhecido_ErroEmAgrupamento` saíram; `contrato` entrou no `ObterAsync_AgrupamentoSemDiferenciarMaiusculas_Aceita`, e o teste do agrupamento desconhecido confere a mensagem nova. O falso `ConsultasFalsas` ganhou o método novo da interface.

## Premissas (decisões técnicas sem portão)

1. **`comparacaoVisivel` só no agrupamento por contrato.** É verdadeiro quando a resposta traz a comparação: agrupamento `CONTRATO` **e** `contrato.ver`. Em `PESSOA` e `CLIENTE` vem falso mesmo com `contrato.ver`, porque ali não há comparação nenhuma; a tela só olha o campo no agrupamento por contrato. Sem `contrato.ver`, as somas da comparação nem são consultadas.
2. **Cliente da linha do contrato.** A linha leva o cliente **do contrato** (`coalesce(k.cliente_id, a.cliente_id)`), para um contrato nunca virar duas linhas; na prática é o mesmo cliente do apontamento (a solicitação só aceita contrato do próprio cliente). Os filtros continuam pelo `cliente_id` do apontamento, como no F16b.
3. **Ordem no agrupamento por contrato.** `total` desc → nome do cliente ("Sem cliente" pelo rótulo) → início da vigência desc com `NULLS LAST` ("Sem contrato" depois dos contratos daquele cliente) → `contrato_id` → cliente. É a leitura do design §1.2 ("no contrato, o nome do cliente, depois o início da vigência desc, depois o Id"); para a linha "Sem contrato" o "rótulo como nome" fica só no front, porque ela já tem o nome do cliente.
4. **Meses da comparação do MENSAL_FIXO.** Todos os meses civis de `mes(de)` a `mes(ate)` com algum dia na vigência de hoje (`vigencia_inicio`/`vigencia_fim`; o encerramento grava o fim). Mês sem horas compara com zero (saldo = franquia), como o consumo do contrato daquele mês. Mês futuro dentro do período (período que vai além de hoje) também entra, com o que já houver apontado, igual ao `GET /contratos/{id}/consumo` daquele mês. A franquia é a de hoje (o contrato não guarda histórico de franquia; o consumo do contrato faz o mesmo).
5. **MENSAL_FIXO com franquia sem nenhum mês na vigência** (apontamentos fora da vigência, caso de dado antigo): `comparacoes: []` e `passou: false`, em vez de nulos, porque o contrato tem contratado; não há cenário para isso.
6. **BANCO_HORAS.** Uma comparação `ACUMULADO` com `ate` = `min(ate, hoje)` (D3 (a)); consumido e ajustes com data até o corte, sem limite inferior, exatamente como o `ConsumoAsync` (que soma `data <= corte` sem olhar o início da vigência). O `CalculoConsumo` recebe o mês do corte como período (só identifica o DTO; não entra em conta). Sem franquia, conta 0, como no consumo do contrato.
7. **Consultas da comparação.** Uma por tabela (apontamentos e `ajustes_saldo`), com dois arrays de ids (`mensais` e `bancos`), cada um com a sua janela: mensais em `[primeiro dia de mes(de), último dia de mes(ate)]`, bancos em `data <= corte`. Agrupam por `(contrato_id, date_trunc('month', data::timestamp))` e a Infrastructure junta as linhas de cada mês e soma o acumulado dos bancos. Sem contrato comparável, nada é consultado. O recorte do contato (`e.ClienteId`) vai nas duas, por defesa, como nas outras consultas do relatório.
8. **Contratado e consumido da comparação** saem do `CalculoConsumo` (`Contratado` = franquia + ajustes do DTO quando há saldo; `ConsumidoDoSaldo` = acumulado no banco, do mês nos demais), para a regra "nenhuma conta fora da função" valer também para esses dois números. `percentual` vem do mesmo DTO (nulo com contratado ≤ 0).
9. **Mês na resposta como texto `yyyy-MM`.** O `MesReferencia` aparece no OpenAPI como esquema vazio (`{}`); o campo `mes` é `string` com o mesmo formato do conversor da API, para o tipo do SPA sair útil.

## Desempenho

A consulta do relatório ganhou o agrupamento por contrato (join com `contratos`) e duas consultas de comparação no índice `(tenant_id, contrato_id, data)`. A categoria `Desempenho` (convenção §6, D7) ainda não existe: vem no F16e, que mede os três agrupamentos com a comparação.

## Fora deste PR (conferido)

- CSV, contato e sessão de link nas duas rotas, só leitura e desempenho (F16e); tela, destaque, sublinhas dos meses e o "é do mês" do F16-22 na tela (F16f).
- BPMN: nenhum passo, papel ou status mudou. Domínio, migrations e `portal.json`/`operacao.json`: sem mudança.

## Rodada 1 (revisor, aprovado com ressalvas)

1. Premissas 4 e 5 e os meses futuros registrados no contrato §11g (com o caso `comparacoes: []` citado no exemplo) e no read side §6b.
2. `passou` saiu da `LeituraRelatorioHoras` para `CalculoConsumo.Passou(consumo)` (saldo < 0; sem saldo, falso), com o teste de unidade `CalculoConsumoTests.Passou_SaldoNegativo_SoQuandoHaSaldoAbaixoDeZero`.
3. O agrupamento em memória do `SomarComparacaoAsync` fica como está; o F16e mede.

Nenhum teste do testador foi alterado. DTO e OpenAPI não mudaram.

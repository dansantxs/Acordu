# F16e — notas do desenvolvedor (etapa 4)

08/12/2026. Branch `feat/F16e-csv-relatorio`, a partir de a16b74d (main com o F16a ao F16d). Cenários F16-36, F16-39, F16-40, F16-42 a F16-51 e F16-59.

## O que mudou

- Application: `Relatorios/EscritorCsv` (genérico, puro, sem pacote: `Texto` com apóstrofo contra fórmula e citação RFC 4180, `Valor` e `Numero` só com citação, `HorasEMinutos`, BOM em `ParaBytes`) e `Relatorios/CsvRelatorioHoras` (colunas por agrupamento, comparação só com `comparacaoVisivel`, sublinhas dos meses do D4, linha "Total", nome do arquivo), os dois sobre o `RelatorioHorasDto` da tela.
- Api: `GET /relatorios/horas.csv` em `RelatoriosEndpoints`, com a mesma política (`apontamento.ver`) e a mesma `LeituraRelatorioHoras`: as exceções (`403`, `404`, `400`) saem em Problem Details pelo tratamento de sempre, antes de qualquer byte. `Results.File` com `text/csv; charset=utf-8` e o nome do arquivo (`Content-Disposition: attachment`), `Cache-Control: no-store`. OpenAPI (`text/csv`, `string`) e tipos do SPA regerados.
- Infrastructure: nenhuma mudança de código.
- Testes: unidade (`EscritorCsvTests`, `CsvRelatorioHorasTests`), funcionais (`RelatorioHorasCsvTests`: as duas rotas para contato, sessão de link e só leitura; CSV contra a tela), integração (`PlanoRelatorioHorasTests`, no `dotnet test`; `DesempenhoRelatorioHorasTests`, categoria `Desempenho`), mais `FatoDeDesempenhoAttribute` e `SemeaduraRelatorioHoras`.
- Documentos: contrato §11g (rota, formato, colunas, linhas, nome), segurança §3.1 (nota) e §6 (exportação: fórmula, `no-store`, sem portal), read side §6b (a leitura serve as duas rotas) e §9 (os dois testes de desempenho e como rodar), deploy-ci §3 (a categoria `Desempenho` fora de "todos os testes"), convenções §6 (onde fica o atributo e que ele já leva o trait), coluna Teste da spec.

## Premissas (decisões técnicas sem portão)

1. **Cabeçalho e rótulos.** Colunas `Pessoa` | `Cliente` | `Cliente`, `Contrato`, `Início da vigência`; tempos como `Total (min)` e `Total (hh:mm)` (o mesmo para Faturável, Não faturável, Contratado, Consumido e Saldo); `Comparação`, `Percentual`, `Passou`. O contrato é identificado pelo tipo em texto (`Mensal fixo`, `Banco de horas`, `Avulso`), como a tela; "Sem contrato" na coluna `Contrato` da linha avulsa do cliente; na linha "Sem cliente", `Contrato` e `Início` vazios.
2. **Datas no arquivo em `dd/mm/aaaa`** (início da vigência e o "Até" da comparação), e o mês como `Mês 10/2026`, num campo de texto com o prefixo, para o Excel não converter o mês num dia. O `de`/`ate` do período fica no nome do arquivo (`yyyy-MM-dd`, contrato §11g). Formato pela cultura invariante (sem depender do ICU da imagem).
3. **Coluna `Comparação`** junta a referência e a data ("Mês 10/2026" ou "Até 06/10/2026"), em vez de duas colunas, porque cada linha tem uma ou outra (D5: "Mês ou 'Até' da comparação").
4. **Sublinhas dos meses (D4) repetem o grupo** (cliente, contrato e início), com as seis colunas de horas vazias: na planilha, cada linha se explica sozinha quando alguém filtra ou ordena, e somar a coluna de minutos continua dando o total (teste confere a soma). A linha do contrato com mais de um mês traz só o `Passou`; com um mês (ou o acumulado do banco de horas), a comparação vai na própria linha. MENSAL_FIXO sem mês na vigência (`comparacoes: []`): `Passou` = `Não` e o resto vazio, como o JSON.
5. **Quem é texto e quem é valor.** Só nomes vindos de quem usa (pessoa e cliente) passam pela regra do apóstrofo (`EscritorCsv.Texto`); rótulos fixos ("Sem cliente", "Total", tipo do contrato, cabeçalho), números, `hh:mm` (inclusive o negativo `-01:00`) e datas saem por `Valor`/`Numero`, sem apóstrofo, como pede o D5. O apóstrofo vem antes da citação: `=SOMA(1;2)` sai `"'=SOMA(1;2)"`.
6. **`hh:mm`** com pelo menos dois dígitos de hora (`00:05`, `152:30`) e o sinal só no negativo (`-00:05`); conta em `long`, sem estouro.
7. **Sem linhas:** o arquivo traz o cabeçalho e o `Total` em zero (é o "exportação continua disponível com os totais em zero" do F16-58, que a tela usa no F16f).
8. **`[FatoDeDesempenho]` leva o trait sozinho** (`ITraitAttribute` com um `TraitDiscoverer` próprio), para o `--filter Categoria=Desempenho` não depender de alguém lembrar do `[Trait]`. Fica no projeto de integração, que é onde há Postgres.
9. **Medição num Postgres próprio** (Testcontainers dentro do teste, não a `BancoFixture`): os 250 mil apontamentos não pesam nos outros testes e o contêiner só sobe quando a categoria roda (com o teste pulado, nada sobe). Semeadura por SQL com Ids do `md5` do tenant; `VACUUM ANALYZE` antes de medir (banco em uso tem estatísticas). A outra empresa tem 50 mil apontamentos.
10. **O que a medição cobre:** a `LeituraRelatorioHoras` inteira (consulta, comparação com `contrato.ver` e `CalculoConsumo`) e, nos casos CSV, mais o `CsvRelatorioHoras.Gerar`, com um `DbContext` novo por pedido, como na API. Período de 366 dias (06/10/2025 a 06/10/2026, hoje fixo em 06/10/2026), dados de 01/10/2025 a 31/10/2026. Dois aquecimentos e 20 medições; p95 = 19º tempo dos 20 em ordem.
11. **`EXPLAIN` da consulta de verdade.** Um `DbCommandInterceptor` captura o texto e os parâmetros que a `ConsultasRelatorioHoras` mandou, e o teste roda `EXPLAIN (FORMAT JSON)` com os mesmos valores. Confere: nenhum nó `Seq Scan` em `apontamentos` e o índice `ix_apontamentos_tenant_id_data` no plano. Sem medir tempo. Só a consulta das linhas (a do D6); as duas da comparação usam o índice `(tenant_id, contrato_id, data)` e não são o alvo do D7.

## Desempenho (F16-59, D7)

Rodado uma vez antes da revisão: `ACORDU_DESEMPENHO=1 dotnet test tests/Acordu.Infrastructure.IntegrationTests --filter Categoria=Desempenho`. Resultado em 08/12/2026, sessão na nuvem (Linux, 4 vCPU Intel Xeon 2,3 GHz, 15 GB; Postgres 17 em Testcontainers): p95 pessoa 35 ms (CSV 35), cliente 92 ms (CSV 85), contrato com comparação 286 ms (CSV 235), todos abaixo de 800 ms. Também na coluna Teste do F16-59; o registro do design fica com o orquestrador.

**Agrupamento em memória do `SomarComparacaoAsync` (ressalva do revisor do F16d): não pesou.** Medição separada (diagnóstico temporário, retirado): no volume do F16-59, `SomarAsync` por contrato ~165 ms e `SomarComparacaoAsync` inteiro ~30 ms, com as duas consultas SQL incluídas (260 chaves de contrato × mês, 20 bancos de horas). O agrupamento por `Where` em memória fica numa fração desses 30 ms; não troquei por dicionário. O que mais pesa no agrupamento por contrato é a consulta das linhas (joins com `contratos` e `clientes` e o `GROUP BY` mais largo), ainda bem abaixo dos 800 ms.

## Conferências manuais pendentes (Daniel)

- Abrir o CSV no Excel em português (Windows) e no LibreOffice: acentos, cada campo na sua coluna, o apóstrofo do nome com `=` mostrado como texto, `hh:mm` acima de 24 h e o saldo negativo (F16-47, F16-48; design §3, "Conferências manuais"). Não dá para fazer na sessão na nuvem; anotado como pendente na coluna Teste.

## Fora deste PR (conferido)

- Tela, menu, download no front e o F16-41 (F16f). Domínio, migrations, `portal.json`/`operacao.json`: sem mudança. BPMN: nenhum passo, papel ou status mudou.

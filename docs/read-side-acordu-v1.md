# Acordu — Read Side Detalhado (v1)

| | |
|---|---|
| **Versão** | 0.1 |
| **Data** | 30/09/2026 |
| **Escopo** | Consumo de contrato, extrato do portal, situação de SLA, fila/dashboard, relatório de horas, progresso de projeto e solicitações semelhantes. |
| **Natureza** | Especificação. Fórmulas e passos, **sem implementação**. |

---

## 1. Princípios

- **CQRS-lite** (ADR 0001): leituras não passam por agregados; são queries que retornam DTOs.
- **Tempo em minutos inteiros** (ADR 0004): toda soma é de `integer`; nenhuma conversão para horas antes da apresentação.
- **Determinismo:** mesma base de dados + mesmo instante de referência → mesmo número. O "agora" é parâmetro (`TimeProvider`), nunca `now()` do SQL.
- **Explicabilidade:** todo total mostrado ao cliente é conferível linha a linha no mesmo DTO.
- **Dois filtros sempre** (ADR 0002): `TenantId` em tudo; `ClienteId` (e `ContatoId` quando escopo PROPRIAS) nas queries do portal. SQL cru recebe os dois como parâmetros obrigatórios de um helper único.
- **Sob demanda no v1.** Cache só se a medição pedir, invalidado pelos eventos de apontamento/ajuste/solicitação.

---

## 2. Notação

- `A(c, [d1, d2])` = apontamentos do contrato `c` com `d1 ≤ data ≤ d2`.
- `mesmo(p)` = `[primeiro dia, último dia]` do mês `p`, **no calendário civil** (datas de apontamento são `DateOnly`, sem fuso).
- `Σmin` = soma de `duracao_minutos`.

---

## 3. Consumo de contrato

As contas deste capítulo (saldo, percentual e contratado de cada tipo, §3.1 a §3.3) estão numa função pura só, `Contratos/CalculoConsumo` da Application (F16c; design do F16, D2; convenções §1, "Consumo do contrato numa fórmula só"). A consulta (`ConsultasContrato.ConsumoAsync`) só soma apontamentos e ajustes no banco e entrega as somas (`SomasConsumo`) à função; por ela passam o `GET /contratos/{id}/consumo`, o detalhe do contrato e quem chama o `ConsumoAsync` (Panorama, saldo do portal, agenda, alertas de consumo do §3.4), o relatório de horas por contrato (§6b, F16d), que lê as somas de vários contratos e meses de uma vez e entrega cada uma à mesma função, e a evolução do consumo (§3.6, F19l), que lê as somas de um contrato agrupadas por mês. Leitura nova que mostre consumo usa a mesma função, sem repetir a conta em SQL nem em outra classe.

### 3.1 MENSAL_FIXO (franquia por período)

```
consumido(c, p)      = Σmin { a ∈ A(c, mes(p)) | a.faturavel }
naoFaturavel(c, p)   = Σmin { a ∈ A(c, mes(p)) | ¬a.faturavel }
ajustes(c, p)        = Σ ajuste.minutos { ajuste de c com data ∈ mes(p) }
saldo(c, p)          = franquia(c) + ajustes(c, p) − consumido(c, p)      // pode ser negativo = excedente
percentual(c, p)     = arredonda_para_baixo(100 × consumido / (franquia + ajustes))
```
- Sem franquia → `saldo` e `percentual` nulos; só `consumido` é informado.
- **Franquia não acumula** entre meses (sobra de setembro não vai para outubro). Se o cliente quiser acumular, o contrato é BANCO_HORAS.
- Vigência parcial no mês (contrato começou dia 15): franquia **cheia** no v1 (sem pró-rata). Registrado como decisão simples; revisar com uso real.

### 3.2 BANCO_HORAS (saldo corrente)

```
saldo(c, ate) = franquia(c)
              + Σ ajuste.minutos { ajuste de c com data ≤ ate }
              − Σmin { a ∈ A(c, [inicio(c), ate]) | a.faturavel }
```
- O detalhamento por mês (`consumido(c, p)`) usa a mesma fórmula do §3.1, mas o **saldo exibido é sempre o acumulado** até o fim do período consultado (ou até hoje, se o período é o corrente).
- `percentual = 100 × consumidoAcumulado / (franquia + ajustesAcumulados)`.

### 3.3 AVULSO
Só `consumido(c, p)` e `naoFaturavel(c, p)`; sem saldo nem percentual.

### 3.4 Limiares (RF-CTR-07)
Após cada `ApontamentoRegistrado/Alterado/Excluido` e `AjusteSaldo`, o handler recalcula `percentual` do contrato afetado no período da data do apontamento e, se cruzou 80% ou 100% **para cima**, emite a notificação uma única vez por `(contrato, período, limiar)` — marcador persistido para idempotência. Cruzar para baixo (exclusão) não notifica e rearma o limiar. **(Implementado no 7c3:** `AlertasConsumo`, marcador em `marcadores_aviso` com chave `consumo:{yyyy-MM}:{limiar}` no MENSAL_FIXO e `consumo:acumulado:{limiar}` no BANCO_HORAS, cujo saldo é acumulado; limiares fixos 80/100.)

### 3.5 Índice
`apontamentos (tenant_id, contrato_id, data) INCLUDE (duracao_minutos, faturavel)` — a soma do mês vira um index-only scan.

`apontamentos (tenant_id, data) INCLUDE (usuario_id, cliente_id, contrato_id, duracao_minutos, faturavel)` — a empresa inteira num intervalo de datas (relatório de horas, §6b; design do F16, D6). Os outros índices começam por contrato, cliente ou pessoa depois do tenant, e o PostgreSQL 17 não tem *skip scan*: sem este, o relatório leria todos os apontamentos da empresa.

### 3.6 Evolução do consumo (F19l; contrato §5, `GET /contratos/{id}/evolucao`; design do F19, D6)

```
janela(ate)      = [ate − 11, ate]                                      // 12 meses civis
meses(c, ate)    = { m ∈ janela(ate) | m.ultimoDia ≥ inicio(c) ∧ (fim(c) nulo ∨ m.primeiroDia ≤ fim(c)) }
evolucao(c, ate) = [ consumo(c, m) | m ∈ meses(c, ate) ]                // consumo(c, m) = o do §3.1 a §3.3, com hoje
```
- Cada mês é o `GET /contratos/{id}/consumo` daquele mês (o mesmo `ConsumoContratoDto`, com `periodoFechado`), e o teste compara rota com rota. Mês com algum dia na vigência conta (franquia cheia, §3.1), como na comparação do relatório de horas (§6b).
- **Duas consultas, nunca uma por mês** (convenções §1): `ConsultasContrato.SomasEvolucaoAsync` lê o contrato pelos filtros globais (outro tenant ou outro cliente → nulo → `404`) e soma apontamentos e ajustes do contrato **agrupados por mês**, de qualquer data até o fim de `ate` (no índice `(tenant_id, contrato_id, data)` de cada tabela, §3.5 e §9): por mês, faturável, não faturável e faturável até hoje; ajustes do mês e até hoje. A `LeituraEvolucaoConsumo` (Application) acumula os meses em ordem, desde o primeiro com soma (o acumulado do banco de horas não tem começo), e entrega a `SomasConsumo` de cada mês ao `CalculoConsumo`; a conta não se repete.
- O acumulado do mês `m` é Σ das somas "até hoje" dos meses ≤ `m`: tudo até `min(m.ultimoDia, hoje)`, o mesmo corte do `ConsumoAsync` (§3.2). No mês corrente e nos seguintes, o acumulado para em hoje; o consumido do mês traz o mês inteiro.

---

## 4. Extrato do portal (RF-POR-07)

Para o contrato `c` do cliente do contato e o período `p`:

```
itens = { a ∈ A(c, mes(p)) | a.faturavel }
          ordenados por (data, solicitação, criado_em)
linha(a) = a.visivelCliente
             ? { data, solicitacaoNumero, solicitacaoTitulo, descricaoExterna ?? descricao, duracaoMinutos }
             : { data, solicitacaoNumero?, "Atendimento", duracaoMinutos }
consumido = Σ linha.duracaoMinutos        // bate com §3 por construção
```
- **Regra de conferência:** o total do extrato é sempre a soma das linhas exibidas. Por isso apontamento faturável não visível aparece como linha genérica, em vez de sumir.
- **Não faturáveis nunca aparecem** no extrato (nem no total nem nas linhas).
- `descricao` interna só é usada quando não há `descricaoExterna` **e** o apontamento é visível — o usuário foi avisado na UI ao marcar "visível ao cliente".
- Apontamento de tarefa sem solicitação (ex.: tarefa recorrente) mostra o título da tarefa se ela for `visivelCliente`, senão "Atendimento".
- Apontamento de tarefa não visível ao cliente nasce não visível (RF-APT-04, #295): sem marcação explícita e sem `descricaoExterna`, vira linha "Atendimento" e não leva a descrição, que no cronômetro sem descrição é o título da tarefa. Com `descricaoExterna` informada, nasce visível e a linha leva essa descrição (como no RF-APT-04, modelo §4.8 e contrato §9).
- **Tarefa gerada por recorrência por etiqueta (F18d):** nada muda na consulta. O apontamento já traz o contrato do cliente da tarefa (o do tipo da recorrência, vigente na data, contrato §9), então entra só no extrato desse contrato, pelo `contrato_id` e pelo `cliente_id` do apontamento, como qualquer tarefa recorrente; a etiqueta e a recorrência não estão no DTO do portal.

---

## 5. Situação de SLA

Calculada pela `CalculadoraSla` (domínio) a partir do `RelogioSla` persistido e do `CalendarioUtil` do tenant, para um instante `agora`:

```
se sem contrato ou CANCELADA          → SEM_SLA
se RESOLVIDA/FECHADA                  → CUMPRIDO | VIOLADO   (compara resolvidaEm com prazoResolucao)
se pausado                            → situação congelada no instante da pausa
senão:
  total      = MinutosUteisEntre(inicioCiclo, prazoResolucao) + minutosPausadosNoCiclo(0 fora de pausa)
  decorrido  = total − MinutosUteisEntre(agora, prazoResolucao)
  percentual = 100 × decorrido / total
  situacao   = agora > prazoResolucao ? VIOLADO : percentual ≥ 75 ? EM_RISCO : NO_PRAZO
```
Primeira resposta tem situação própria (mesma regra com `prazoPrimeiraResposta`, até existir `primeiraRespostaEm`); o card mostra a pior das duas.

**Filtrar por situação na lista** (`?situacaoSla=EM_RISCO`): calcular para milhares de linhas em memória é caro. Estratégia v1:
1. Pré-filtro no SQL por **instante-limite**, que depende só do prazo: para EM_RISCO, persistir também `limiteRisco` (instante em que o relógio atinge 75%), recalculado junto com os prazos (abrir, pausar, retomar, repriorizar).
2. `VIOLADO` ⇔ `agora > prazo_resolucao` (não pausada); `EM_RISCO` ⇔ `limite_risco ≤ agora ≤ prazo_resolucao`.
3. Índice: `solicitacoes (tenant_id, status, prazo_resolucao)` e `(tenant_id, status, limite_risco)`.

Assim filtro e ordenação por prazo ficam no banco; a `CalculadoraSla` só roda para as linhas exibidas (percentual no card).

**Cumprimento no período** (dashboard): `100 × resolvidas no prazo / resolvidas com SLA`, sobre solicitações com `resolvidaEm` no período.

---

## 6. Fila e dashboard

Uma query por bloco, todas com `tenant_id` na frente:

| Bloco | Definição |
|---|---|
| Fila | contagem por `status` não final; `semResponsavel` = não final e `responsavel_id is null`. |
| SLA | `emRisco`/`violadas` pelo §5; `cumprimentoPeriodo` pelo §5. |
| Horas | `Σmin` por `faturavel` no intervalo `[de, ate]`; top N clientes por minutos faturáveis. |
| Contratos | §3 para cada contrato ATIVO, período corrente, ordenado por `percentual` desc. |
| Tarefas | `vencidas` = não finais com `prazo < hoje (fuso do tenant)`; próximas recorrentes = `RecorrenciaTarefa` ATIVA ordenada por `proxima_data`, limite 5, com o cliente por junção à esquerda (a por etiqueta vem com a etiqueta e sem cliente, sem consultar os clientes do alvo; F18g). |

**(Implementado no 11a:** `ConsultasDashboard`; fila, SLA, tarefas e recorrências em LINQ com contagens no banco; horas em SQL cru pelo `ConsultaSql`; contratos reaproveitam o consumo do §3, um contrato por vez — candidato a SQL único se o número de contratos ativos crescer.)

Meta RNF-DES-01: p95 < 800 ms com ~50 mil solicitações e ~200 mil apontamentos por tenant. Se algum bloco estourar, é o candidato a cache, não o dashboard inteiro.

---

## 6a. Agenda (marco 13)

Regras no contrato §11b. `LeituraAgenda` (Application) valida o período, decide a situação de cada item e expande as recorrências pelo `GeradorDeDatas`. `ConsultasAgenda` (Infrastructure) só filtra e resolve nomes, com uma consulta por tipo e todas pelos filtros globais:

| Tipo | Filtro no banco |
|---|---|
| Solicitação | não final, com SLA, `prazo_resolucao < início do dia seguinte ao fim` (índice `(tenant_id, status, prazo_resolucao)`) |
| Tarefa | não cancelada, `coalesce(planejada_para, prazo)` no período, ou antes dele se em aberto e o período inclui hoje |
| Projeto | EM_ANDAMENTO, `coalesce(inicio, prazo) ≤ fim` e `coalesce(prazo, inicio) ≥ início` (ou atrasado) |
| Recorrência | ATIVA com `proxima_data ≤ fim`, cliente por junção à esquerda; com `clienteId`, as do cliente e todas as por etiqueta. O alvo de hoje das por etiqueta numa consulta só para todas: clientes ativos com alguma das etiquetas (`unnest(etiquetas)`, grafia exata, como os clientes no alvo do §8f), com o `responsavel_id` |
| Contrato | ATIVO cruzando o período; consumo do §3 só para os vigentes hoje, um por vez |

**Recorrência por etiqueta (F18g; design do F18, D6).** Um item por recorrência e por data. A `LeituraAgenda` conta os clientes do alvo e calcula os `responsaveis` com a regra da `ResponsavelDaOcorrencia` (a mesma da geração) e a equipe que a agenda já lê (`EquipeAsync`); o filtro por cliente confere se ele está no alvo e o por responsável, se a pessoa está em `responsaveis`. O feed ICS (`FeedAgenda`) usa a mesma conta. Bordas: cliente inativo ou com outra grafia da etiqueta fora do alvo; responsável do cliente fora da equipe cai no da recorrência; ninguém → `responsaveis` vazia; etiqueta sem clientes → `quantidadeClientes` 0 e o item continua na agenda.

Volume esperado: dezenas a centenas de itens por período. Se a tarefa pesar, o candidato é um índice `(tenant_id, coalesce(planejada_para, prazo))`.

---

## 6b. Relatório de horas (F16, RF-REL-01)

Regras da rota no contrato §11g. `LeituraRelatorioHoras` (Application) lê e valida o período e o agrupamento, monta as linhas e soma o total, e serve as duas rotas: a JSON e a exportação CSV (F16e), que o `CsvRelatorioHoras` escreve do mesmo DTO, sem consulta a mais; `ConsultasRelatorioHoras` (Infrastructure) faz uma consulta SQL pelo `ConsultaSql` por pedido, no índice `(tenant_id, data)` do §3.5, mais as duas da comparação no agrupamento por contrato (abaixo).

Com `P = [de, ate]` (datas civis, as duas inclusive) e `ap(P)` = apontamentos da empresa com `data` em `P`:

| Agrupamento | Linha | Definição |
|---|---|---|
| Pessoa | uma por `usuario_id` em `ap(P)` | `faturavel` = `Σmin` dos faturáveis; `naoFaturavel` = `Σmin` dos não faturáveis; `total` = os dois. Nome de `usuarios` (tabela global), só para quem apontou na empresa: quem saiu da equipe continua com o nome. |
| Cliente | uma por `cliente_id` em `ap(P)` | as mesmas somas; nome de `clientes` (join com `tenant_id`), inclusive o inativo. `cliente_id` nulo (tarefa avulsa) = linha "Sem cliente". |
| Contrato (F16d) | uma por `contrato_id` em `ap(P)` e, sem contrato, uma por `cliente_id` | as mesmas somas; o contrato é o congelado no apontamento (ADR 0004), qualquer que seja o status hoje, com tipo, vigência e franquia de `contratos` (join com `tenant_id`) e o cliente do contrato. `contrato_id` nulo com cliente = linha "Sem contrato" daquele cliente; sem cliente = "Sem cliente". |

- **Ordem:** `total` desc, depois o nome (a linha "Sem cliente" pelo rótulo), depois o Id, no `ORDER BY` (colação do banco). Por contrato, o nome é o do cliente, e o empate segue pelo início da vigência (mais recente primeiro, "Sem contrato" depois).
- **Total geral** = soma das linhas, feita na Application. Como cada apontamento cai em exatamente uma linha de qualquer agrupamento, ele é igual a `Σmin ap(P)` (§1, explicabilidade); o teste de integração confere contra a soma direta.
- **Estado atual:** sem cache nem cópia; apontamento editado ou excluído conta como está agora.
- **Isolamento:** `tenant_id` como parâmetro obrigatório do `ConsultaSql`, repetido no join com `clientes`; no contexto de contato (que a rota recusa antes, com `403`), a consulta também restringe ao cliente dele.
- **Filtros** (F16b): `ap(P)` passa a ser só os apontamentos que passam em todos os filtros informados. `clienteId` → `a.cliente_id = clienteId`; `etiqueta` → existe `c` em `clientes` (mesmo `tenant_id`, `c.id = a.cliente_id`) com `etiqueta = ANY(c.etiquetas)`, grafia exata; `responsavelId` → o mesmo `c` com `c.responsavel_id = responsavelId`, sem conferir se a pessoa ainda é da equipe. Como todo filtro é pelo cliente do apontamento, os sem cliente ficam fora. O total geral continua a soma das linhas, igual a `Σmin` do `ap(P)` filtrado.
- **Por que `clienteId` dá `404` e `etiqueta`/`responsavelId` dão vazio:** o `clienteId` aponta um registro, e id que não é da empresa segue a regra de todo recurso: `404`, igual para o de outra empresa e o inexistente (RNF-SEG-01, contrato §11g); quem chamou fica sabendo que o id está errado, em vez de ver um relatório vazio como o de um cliente sem horas; etiqueta e responsável são critérios sobre os clientes, como na lista de clientes, e "nenhum cliente tem" é só um resultado vazio, que não revela nada de outra empresa.
- **Comparação com o contratado** (F16d; design do F16, D2 a D4): só no agrupamento por contrato e com `contrato.ver` (sem ela, nem é lida). Para os contratos das linhas, e só para eles, `ConsultasRelatorioHoras.SomarComparacaoAsync` faz **duas consultas agrupadas** pelo `ConsultaSql` (`contrato_id = ANY(...)`, índice `(tenant_id, contrato_id, data)` de `apontamentos` e de `ajustes_saldo`, §3.5): faturáveis e ajustes por `(contrato_id, mês)`. Com `meses(P)` = os meses civis de `mes(de)` a `mes(ate)` e `corte = min(ate, hoje)` no fuso da empresa:

  ```
  MENSAL_FIXO com franquia, para cada m ∈ meses(P) com algum dia na vigência:
      consumido(c, m), ajustes(c, m) do §3.1 (o mês inteiro, mesmo que P comece ou termine no meio dele)
  BANCO_HORAS:
      Σ faturáveis de c com data ≤ corte; Σ ajustes de c com data ≤ corte (§3.2, saldo(c, corte))
  ```

  Cada soma vai ao `CalculoConsumo` (a mesma conta do §3, convenções §1): contratado = franquia + ajustes, consumido, saldo e percentual. `passou` = saldo < 0 (`CalculoConsumo.Passou`); a linha passou se alguma comparação passou. Os números são os do `GET /contratos/{id}/consumo` do mês; no BANCO_HORAS, os do mês quando `ate` é o último dia dele (o consumo corta em `min(fim do mês, hoje)`). AVULSO, MENSAL_FIXO sem franquia e "Sem contrato" não têm comparação. Só faturáveis no consumido (RF-CTR-05); os não faturáveis contam no `naoFaturavel` da linha. Mês fora da vigência (antes do início ou depois do fim, contrato encerrado) não tem comparação; mês sem horas compara com zero; mês futuro dentro do período entra, com o que já houver apontado nele. MENSAL_FIXO com franquia sem nenhum mês do período na vigência: `comparacoes: []` e `passou: false`. A franquia é a de hoje, também nos meses passados, como no consumo do contrato (sem histórico de franquia).

---

## 6c. Listagens: ordem e exportação (F19; contrato §1, Ordenação; design do F19, §1.2 e D9)

Ordem pedida pelo `?ordem=` (F19c), aplicada pela consulta da lista no banco, antes do `OFFSET`/`LIMIT` da página, à lista inteira (todas as linhas que passam nos filtros), pelos filtros globais (só a empresa do contexto: a posição de uma linha nunca depende de outra empresa, F19-44). O valor é lido pela `OrdemDaLista` (Application, `Common`) contra a lista de cada listagem (`OrdensDasListagens`) antes de qualquer leitura; fora da lista → `400` em `errors.ordem`.

| Lista | Ordem | `ORDER BY` |
|---|---|---|
| Fila | padrão / `-abertaEm` · `abertaEm` | `aberta_em DESC, numero DESC` · `aberta_em, numero` |
| | `numero` · `-numero` | `numero` (único na empresa) |
| | `prioridade` · `-prioridade` | `CASE prioridade` pela gravidade (BAIXA 1 … URGENTE 4) `[DESC], aberta_em DESC, numero DESC` (issue #300: a coluna é texto, e a ordem por ela seguia o alfabeto) |
| | `prazoResolucao` · `-prazoResolucao` | `prazo_resolucao [DESC] (NULLS LAST do Postgres: sem SLA no fim e no começo), numero` |
| Clientes | padrão / `nome` · `-nome` | `nome [DESC], id` |
| Contratos | padrão / `clienteNome` · `-clienteNome` | `cliente.nome [DESC], vigencia_inicio DESC, id` |
| | `inicio` · `-inicio` | `vigencia_inicio [DESC], cliente.nome, id` |
| Projetos | padrão / `nome` · `-nome` | `nome [DESC], id` |
| | `prazo` · `-prazo` | `prazo IS NULL, prazo [DESC], nome, id` |
| Recorrências | padrão | `status, proxima_data IS NULL, proxima_data, id` |
| | `proximaData` · `-proximaData` | `proxima_data IS NULL, proxima_data [DESC], status, id` |
| Auditoria | padrão / `-ocorridoEm` · `ocorridoEm` | `ocorrido_em DESC, id DESC` · `ocorrido_em, id` |

- **Desempate (F19-06):** a ordem padrão da lista e, por fim, o Id (o número, na fila): com o mesmo valor em todas as colunas da ordem, a ordem fica determinada e nenhuma linha repete nem some entre as páginas.
- **Prioridade pela gravidade** (issue #300): a ordem é pelo peso da prioridade (o valor do enum no Domain) num `CASE` da consulta, sem coluna nem migration; `prioridade` vai da BAIXA à URGENTE e `-prioridade` da URGENTE à BAIXA. É a única ordem da fila que mudou de resultado para os endereços salvos: a issue já previa que a correção mudaria os endereços salvos com essa ordem e atualizaria o teste de caracterização; a exceção ao F19-05 fica registrada no PR da correção.
- **Sem data no fim nos dois sentidos** (projeto sem prazo, recorrência sem próxima data) nas ordens novas, pelo `IS NULL` na frente; a fila mantém o `NULLS` padrão do Postgres de antes do F19 (endereços salvos, F19-05).
- **Índices:** nenhum novo (D9: índice só com medida). Clientes, contratos, projetos e recorrências ordenam poucas linhas por empresa (centenas a poucos milhares) depois do filtro do tenant; a auditoria ordena pelo `(tenant_id, ocorrido_em)` nos dois sentidos; as ordens da fila são as de antes do F19, já medidas no F17 (§9), menos a da prioridade, que passou a ordenar pela gravidade na issue #300 e foi medida de novo (§9). A medição de todas está no §9.
- **Exportação** (F19e, F19f; design do F19, D4; contrato §1, "Exportação CSV das listagens"): o CSV sai da **mesma consulta da lista**, com os mesmos filtros e a mesma ordem, numa leitura só: a primeira "página" com `LIMIT máximo + 1` (`Paginacao.Exportacao`, sem o teto de 200) e **sem o `COUNT`** da lista (`Paginacao.SemTotal`), então as linhas do arquivo são um instantâneo só do banco (F19-39). Mais linhas lidas que o máximo (`Exportacao__MaximoLinhas`, padrão 10.000) → `422 exportacao-grande-demais`, e nenhum arquivo é montado. As leituras auxiliares da página (nomes das pessoas e dos clientes citados, a quantidade de clientes no alvo das recorrências por etiqueta, os nomes de quem a frase da trilha cita) seguem a lista, como na tela. O arquivo é escrito do mesmo DTO da tela pelo catálogo de colunas da listagem (`CsvSolicitacoes`, `CsvClientes`, `CsvContratos`, `CsvProjetos`, `CsvRecorrencias`, `CsvAuditoria`; Application), com as datas e os instantes no fuso da empresa (o "atrasado" do projeto pelo dia de hoje nele) e os rótulos de `Common/Csv/Rotulos`. Duas listagens leem uma coisa a mais, numa leitura só e só quando alguma linha precisa (F19f): as recorrências, a equipe da empresa, para o nome do responsável (quem não está nela é "Pessoa que saiu", como a tela, que usa o `GET /equipe`); a auditoria, o número das solicitações que são alvo de algum registro, para o Item (`IConsultasAuditoria.NumerosDasSolicitacoesAsync`, pelos filtros globais). O CSV da auditoria não lê nem escreve o IP e os `dados` dos registros além do que a frase já usa (F19-63). Sem índice novo: a leitura é a da lista, com um `LIMIT` maior; a medição dos 10.000 de cada listagem está no §9.

---

## 6d. Importação de clientes e contatos (F21b, F21d, F21e; RF-CLI-09 a RF-CLI-11; contrato §4.4; design do F21, D6)

A prévia e a confirmação (F21c) de clientes fazem as mesmas duas leituras, pelos filtros globais e só depois de o arquivo ser aceito, qualquer que seja o número de linhas (`IImportacaoClientes`, com a implementação `Persistence.Importacao.ImportacaoClientes`):

- **clientes:** `id`, `nome`, `documento` e `ativo` de todos os clientes da empresa com `exemplo = false`, na ordem `ativo DESC, nome, id` (com o mesmo dado em mais de um, a prévia mostra o primeiro);
- **equipe:** Id e nome das pessoas com vínculo sem cliente.

Na confirmação, as duas vêm depois da trava por empresa (convenções §1), para ver o que a importação anterior gravou.

A prévia de contatos (F21d) também faz duas: a mesma de **clientes** e, depois de ligar as linhas, a dos **contatos ativos** (`cliente_id` e `email`, `ativo`) só dos clientes que o arquivo cita, numa lista de Ids num parâmetro só. O índice único parcial `(cliente_id, email)` dos ativos começa pelo cliente e serve a ela.

A confirmação de contatos (F21e) lê, também depois da trava, a mesma lista de **clientes** e, numa consulta só, os **clientes citados com todos os contatos** (`ClientesComContatosAsync`), rastreados. Os contatos ativos da conferência saem dessa leitura, e não da consulta da prévia: um contato cadastrado à mão entre duas consultas passaria pela conferência e seria recusado pelo domínio. O que entra depois dela esbarra no índice único `ix_contatos_cliente_id_email`, que a porta reconhece (`ContatoSimultaneo`) e vira `409` (contrato §4.4). Incluir contatos não altera a linha de `clientes` nem o `xmin` dela.

A comparação é em memória, sem segunda regra em SQL:

- **Chave do nome** (`ChaveDeNome`, Application): decomposição Unicode sem as marcas de acento, maiúsculas, espaços aparados e juntos, caractere a caractere, para uma célula enorme custar só o tamanho dela. A mesma função vale para os dois lados: clientes, linhas, Responsável e títulos das colunas.
- **Índice de clientes** (`IndiceDeClientes`): três dicionários, por documento, por nome e por nome só de quem não tem documento. Linha com documento válido procura por documento e, se não achar, por nome entre os sem documento; sem documento, por nome entre todos; com documento inválido, só por nome entre os sem documento. As linhas já aceitas do arquivo formam outro índice igual, que acha as repetidas.
- **Ligação do contato ao cliente** (`ClientesParaLigar`, F21d): por documento e por nome, com todos os de cada chave, porque o dado de mais de um cliente é erro. O documento não cai no nome; o nome procura em todos, com e sem documento. "Já existe" e linha repetida comparam o par (Id do cliente, e-mail normalizado).
- **Índice da equipe** (`IndiceDaEquipe`): os Ids por nome; nenhum e mais de um são erros diferentes.

Sem índice novo no banco: a leitura é de poucas colunas dos clientes de uma empresa. A medida com 10.000 clientes está no §9, em "Desempenho da importação".

---

## 7. Progresso de projeto

```
tarefasTotal       = count(tarefas do projeto, status ≠ CANCELADA)
tarefasConcluidas  = count(… status = CONCLUIDA)
apontadoMinutos    = Σmin (apontamentos de tarefas do projeto)          // faturáveis + não faturáveis
estimativaMinutos  = projeto.estimativa ?? Σ tarefa.estimativa (não canceladas)
```

---

## 7a. Capacidade da semana (marco 13)

Regras no contrato §11c. `ConsultasCapacidade` busca a equipe com a capacidade, as tarefas em aberto com `coalesce(planejada_para, prazo)` na semana (só responsável, dia e estimativa) e os responsáveis das solicitações em aberto com prazo de solução na semana. `LeituraCapacidade` soma por pessoa e por dia em memória: o volume de uma semana é pequeno.

---

## 8. Solicitações semelhantes (RF-CON-02)

**Base de busca:** só solicitações do mesmo tenant, `status ∈ {RESOLVIDA, FECHADA}` e com `solucao` preenchida.

**Documento indexado** (coluna gerada `busca_tsv`):
```
setweight(to_tsvector('portuguese', unaccent(titulo)), 'A')
|| setweight(to_tsvector('portuguese', unaccent(coalesce(solucao_problema,'') || ' ' || descricao)), 'B')
|| setweight(to_tsvector('portuguese', unaccent(solucao_texto)), 'C')
```

**Consulta** para a solicitação `s`:
1. Candidatos: `busca_tsv @@ websearch_to_tsquery('portuguese', unaccent(s.titulo || ' ' || s.descricao))` com operador OR entre termos, **ou** `similarity(titulo, s.titulo) > 0.3` (pg_trgm, pega grafia diferente e títulos curtos).
2. Relevância: `0.7 × ts_rank_cd(busca_tsv, query) normalizado + 0.3 × similarity(titulo, s.titulo)`.
3. Bônus pequeno (+0.05) para mesma `categoria_id` e mesmo `cliente_id` — desempate, nunca filtro (o problema de um cliente costuma aparecer em outro).
4. Excluir a própria `s`; top 5; relevância < 0.15 descartada (melhor nada que sugestão ruim).

**Índices:** GIN em `busca_tsv`; GIN `gin_trgm_ops` em `titulo`. Meta RNF-DES-02: p95 < 500 ms.

**Isolamento:** a query roda sob os filtros globais normais; nunca atravessa tenants (RNF-PRIV-02).

**Implementado (marco 1, `IConsultaSemelhantes`):**
- `unaccent()` não é IMMUTABLE e não pode ir em coluna gerada: o documento usa a configuração de busca `portuguese_unaccent` (cópia de `portuguese` com o dicionário `unaccent` antes do stemmer), criada na migration `ExtensoesBusca`. A consulta usa a mesma configuração.
- "OR entre termos": `plainto_tsquery` com `&` trocado por `|`. Trigrama pelo operador `%` (limiar padrão 0,3), que usa o índice GIN.
- Rank normalizado: `ts_rank_cd(..., 32)` (rank/(rank+1)). Bônus: +0,05 por mesma categoria **e** +0,05 por mesmo cliente (até +0,10). Relevância devolvida com 2 casas.
- No contexto de contato, só solicitações do próprio cliente entram (solução de outro cliente nunca vaza pelo portal).

---

## 8a. Área de operação (F14k, ADR 0014)

A sessão de operação não tem tenant (segurança §5.5): com o contexto vazio, os filtros globais não devolvem nada. A área lê por consultas próprias (`IConsultasOperacao`, implementada em `Acordu.Infrastructure.Persistence.AreaOperacao.ConsultasOperacao`), um **ponto revisado** de `IgnoreQueryFilters` (convenções §1) que:

- lê só o `Tenant`, a conta de quem o criou (nome e e-mail, tabela do Identity) e a **contagem** dos vínculos da equipe (`vinculos` sem `cliente_id`; os contatos do portal não contam). Nenhuma tabela de negócio do prestador (clientes, contatos, solicitações, tarefas, apontamentos, contratos, anexos) entra na consulta, e um teste de arquitetura garante que nem o tipo é referenciado;
- projeta só os campos da relação com o fornecedor (contrato §17): nome, documento, situação, a marca de demonstração (`tenants.demonstracao`, #225), criada em, fim do teste, início do só leitura, cancelamento, expurgo previsto (calculado como no `/auth/eu`: início do só leitura + `Empresas__DiasAteExpurgo`, nulo fora do só leitura), criador, pessoas na equipe e, no detalhe, a `versao` (`xmin`) para o `If-Match` das ações (F14l);
- lista as criadas por último primeiro (`criado_em desc, id desc`), com o filtro opcional de situação e a paginação do contrato §1. Uma consulta por página, com o criador e a contagem como subconsultas; sem índice novo (a lista é da operação, com poucas empresas no nível 0).

As ações sobre a situação (F14l, contrato §17) respondem com a mesma consulta do detalhe, lida depois do commit (a `versao` já é a nova). A gravação delas não passa por aqui: roda num escopo próprio com o tenant fixado (`ISituacaoDasEmpresas`, segurança §5.5), que lê só o `Tenant` e o fuso do calendário dele. A liberação de documento não lê o read side: acha o registro global pelo HMAC (`IDocumentosTeste`).

Convites de empresa (F14n): a mesma `IConsultasOperacao` lista (`convites_empresa`, emitidos por último primeiro: `criado_em desc, id desc`, paginação do contrato §1) e lê um convite. A tabela é global, sem filtro, então não há `IgnoreQueryFilters`. A `situacao` é calculada na leitura, pelo instante do `TimeProvider` (vencido = `expira_em` já passou, sem uso nem revogação); o hash do token nunca é projetado. As ações de emitir e reenviar respondem com o convite lido depois do commit e o `emailEnviado`. Sem índice para a lista (poucos convites no nível 0); `email` e `token_hash` têm índice para a emissão e o cadastro. O convite usado, revogado ou vencido há 90 dias sai no job diário (#213) e some da lista e do detalhe (404); a entrada da lista de espera de onde ele saiu fica com o `conviteId` nulo.

Lista de espera (F14o): a mesma `IConsultasOperacao` lista `entradas_lista_espera` por ordem de chegada (`criada_em asc, id asc`, paginação do contrato §1), com o `convite_id` do convite mais recente que saiu de cada entrada (subconsulta em `convites_empresa.entrada_lista_espera_id`, que tem índice pela chave estrangeira). Tabela global, sem filtro nem `IgnoreQueryFilters`. A `situacao` é calculada pela `convidada_em`. Sem índice para a ordem (poucas entradas no nível 0); o `email` tem índice único, que é o "não duplica" da inscrição pública.

Empresa de demonstração (F14s): `IEmpresaDeDemonstracao` (implementada em `Acordu.Infrastructure.Persistence.Demonstracao.EmpresaDeDemonstracao`, fora das consultas da área, porque a gravação dela monta dado de negócio) lê, num **ponto revisado** de `IgnoreQueryFilters`, só o `Tenant` marcado (`demonstracao = true`; há um só, sem índice) e as pessoas indicadas: os vínculos de equipe dela (sem `cliente_id`) juntados às contas, menos as contas fictícias (os e-mails do `demonstracao.json`, comparados na forma normalizada do Identity), com nome e e-mail. Nenhum dado de negócio da demonstração vai para a área. As ações respondem com essa mesma leitura, depois do commit.

## 8b. Dados de exemplo (F14r; RF-EMP-05; design do F14, D13)

`IDadosDeExemplo` (implementada em `Acordu.Infrastructure.Persistence.Exemplos.DadosDeExemplo`) lê no tenant do contexto, pelos filtros globais (nenhum `IgnoreQueryFilters`):

- **exemplo** é o cliente com `exemplo = true` e tudo o que tem o `cliente_id` dele (o `ClienteId` desnormalizado do ADR 0002), mais o que pende de uma tarefa dele (cronômetro, comentário);
- **carregados**: existe cliente de exemplo;
- **dado próprio** ("sem dado" é a regra da `ClassificacaoDoExpurgo`, sem contar os exemplos): um registro de qualquer tipo de `ClassificacaoDoExpurgo.Dados` fora dos exemplos (cliente sem a marca, categoria, convite da equipe, raiz ligada a outro cliente, tarefa ou apontamento sem cliente, cronômetro ou comentário de tarefa fora dos exemplos), um papel criado pela empresa ou um vínculo de outra pessoa que não o criador (o vínculo de contato de um cliente de exemplo não conta). Uma consulta `EXISTS` por tipo, parando na primeira que achar; um teste confere que os tipos conferidos são os de `ClassificacaoDoExpurgo.Dados`.

A remoção usa os mesmos critérios: lê os ids dos clientes de exemplo, das tarefas, solicitações, projetos, contratos e cronômetros deles e as chaves dos anexos, e apaga por `ExecuteDelete` (no tenant do contexto, `tenant_id` e `cliente_id = ANY(...)`) toda entidade do modelo com `ClienteId` (vem do modelo: entidade nova entra sozinha), as que pendem da tarefa, os seguidores e as marcas de alerta desses itens; os clientes, com os contatos, saem pela unidade de trabalho. Sem índice novo: as tabelas grandes já têm índice começando por `(tenant_id, cliente_id …)` (§9), e a carga é pequena (dezenas de linhas).

## 8c. Conversa da solicitação (F15a, F15g; RF-SOL-14)

Projeção EF das `interacoes` da solicitação, por `(registrada_em, id)`, pelo índice `(tenant_id, solicitacao_id, registrada_em)`; o nome do autor sai de `Nomes.DeAutoresAsync` (conta da equipe ou, na sessão de link e na entrada por e-mail, o contato do cliente).

**Autor anonimizado (F22a; RF-CLI-12; design do F22, D1; convenções §1, "Nome de autor").** Toda leitura que diz quem agiu (conversa da equipe e do portal, arquivos da ficha, feed, trilha e CSV) resolve o autor pelo papel e pelo instante: vale o último convite aceito pela conta até aquele instante, inclusive (desempate pelo Id do convite). Se ele é de um contato anonimizado, saem o Id do contato e o rótulo; senão, os da conta. A mensagem do cliente olha só `convites_portal`; a trilha e o feed, em que o papel gravado não basta, também `convites_equipe`. São no máximo quatro consultas para a página inteira (convites do portal com o contato, convites da equipe só se algum contato das contas foi anonimizado, contas, contatos), nenhuma por linha. Os filtros por pessoa da trilha e do feed comparam com o Id mostrado: o período anonimizado sai do filtro da conta e entra no do contato (`Nomes.PeriodosDoFiltroAsync`). Tudo pelos filtros globais: a mesma conta em outra empresa não muda.

- **Equipe** (`IConsultasSolicitacao.InteracoesAsync`): todas, internas e externas, cada uma com `canal` e `autorSistema`. A nota do sistema (F15g; design do F15, D15) é reconhecida pelo `autor_id` de `AutoresDoSistema`, que fica fora do `Nomes.DeAutoresAsync` (não é pessoa) e sai com o nome fixo do autor do sistema ("Acordu (e-mail recebido)"). Cada anexo sai como `AnexoConversaDto`, com a situação de entrega formal (`entrega`, F17c), lida como na §8e.
- **Portal** (`IConsultasPortal.InteracoesAsync`): só `visibilidade = EXTERNA` de solicitação visível ao contato (escopo e link; senão nulo → `404`), cada uma com `canal` (pergunta 11 do F15). A nota do sistema, sempre INTERNA, nunca sai aqui (F15-98). Cada anexo traz só `entrega: boolean` (F17d): os `anexo_id` das `entregas_formais` da solicitação, numa consulta pelo índice `(tenant_id, solicitacao_id)` com o filtro de cliente; nada das leituras (F17-45).
- `canal` é a coluna `interacoes.canal` (texto, como os demais enums), gravada na criação; nenhuma regra deriva o canal na leitura. As linhas anteriores ao F15 foram preenchidas pela migration (`ScriptsDeDados.PreencherCanalDasInteracoes`: do contato → `PORTAL`, da equipe → `ACORDU`; F15-62).

## 8d. Triagem e entrada por e-mail (F15k; RF-SOL-15; design do F15, D10)

`IConsultasTriagemEmail` (implementada em `Acordu.Infrastructure.Persistence.Consultas.ConsultasTriagemEmail`; a permissão `solicitacao.criar` é conferida antes, em `LeituraTriagemEmail`) lê no tenant do contexto, pelos filtros globais (nenhum `IgnoreQueryFilters`): o item de outra empresa não aparece, e no contexto do contato a tabela some (F15-78, F15-79).

- **Lista** (`GET /triagem-email`): projeção EF de `itens_triagem_email` por `(recebido_em DESC, id DESC)`, pelo índice `(tenant_id, recebido_em)`, paginada (§1 do contrato); cada item com o remetente, o assunto, o instante, o motivo e a quantidade de anexos (`count` em `anexos_triagem_email`), sem o texto.
- **Resumo** (`GET /triagem-email/resumo`): `count(*)` do tenant pelo mesmo índice; é a contagem da casca, lida ao abrir a casca e ao voltar o foco à janela, sem polling.
- **Detalhe** (`GET /triagem-email/{id}`): o item com os anexos (owned) e os recusados (`jsonb`); os nomes dos clientes possíveis (`clientes_possiveis`, `uuid[]`) e a solicitação respondida (número e título) em consultas próprias, pelos filtros: o que sumiu não aparece (a lista dos clientes fica na ordem guardada).
- **Anexo** (`GET /triagem-email/{id}/anexos/{anexoId}`): o anexo só se for daquele item (de outro item, de outra empresa ou de item já tratado → `404`).

A retenção (30 dias, `EmailEntrada__DiasTriagem`) é do passo `expurgo-email-entrada` do diário, no ponto revisado de `Persistence.EntradaEmail` (contrato §18).

**Contagens dos limites de entrada (F15n; design do F15, D12):** `IContagensDeEntrada` (implementada em `Persistence.EntradaEmail.EmailsRecebidos`, a mesma classe do registro) conta `emails_recebidos` no tenant do contexto, pelos filtros globais (uma empresa nunca conta o que é de outra, F15-91), pelo índice `(tenant_id, recebido_em)`, a cada e-mail aceito: os que criaram algo (`SOLICITACAO`, `MENSAGEM`, `TRIAGEM`) nas últimas 24 horas (por empresa); os novos (`SOLICITACAO`, `TRIAGEM`) do mesmo `remetente_hash` na última hora (por remetente); as `MENSAGEM` da `solicitacao_id` na última hora (por solicitação); e se há `RETIDO` desde a hora cheia (o aviso no sino). Não há tela nem rota: as contagens só decidem a entrada (contrato §18).

---

## 8e. Entregas formais (F17c, F17f; RF-POR-10; design do F17, D6, D8 e §1.2 "DTOs da equipe")

Leituras da equipe pelos filtros globais (tenant; nenhum `IgnoreQueryFilters`), sem SQL próprio. O nome de quem marcou sai da conta e o de quem leu, do cadastro do contato (`Nomes`), lidos na hora: a leitura guarda só o `contato_id` (D10), então o contato inativado continua com o nome e uma mudança no cadastro aparece na próxima leitura.

- **Na conversa** (`IConsultasSolicitacao.InteracoesAsync`, §8c): as `entregas_formais` da solicitação pelo índice `(tenant_id, solicitacao_id)`, e as `leituras_entrega` dessas entregas (`entrega_id = ANY(...)`, pelo índice único `(tenant_id, entrega_id, contato_id, via)`), numa consulta cada, só quando há entrega. Para cada anexo: `entrega` nula se não há linha em `entregas_formais` com o `anexo_id` (nunca foi entrega ou foi desmarcada: a desmarcação apaga a linha); senão `enviadaEm`, `marcadaEm`, `marcadaPor` e a primeira leitura, a de menor `(primeira_em, id)` entre todas as leituras da entrega (qualquer contato e via), ou nula (não lida).
- **Detalhe** (`IConsultasEntrega.DetalharAsync`, `GET /anexos/{id}/entrega` e resposta do `PUT`): a entrega pelo índice único `(tenant_id, anexo_id)`; sem linha → nulo → `404` (F17-52), o mesmo para outra empresa (filtro de tenant, F17-32). O nome do arquivo vem do anexo da interação (`interacao_id` da entrega); as leituras, uma por (contato, via), em ordem de `(primeira_em, id)`, cada uma com a primeira e a última; a primeira leitura é a primeira dessa lista.
- **Filtro "entrega não lida"** (`GET /solicitacoes?entregaNaoLida=true`, `FiltroSolicitacoes.EntregaNaoLida`, F17f; D8): entra a solicitação com ao menos uma linha em `entregas_formais` sem nenhuma linha em `leituras_entrega` (`EXISTS` com `NOT EXISTS`, no LINQ da `ConsultasSolicitacao`, com os filtros globais pondo o `tenant_id` nas duas subconsultas; nada desnormalizado). Entrega desmarcada não conta (a linha não existe mais); a lida por qualquer contato, por qualquer via, conta como lida, e o nome do contato não entra (mudar o cadastro não a devolve ao filtro, F17-50). Combina com os demais filtros da lista (status, responsável, cliente…) e vale para o total e a página. `false` ou ausente não filtra; outro valor → `400 validacao` em `errors.entregaNaoLida` (F17-51). O plano e o p95 estão no §9.
- **Aviso "Entrega lida" no sino** (F22a; F22-17, F22-79, F22-80; design do F22, D6): `ConsultasNotificacoes` ignora o `titulo` gravado nas linhas de chave `entrega-lida:{entregaId}` e o monta da entrega: número da solicitação, nome do arquivo e o contato da primeira leitura `(primeira_em, id)`, em duas consultas para a página, só quando há aviso desses. Entrega que não existe mais → "Entrega lida". O gravado não leva mais o nome do contato (`AvisosDeEntrega.TituloGravado`; os antigos foram refeitos pela migration, `ScriptsDeDados.TirarContatoDoAvisoDeEntrega`), e nunca é recortado: o nome do arquivo pode conter ", por ".

## 8f. Recorrências por etiqueta (F18f; RF-REC-06; design do F18, D5)

Regras das rotas no contrato §10. `LeituraRecorrencias` (Application) confere as permissões e os parâmetros e monta as respostas; `ConsultasRecorrencia` (Infrastructure) só lê, em LINQ pelos filtros globais (tenant; nenhum `IgnoreQueryFilters` nem SQL cru novo). Tudo é o estado de **hoje**: nada é guardado, e um cliente que ganha ou perde a etiqueta muda as respostas na leitura seguinte.

- **Clientes no alvo e prévia** (`GET /recorrencias/{id}/clientes`, `GET /recorrencias/alvo`): a mesma montagem. `clientes` com `ativo` e `etiqueta = ANY(etiquetas)` (grafia exata, a consulta da geração e do filtro `?etiqueta=` da lista de clientes, §9), pelo nome e pelo Id; na recorrência por cliente, o cliente dela se ativo. Sem cliente, a resposta é `{ quantidade: 0, itens: [] }` sem mais consultas. Com clientes, mais três consultas, nenhuma por cliente:
  - contratos do tipo da recorrência de todos os clientes, numa só (`cliente_id = ANY(...)`, vigência contendo hoje, não SUSPENSO); a escolha de cada cliente é a `ContratoDaOcorrencia` (Application), a mesma do apontamento (contrato §9), com a data de hoje. "Sem contrato" não lê contratos. Na por cliente, o contrato escolhido nela, pelo Id, valendo só se vigente hoje e não SUSPENSO, como no apontamento;
  - a equipe (vínculos sem cliente, com o nome), para o responsável pela `ResponsavelDaOcorrencia`: o do cliente se é da equipe, senão o da recorrência se é da equipe, senão nenhum (na por cliente, só o da recorrência), a regra da geração;
  - `temContrato` = o cliente tem contrato escolhido; `contrato` só vai na resposta com `contrato.ver` (F18-75; o contrato é lido de qualquer jeito, porque `temContrato` depende dele).
- **Quantidade** (`quantidadeClientes` do detalhe e da lista): `count` dos clientes ativos com a etiqueta. No detalhe, uma contagem; na lista, uma consulta agrupada pelas etiquetas da página (`unnest(etiquetas)` filtrado pelas etiquetas, `GROUP BY`), não uma por linha; a etiqueta sem cliente fica fora do resultado e vale zero. Na por cliente é nula.
- **Filtro da lista por cliente** (`?clienteId=`): `cliente_id = clienteId` **ou** (`etiqueta` não nula **e** existe o cliente `clienteId` ativo com a etiqueta em `etiquetas`), um `EXISTS` dentro do LINQ, no total e na página. A lista junta o cliente à esquerda (a por etiqueta não tem).
- **Histórico** (`GET /recorrencias/{id}/tarefas`): `tarefas` com `recorrencia_id = id` (e `cliente_id` do filtro), pelo prefixo do índice único `(recorrencia_id, data_referencia, cliente_id)` (§9), juntas a `clientes` pelo Id para o nome; ordem `data_referencia` desc, nome do cliente, Id do cliente, Id da tarefa. O total conta só as tarefas, sem a junção. Com o filtro por cliente, o planejador pode usar também o `(tenant_id, cliente_id, status)` de `tarefas`. A existência da recorrência e a do cliente do filtro são conferidas antes, cada uma com um `EXISTS` pelos filtros globais (outra empresa = inexistente, `404`).

## 8g. Sessões da conta (F20a; ADR 0020; contrato §2, `GET /auth/conta/sessoes`; design do F20, D2 e D3)

`ISessoesDaConta` (Application) com a implementação `ServicoSessoesConta` (Infrastructure, `Seguranca`). `sessoes_conta` é global (sem `TenantId` nem filtro): toda leitura e todo encerramento filtram pelo `UsuarioId` do token, e a sessão de outra conta é tratada como inexistente (`404`).

- **Lista:** as sessões da conta com `encerrada_em` nula e `expira_em` depois de agora, juntas a `vinculos` (do usuário, no tenant atual da sessão, com `IgnoreQueryFilters`, porque a lista cruza empresas da própria conta) e a `tenants` para o nome: `superficie` PORTAL quando o vínculo é de contato (`cliente_id` preenchido), com o `nome_portal` da empresa (ou o nome); senão EQUIPE com o nome. Sessão num tenant em que a conta perdeu o vínculo não aparece (o fim já a encerrou). Ordem `ultimo_uso_em` desc e Id. `atual` = Id igual ao `sid` do token. Nada vai à trilha.
- **Conferência por requisição** (`SessaoDaConta`): `EXISTS` pela chave primária, com `usuario_id`, `tenant_atual_id`, `encerrada_em` nula e `expira_em` > agora, sem rastreamento e sem cache. Medida no F20a (nota do desenvolvedor).
- **Navegador e sistema:** o analisador próprio (`NavegadorDaSessao`, Infrastructure) roda na abertura e em cada renovação; a leitura só devolve o que foi gravado.

## 8h. Prévia da anonimização de contato (F22d; RF-CLI-12; contrato §4.2; design do F22, D7)

`IConsultasCliente.PreverAnonimizacaoAsync`, depois da permissão e do `404` (`PreviaDaAnonimizacao`): três consultas pelos filtros globais, sem gravar e sem olhar a conta do portal.

- **Solicitações em aberto:** `count(*)` das do cliente com aquele `contato_id` nos quatro status da fila "Em aberto" (§6); usa `(tenant_id, cliente_id, status)`.
- **Itens na triagem:** `count(*)` com `remetente_email` igual ao e-mail do contato (§8d). Os dois são gravados pelo mesmo `Email.Normalizar`, então a igualdade basta, como na identificação do remetente. Sem índice próprio: a triagem guarda até 30 dias.
- **Outros cadastros:** os contatos dos clientes da empresa com o mesmo e-mail, menos o próprio e os anonimizados, ativos ou não, por nome do cliente.
- Contato sem e-mail: só a primeira consulta.

## 9. Onde vive no código

- Query handlers em `Acordu.Application` (namespaces `…Consultas` internos, `Acordu.Application.Portal` e `Acordu.Application.AreaOperacao` separados; §8a).
- Projeções simples: EF Core `Select` para DTO. Somas de consumo, dashboard, relatório de horas (§6b, `ConsultasRelatorioHoras`) e semelhantes: SQL em `Acordu.Infrastructure.Persistence.Consultas`, via helper que exige `TenantId` (e `ClienteId` quando portal).
- Índices criados nas migrations (lista consolidada abaixo).
- **Desempenho do relatório de horas (F16e; RNF-DES-01, F16-59; design do F16, D7; convenções §6):** dois testes de integração. `PlanoRelatorioHorasTests` roda no `dotnet test` de todo PR: semeia alguns milhares de apontamentos em duas empresas e confere pelo `EXPLAIN (FORMAT JSON)` da consulta de cada agrupamento que o plano usa o índice `(tenant_id, data)` e não faz *seq scan* em `apontamentos`; não mede tempo. `DesempenhoRelatorioHorasTests` mede tempo real e fica fora da CI (`[FatoDeDesempenho]`, categoria `Desempenho`, pulado sem `ACORDU_DESEMPENHO=1`): num Postgres próprio, ~200 mil apontamentos numa empresa (13 meses, 20 pessoas, 200 clientes, 60 contratos) e 50 mil de outra, semeados por SQL, e o relatório de 366 dias em cada agrupamento (por contrato com a comparação) e a geração do CSV, 20 vezes depois do aquecimento, com p95 < 800 ms. Roda à mão: `ACORDU_DESEMPENHO=1 dotnet test --filter Categoria=Desempenho`. PR que muda a `ConsultasRelatorioHoras` ou os índices de `apontamentos` roda de novo e anota o p95 no registro do design.
- **Desempenho do filtro "entrega não lida" (F17f; RNF-DES-01, F17-43; design do F17, D8; convenções §6):** o mesmo par de testes. `PlanoFiltroEntregaNaoLidaTests` roda no `dotnet test` de todo PR: semeia 4 mil solicitações e 800 entregas (metade lidas) em sete empresas, para a que filtra ter uma fração pequena das linhas como em produção, e confere pelo `EXPLAIN (FORMAT JSON)` do total e da página da lista (só o filtro, com os status em aberto e com um cliente) que `entregas_formais` e `leituras_entrega` são lidas por índices do F17a, que começam por `tenant_id`, sem *seq scan*. Não fixa qual índice: o planejador usa `(tenant_id, solicitacao_id)` e o único das leituras num laço aninhado quando há poucas solicitações candidatas (um cliente) e as entregas e leituras da empresa num *hash join* quando há muitas. `DesempenhoFiltroEntregaNaoLidaTests` (`[FatoDeDesempenho]`, à mão): num Postgres próprio, 50 mil solicitações e 5 mil entregas (metade lidas) numa empresa e 20 mil e 2 mil de outra, a lista filtrada sozinha, com os status em aberto e com status e ordem por prazo, 20 vezes depois do aquecimento, p95 < 800 ms. PR que muda o filtro, a `ConsultasSolicitacao.ListarAsync` ou os índices das duas tabelas roda de novo e anota o p95 no registro do design.
- **Desempenho da geração das recorrências por etiqueta (F18c; RNF-DES-03, F18-46; design do F18, D3 e D7; convenções §6):** o mesmo par de testes. `PlanoRecorrenciaEtiquetaTests` roda no `dotnet test` de todo PR: semeia sete empresas (600 clientes, 500 com uma de cinco etiquetas, recorrências por etiqueta e por cliente com oito semanas de histórico e 3 mil tarefas avulsas cada) e confere pelo `EXPLAIN (FORMAT JSON)` das consultas de verdade da geração que os clientes ativos com a etiqueta (`ClientesNoAlvoAsync`, `= ANY(etiquetas)`) vêm de um índice de `clientes` que começa por `tenant_id` (não fixa qual: o `(tenant_id, nome)` e o `(tenant_id, responsavel_id)` servem) e que os clientes que já têm a tarefa da ocorrência (`ClientesComTarefaAsync`) vêm do índice único `(recorrencia_id, data_referencia, cliente_id)`, sem *seq scan* em nenhuma das duas tabelas. Desde o F18f, também o histórico da recorrência (`TarefasAsync`, §8f): o total e a página, sem filtro, pelo mesmo índice único, e com o filtro por cliente por ele ou pelo `(tenant_id, cliente_id, status)` (o teste não fixa qual), sem *seq scan* em `tarefas` nem em `clientes`. `DesempenhoGeracaoRecorrenciasTests` (`[FatoDeDesempenho]`, à mão) mede o passo `recorrencias` do tick inteiro (o `ExecutorPorTenant` em todas as empresas, com os tetos de produção): num Postgres próprio, uma empresa no volume do RNF-DES-01 (50 mil solicitações, 200 mil apontamentos, 600 clientes, 100 mil tarefas) com cinco recorrências por etiqueta somando 500 clientes ativos no alvo e 50 por cliente, e outras dez empresas (cinco com 20 recorrências por cliente, cinco com uma por etiqueta de 200 clientes); (a) uma ocorrência devida em todas, 10 execuções, cada uma num banco restaurado de um molde; (b) sete ocorrências devidas em cada recorrência, execuções seguidas até nada mais ser devido, três vezes, conferindo os tetos e uma tarefa por recorrência, cliente e data. Critério: cada execução abaixo de 1 min (o máximo, não só o p95). Sem índice novo em `clientes` (a etiqueta é comparada dentro da empresa). PR que muda a geração, as duas consultas, os tetos ou os índices de `clientes` e `tarefas` roda de novo e anota no registro do design.
- **Desempenho das ordens das listagens (F19c; RNF-DES-01, F19-09; design do F19, D9; convenções §6):** `DesempenhoOrdemListagensTests` (`[FatoDeDesempenho]`, à mão) semeia num Postgres próprio uma empresa com 50 mil solicitações (quatro em cinco com SLA), 200 mil apontamentos, 20 pessoas, 600 clientes (com etiquetas e responsável) e contratos, 1.000 projetos, 150 recorrências (por cliente e por etiqueta, algumas pausadas e encerradas) e 200 mil registros de auditoria em 12 meses (`SemeaduraListagens`, sobre a `SemeaduraRelatorioHoras`), mais duas empresas com metade e um décimo disso, e mede a primeira página (50) de cada listagem trocada em cada ordem (a padrão e as aceitas nos dois sentidos), sem filtro e com o filtro de coluna (fila: status em aberto e prioridade; clientes: etiqueta e responsável; contratos, projetos e recorrências: cliente; auditoria: período, ação e pessoa), 20 vezes depois do aquecimento, p95 < 800 ms. Em 18/12/2026 (nuvem, 4 vCPU, 15 GB): o pior p95 foi 51 ms (fila por `-prioridade`, sem filtro); clientes, contratos, projetos e recorrências até 7 ms; auditoria até 23 ms. Medida de novo em 22/12/2026 com a prioridade pela gravidade (issue #300): fila por `prioridade` 34 ms, `-prioridade` 29 ms, pior p95 35 ms. Por isso nenhum índice novo (D9) e nenhum teste de plano: nenhuma ordem passou do limite. PR que muda a consulta de uma das seis listas, as ordens ou os índices das tabelas delas roda de novo e anota no registro do design.
- **Desempenho da exportação das listagens (F19f; F19-36; design do F19, D9; convenções §6):** `DesempenhoExportacaoListagensTests` (`[FatoDeDesempenho]`, à mão) semeia num Postgres próprio a massa do F19-09 (as três empresas do `DesempenhoOrdemListagensTests`) e mais uma empresa com exatamente 10.000 linhas em cada listagem trocada (10.000 solicitações, clientes, contratos, projetos, recorrências e registros da trilha, com 200 mil apontamentos e 20 pessoas; `SemeaduraListagens`), e mede, para cada listagem, a exportação inteira no limite pela `ExportacaoListagem` com as consultas reais (a leitura da rota `.csv`, as leituras auxiliares e a escrita do arquivo com todas as colunas, sem filtro, na ordem padrão), cinco vezes depois de um aquecimento; critério: o pior tempo abaixo de 10 s e o arquivo com o cabeçalho e as 10.000 linhas. Em 20/12/2026 (nuvem, 4 vCPU Intel Xeon 2,1 GHz, 15 GB, Postgres 17 em Testcontainers), pior / mediana: solicitações 248 / 172 ms (1,1 MiB); clientes 104 / 88 ms; contratos 286 / 181 ms; projetos 89 / 51 ms; recorrências 169 / 102 ms; auditoria 81 / 61 ms. Todas muito abaixo de 10 s; nenhum índice novo. PR que muda a consulta de uma das seis listas, um catálogo de colunas, a `ExportacaoListagem` ou os índices das tabelas delas roda de novo e anota no registro do design.
- **Desempenho da importação (F21e; RNF-DES-05, F21-58; design do F21, §1.5 R1; convenções §6):** `DesempenhoImportacaoTests` (`[FatoDeDesempenho]`, à mão) semeia num Postgres próprio duas empresas iguais, cada uma com 20 pessoas e 10.000 clientes com documento, endereço, etiquetas e dois contatos (um em cada 20 inativo depois dos mil primeiros), e mede numa delas a prévia e a confirmação de um arquivo de 1.000 linhas, todas novas, do arquivo recebido ao resultado (sem o HTTP e o JSON), cinco vezes depois de um aquecimento, voltando à massa entre elas; critério: o pior tempo abaixo de 10 s. Em 29/12/2026 (nuvem, 4 vCPU Intel Xeon 2,3 GHz, 15 GB, Postgres 17 em Testcontainers, build de Debug), pior / mediana: clientes com todas as colunas, prévia 90 / 62 ms e confirmação 404 / 318 ms; contatos de 1.000 clientes distintos, 93 / 62 ms e 403 / 351 ms; 1.000 contatos num cliente só, 56 / 56 ms e 294 / 121 ms. A procura da raiz de cada filha na guarda de só leitura (`AcorduDbContext.TenantDe`, risco R1) custa de 0,1 a 0,2 s disso e ficou como está. Cinco confirmações de clientes no limite ao mesmo tempo, em fila na trava: a última terminou em 1,6 s, longe dos 30 s do tempo-limite de comando do Npgsql, que vale para a espera (passou dele, `500` e nada gravado). O banco de produção é mais lento: uma importação no limite entra nas conferências do deploy. PR que muda a conferência, a gravação, a guarda ou os índices de `clientes` e `contatos` roda de novo e anota no registro do design.
- **Implementado (marco 1):** `IConsultasContrato` (§3), `IConsultaExtratoPortal` (§4, em `Acordu.Application.Portal.Extrato`) e `IConsultasProjeto` (§7). No banco de horas, o saldo acumula até o fim do período ou até hoje, o que vier antes. No extrato, apontamento visível de tarefa sem solicitação usa o título da tarefa se ela for visível, senão "Atendimento"; a ordem é (data, número da solicitação, id do apontamento). Os índices sobre colunas do relógio (`prazo_resolucao`, `limite_risco`) são SQL acrescentado à migration `ConsultasHoras`; um teste confere que existem.

| Tabela | Índice |
|---|---|
| `apontamentos` | `(tenant_id, contrato_id, data) INCLUDE (duracao_minutos, faturavel)`; `(tenant_id, cliente_id, data)`; `(tenant_id, usuario_id, data)`; `(tenant_id, data) INCLUDE (usuario_id, cliente_id, contrato_id, duracao_minutos, faturavel)` — relatório de horas (§6b, migration `IndiceDoRelatorioDeHoras`, F16a) |
| `solicitacoes` | `(tenant_id, numero)` único; `(tenant_id, status, prazo_resolucao)`; `(tenant_id, status, limite_risco)`; `(tenant_id, cliente_id, status)`; GIN `busca_tsv`; GIN trgm `titulo` |
| `tarefas` | `(recorrencia_id, data_referencia, cliente_id)` único parcial (`recorrencia_id IS NOT NULL`) — uma tarefa por recorrência, data e cliente (RF-REC-03; migration `RecorrenciaPorEtiqueta`, F18a, no lugar do `(recorrencia_id, data_referencia)`); o prefixo serve as tarefas de uma ocorrência e o histórico da recorrência (F18, design D2); `(tenant_id, responsavel_id, status)`; `(tenant_id, solicitacao_id)`; `(tenant_id, projeto_id)` |
| `interacoes` | `(tenant_id, solicitacao_id, criado_em)` |
| `entregas_formais` | `(tenant_id, anexo_id)` único — uma entrega por anexo, a busca da entrega pelo anexo e a marcação simultânea (F17); `(tenant_id, solicitacao_id)` — entregas da solicitação na conversa e o filtro "entrega não lida" (F17, design D8); `(tenant_id, cliente_id)` — filtro de cliente e dados de exemplo (migration `EntregasFormais`, F17a) |
| `leituras_entrega` | `(tenant_id, entrega_id, contato_id, via)` único — uma leitura por (entrega, contato, via), as leituras da entrega e o `NOT EXISTS` do filtro "entrega não lida" (F17, design D4 e D8); `(tenant_id, cliente_id)` — filtro de cliente e dados de exemplo (migration `EntregasFormais`, F17a) |
| `recorrencias` | `(status, proxima_data)` — varredura do agendador entre tenants; `(tenant_id, cliente_id)` — filtro de cliente, agora declarado à mão (`cliente_id` anulável na recorrência por etiqueta, F18a); `CHECK` `ck_recorrencias_alvo` (um e só um de `cliente_id` e `etiqueta`, `contrato_id` só com cliente, `tipo_contrato` só com etiqueta; migration `RecorrenciaPorEtiqueta`) |
| `auditoria` | `(tenant_id, ocorrido_em)` — tela; `(ocorrido_em)` — expurgo de 12 meses |
| `contatos` | `(cliente_id, email)` único parcial (`ativo`); `(usuario_id)`; `(cliente_id, numero_anonimizacao)` único parcial (`numero_anonimizacao IS NOT NULL`) — um rótulo por contato do cliente (migration `AnonimizacaoDeContato`, F22a) |
| `convites_portal` | `(token_hash)` único parcial; `(tenant_id, cliente_id, contato_id)`. **Sem índice por `usuario_id`**, que a regra do autor (§8c) procura: medido em 30/12/2026 (`DesempenhoNomeDeAutorTests`, à mão; 11 empresas com 4.000 convites aceitos cada, 50.000 registros de trilha e de feed; nuvem, 4 vCPU, Postgres 17 em Testcontainers, build de Debug), p95 da trilha com 100 linhas 32 ms, pela conta 17 ms, pelo contato 42 ms, do feed 21 ms; só a parte dos autores, 16 ms. Rever se a tabela passar muito disso |
| `itens_triagem_email` | `(tenant_id, recebido_em)` — lista do mais novo, resumo e expurgo de 30 dias (F15h, F15k) |
| `ajustes_saldo` | `(tenant_id, contrato_id, data)` |
| `sessoes_conta` | `(usuario_id, encerrada_em)` — lista da conta e fins por usuário; `(tenant_atual_id)` — fins por empresa e expurgo da empresa (migration `SessoesDaConta`, F20a, global) |
| `refresh_tokens` | `(sessao_id)` — refresh da sessão no encerramento, FK com cascata (F20a) |

---

## 10. Parâmetros e defaults

| Parâmetro | Default |
|---|---|
| Limiares de consumo | 80% e 100% |
| Limite de "em risco" | 75% do tempo útil |
| Semelhantes: máximo / relevância mínima | 5 / 0,15 |
| Franquia com vigência parcial no mês | cheia (sem pró-rata) |
| Descrição de linha não visível no extrato | "Atendimento" |
| Máximo de linhas de um CSV de listagem (`Exportacao__MaximoLinhas`, §6c) | 10.000 |
| Retenção da sessão da conta terminada e dos refresh tokens soltos (`expurgo-sessoes`, §8g) | 30 dias depois do fim |
| Navegador não reconhecido na lista de sessões (§8g) | "Navegador desconhecido", sistema vazio |

---

## 11. Casos de borda (checklist de teste)

- Contrato sem apontamentos → consumido 0; saldo = franquia.
- Excedente (consumido > franquia) → saldo negativo, percentual > 100.
- Banco de horas com recarga no meio do mês → saldo acumulado correto antes e depois.
- Apontamento não faturável → fora do consumo e do extrato; dentro de `naoFaturavel` e do dashboard.
- Faturável não visível → linha "Atendimento" no extrato; total bate.
- Exclusão de apontamento → limiar desce e é rearmado; não notifica.
- Solicitação pausada → situação congelada; não entra em "em risco" enquanto pausada.
- Solicitação sem contrato → SEM_SLA; fora dos indicadores de cumprimento.
- Semelhantes: título com erro de digitação → encontrado por trigrama; solicitação de outro tenant → nunca aparece.
- Triagem: item de outra empresa → nem na lista, nem no resumo, nem pelo id (`404`); anexo de outro item ou de item já tratado → `404`; contato do portal → `403` na rota e nada no contexto dele; item de 30 dias ou mais → apagado pelo diário com os anexos, inclusive na empresa só leitura.
- Relatório de horas por contrato (§6b): contrato sem apontamento no período → fora das linhas, mesmo com o banco de horas negativo; mês do período fora da vigência do contrato → sem comparação daquele mês; período de 13 meses (366 dias) → até 13 comparações por MENSAL_FIXO, em duas consultas só; não faturável → nas horas da linha e fora do consumido; contrato SUSPENSO ou ENCERRADO → conta na linha dele e compara nos meses da vigência.
- Entrega formal (§8e): desmarcada → o anexo volta a `entrega: null` na conversa e o detalhe dá `404`; desmarcada e marcada de novo → começa sem leitura (a linha é nova); lida por um contato e não por outro → conta como lida, com a primeira leitura de quem leu antes; contato que leu e foi inativado → as leituras continuam, com o nome; anexo de comentário de tarefa ou da triagem → sem `entrega` (outro DTO). Filtro "entrega não lida" (F17f): a desmarcada some do filtro; a lida por um contato e não por outro não entra; a solicitação com uma entrega lida e outra não entra; a desmarcada e marcada de novo volta a entrar (sem leitura); contato renomeado não a devolve; entrega de outra empresa nunca entra.
- Prévia da anonimização (§8h; F22d): solicitação resolvida, fechada ou cancelada → não conta; e-mail da triagem com outra caixa → conta; contato sem e-mail → `0` e lista vazia, mesmo com outro cadastro sem e-mail; mesmo e-mail no mesmo cliente, inativo ou em cliente inativo → aparece; já anonimizado ou de outra empresa → não aparece.
- Autor anonimizado (§8c; F22a): mensagem no mesmo instante do aceite → já é do contato daquele convite; conta de dois contatos, um depois do outro → só o período do anonimizado muda; conta que passou à equipe → o que fez pela equipe continua com o nome; a mesma conta em outra empresa → nada muda lá; contato que já não tinha acesso → o rótulo do mesmo jeito; conta ligada ao contato sem convite (só na demonstração) → continua com o nome da conta.
- Geração das recorrências por etiqueta (F18b, F18c; contrato §10): cliente inativo com a etiqueta → não recebe, e a data passa; etiqueta com outra grafia (maiúscula, sem acento) → fora do alvo; nenhum cliente no alvo → a data passa sem acumular e a recorrência continua ATIVA; ocorrência pela metade (falha ou deploy entre dois lotes) → a data fica parada e a execução seguinte cria só as que faltam; ocorrência cortada pelo teto da empresa ou do tick → idem, e a ordem das datas continua na execução seguinte; teto que acaba junto com a ocorrência → ela conclui e a seguinte fica para a próxima execução; empresa que encontra o orçamento do tick zerado → não lê nada; pausada ou encerrada → nada; retomada → a primeira ocorrência desde a retomada, para todos; regra que acaba → encerra sozinha; empresa só leitura → nada, e na volta as datas anteriores ao dia da volta passam; cliente de outra empresa com a mesma etiqueta → nunca entra.
- Leituras da recorrência por etiqueta (F18f; §8f): cliente inativo com a etiqueta → fora dos clientes no alvo e da quantidade; grafia diferente → fora; etiqueta sem nenhum cliente ativo → quantidade zero e lista vazia; cliente sem contrato do tipo, com ele SUSPENSO ou fora da vigência hoje, ou recorrência "sem contrato" → `temContrato` falso; ENCERRADO que ainda cobre hoje e ATIVO do mesmo tipo → o ATIVO; leitura sem `contrato.ver` → `contrato` nulo e `temContrato` preenchido; responsável do cliente que saiu da equipe → o da recorrência, ou nenhum; cliente de outra empresa com a mesma etiqueta → nunca aparece nem conta (nem na prévia nem na lista); filtro da lista pelo cliente inativo → não acha a por etiqueta; histórico filtrado por cliente de outra empresa → `404`, igual ao inexistente; cliente da empresa sem tarefa → página vazia.
- Horas de tarefa gerada por recorrência por etiqueta (F18d; contrato §9): cliente sem contrato do tipo, ou com ele SUSPENSO ou fora da vigência na data → avulso, fora de todo extrato; recorrência "sem contrato" → avulso para todos; contrato renovado (um termina em 30/11, outro começa em 01/12) → cada apontamento consome o vigente na data dele, e um ENCERRADO que ainda cobre a data vale se não houver ATIVO; mudar depois o tipo da recorrência ou o contrato → o apontamento feito não muda; contato do cliente A → só as horas de A no extrato, sem a etiqueta nem os outros clientes; modelo não visível → "Atendimento" no lugar do título.
- Evolução do consumo (§3.6; F19l): contrato com menos de 12 meses de vigência → só desde o mês do início (o mês parcial conta); encerrado → nenhum mês depois do fim, mesmo com `ate` depois dele; janela toda fora da vigência → `meses` vazio, sem erro; mês sem apontamento nem ajuste → consumido zero e, no banco de horas, o acumulado do mês anterior; apontamento ou ajuste antes da janela → só no acumulado; depois de hoje no mês corrente → no consumido do mês e fora do acumulado; `ate` em `0001-05` ou `9999-12` → a janela cortada no calendário, sem erro; `ate` fora de `yyyy-MM` → `400` em `errors.ate`, sem ler; contrato de outra empresa ou de outro cliente → nulo na consulta, `404` na rota.
- Ordem das listagens (§6c; F19c): muitas linhas com o mesmo valor na coluna da ordem (mesma prioridade, mesmo nome, mesma data) → cada linha uma vez só ao percorrer as páginas, pelo desempate da ordem padrão e do Id; projeto sem prazo e recorrência sem próxima data → no fim em `prazo` e em `-prazo` (e em `proximaData` e `-proximaData`); ordem pelo nome com outra empresa que tem nomes entre os da empresa → a posição de cada linha não muda; `?ordem=xyz`, `-`, `Nome` → `400` em `errors.ordem`.
- Exportação das listagens, F19f: a auditoria sem a coluna do IP nem dos `dados` (`?coluna=ip` → `400` em `errors.coluna`); registro sem pessoa → "Sistema"; alvo que é solicitação → `Solicitação #N`, outro alvo → tipo e Id, sem alvo → vazio; data inválida em `de` ou `ate`, ou `ate` antes de `de` (`400` em `errors.ate`, na lista também) → o mesmo `400` da lista, sem arquivo; recorrência por etiqueta → etiqueta, clientes no alvo e "Alvo vazio" (só na não encerrada), responsável "O de cada cliente"; responsável fora da equipe → "Pessoa que saiu"; próxima data só na ativa; projeto em andamento com o prazo antes de hoje no fuso → "Atrasado" Sim, sem prazo ou concluído → Não.
- Exportação das listagens (§6c; F19e): lista vazia nos filtros → só o cabeçalho; exatamente o máximo de linhas → o arquivo inteiro; uma a mais → `422`, sem arquivo; a lista muda entre a tela e a exportação → o arquivo traz o estado da leitura da exportação; nome, título ou etiqueta que começa por `=`, `+`, `-` ou `@`, ou com `;`, aspas ou quebra de linha → apóstrofo na frente e campo entre aspas, sem deslocar colunas; `?coluna=xyz` sozinha ou com válidas → `400` em `errors.coluna`, antes de ler.
- Importação de clientes (§6d; F21b): mesmo nome e documentos diferentes → dois clientes; linha sem documento e cadastrado com documento, ou o contrário, e o mesmo nome → já existe; cliente inativo → já existe; cliente só de exemplo → novo; "Exemplo" com Sim que coincide com cliente real → com erro; a primeira linha com erro e a segunda igual sem erro → a segunda segue, e só as próximas são repetidas; duas pessoas da equipe com o mesmo nome → erro diferente de ninguém com o nome; mesmo documento, nome ou pessoa em outra empresa → a mesma resposta de quando não existe; uma ou mil linhas → as mesmas consultas.
- Importação de contatos (§6d; F21d): documento de um cliente e nome de outro → vale o documento; documento sem cliente e nome cadastrado → erro, sem ligar pelo nome; dois clientes com o dado, um deles inativo → erro; cliente só de exemplo ou de outra empresa → não encontrado; e-mail de contato inativo ou de outro cliente → nova; o mesmo cliente por documento numa linha e por nome noutra, com o mesmo e-mail → repetida; contato que já existe num cliente inativo → já existe; uma ou mil linhas → as mesmas consultas. Na confirmação (F21e): contato que a ficha grava entre a leitura e a gravação → `409`, nada gravado; ficha editada no mesmo instante → as duas gravações ficam.
- Contato com escopo PROPRIAS → extrato do contrato **continua** visível? **Não** no v1: escopo PROPRIAS vê só suas solicitações e não vê extrato (o extrato expõe trabalho pedido por colegas). Registrado aqui para validar com usuários.

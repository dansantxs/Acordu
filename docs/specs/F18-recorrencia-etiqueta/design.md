# Design — F18: recorrência aplicada a todos os clientes com uma etiqueta

Spec: [spec.md](spec.md). Processo: skill `fabrica:processo` §3.3 (plugin `fabrica`) e `docs/processo.md`. ADRs: 0001, 0002, 0004, 0008, 0009, 0010, 0015, 0017. Sem ADR novo: a única D que vale além do marco (D1, raiz com cliente opcional) vira convenção (convenções §1, "Raiz com cliente opcional"), no molde do que a `Tarefa` sem cliente já faz, e o ADR 0002 ganha uma nota apontando para ela, sem mudar a decisão (§2).

| | |
|---|---|
| **Status** | Aprovado |
| **Data** | 12/12/2026 |
| **Issue** | #210 |

Os comportamentos estão nos cenários; aqui fica o **como**. Enquanto o G2 não decide as perguntas da spec §4, valem as recomendações; a §1.1 diz o que muda com cada resposta. A recorrência por etiqueta é a mesma raiz `RecorrenciaTarefa`, com outro alvo; as tarefas geradas são tarefas comuns, cada uma com o cliente dela, e o portal, o extrato e o consumo continuam lendo só tarefas e apontamentos.

## 1. Decisões

Proposto. O G2 (merge do PR de spec e design) registra a escolha de cada D; "seguindo as recomendações" vale para todas.

1. **D1 — Como modelar o alvo sem quebrar o isolamento por cliente** (F18-01, F18-14, F18-17, F18-22, F18-41, F18-44, F18-45; ADR 0002). Convenção nova (convenções §1, "Raiz com cliente opcional").
   - (a) **Recomendado.** **Uma raiz só, com cliente opcional.** `RecorrenciaTarefa` deixa de herdar `RaizComCliente` e passa a herdar `EntidadeBase` com:
     - `Guid? ClienteId` (alvo cliente) ou `string? Etiqueta` (alvo etiqueta), exatamente um dos dois, fixado na criação (pergunta 5): fábricas `Criar(..., clienteId, contratoId, ...)` (a de hoje) e `CriarPorEtiqueta(..., etiqueta, tipoContrato, ...)`;
     - `TipoContrato? TipoContrato` só na por etiqueta (nulo = "sem contrato"); `ContratoId` só na por cliente;
     - `AlterarEtiqueta(etiqueta)` e `AlterarTipoContrato(tipo)` (recusam na por cliente e na ENCERRADA, como os `Alterar*` de hoje); `AlterarContrato` recusa na por etiqueta;
     - a etiqueta passa pela mesma normalização da etiqueta do cliente (aparada, espaços internos simples, até `LimitesTexto.Etiqueta`), extraída do `Cliente.DefinirEtiquetas` para uma função do Domain (`Common.Etiquetas.Normalizar`) usada pelos dois (F18-03, F18-04).

     No banco, as invariantes repetidas por `CHECK` (`ck_recorrencias_alvo`): um e só um de `cliente_id` e `etiqueta`; `contrato_id` só com cliente; `tipo_contrato` só com etiqueta. Isolamento: filtro `cliente` próprio, `!EhCliente || ClienteId == cliente do contexto` (a por etiqueta nunca aparece ao contato), caso `RecorrenciaTarefa` no `AcorduDbContext.ClienteDe` (a guarda recusa ao contato gravar a sem cliente), índice `(tenant_id, cliente_id)` declarado à mão. É exatamente o que a `Tarefa` sem cliente já faz desde o marco 1; os testes de isolamento ganham uma recorrência por etiqueta (convenção nova).

     Por quê: agenda, Panorama, prévia, transições, versão, trilha de sinais, só leitura e expurgo continuam com uma tabela e um tipo; o portal não tem rota de recorrência (contrato §12) e a por etiqueta nem passa pelo filtro dele; a `Tarefa` gerada continua com `ClienteId` preenchido, então o isolamento do que o contato vê (tarefas, apontamentos, extrato) não muda. O ADR 0002 pede `ClienteId` desnormalizado em "toda raiz ligada a cliente"; a por etiqueta não é ligada a um cliente, e o nulo é fixado na criação e imutável, como na `Tarefa` sem cliente.
   - (b) Value object `AlvoRecorrencia` (cliente com contrato, ou etiqueta com tipo) owned pela raiz: domínio mais expressivo, mas o `ClienteId` precisa continuar coluna própria para o filtro sem join (ADR 0002), então o VO vira as mesmas colunas com um mapeamento mais difícil (owned com colunas anuláveis e `CHECK`) e nenhuma garantia a mais que as fábricas e o `CHECK` do (a).
   - (c) Raiz nova `RecorrenciaPorEtiqueta`, em tabela própria, sem cliente: a `RecorrenciaTarefa` fica intocada (o rollback de código é sempre seguro, §1.3), mas `Tarefa.RecorrenciaId` passa a apontar para duas tabelas e lista, detalhe, prévia, transições, agenda, calendário, Panorama, sinais e classificações dobram ou viram união de duas consultas.
   - (d) Uma `RecorrenciaTarefa` por cliente, mantida em sincronia com as etiquetas por uma regra "mãe": cada tarefa continua com recorrência de cliente, mas ganhar ou perder a etiqueta passa a criar e encerrar recorrências (gatilho na edição do cliente ou varredura), editar a mãe vira editar N filhas, e o histórico se espalha.

2. **D2 — Idempotência por recorrência, cliente e data** (F18-17, F18-26, F18-27; RF-REC-03 ajustado).
   - (a) **Recomendado.** Uma migration, `RecorrenciaPorEtiqueta`, no F18a e só nele:
     - `recorrencias`: `cliente_id` passa a aceitar nulo; colunas novas `etiqueta varchar(30)` e `tipo_contrato text` (enum como texto, convenções §1), ambas anuláveis; o `CHECK` do D1; o índice `(tenant_id, cliente_id)` continua (agora declarado à mão);
     - `tarefas`: o índice único parcial `ix_tarefas_recorrencia_id_data_referencia` dá lugar a `(recorrencia_id, data_referencia, cliente_id)` único, com o mesmo filtro `recorrencia_id IS NOT NULL`.

     Na recorrência por cliente o `cliente_id` da tarefa é sempre o da recorrência (fixo nas duas), então o índice novo barra exatamente o que o antigo barrava (F18-17); na por etiqueta, barra a segunda tarefa do mesmo cliente na mesma data. A ordem das colunas serve às três leituras novas pelo prefixo: tarefas de uma ocorrência (`recorrencia_id, data_referencia`, retomada do D3), histórico da recorrência (`recorrencia_id`, da data mais recente, D5) e o `NOT EXISTS` da geração. Sem `tenant_id` na frente, como o índice de hoje: o Id da recorrência é único entre empresas e o filtro de tenant vem junto.
   - (b) Manter o índice antigo e acrescentar outro com o cliente: impossível, porque o antigo barraria a segunda tarefa de qualquer ocorrência por etiqueta e a `tarefas` não sabe o tipo do alvo.
   - (c) Coluna `alvo_etiqueta` em `tarefas` e dois índices parciais: o mesmo efeito do (a), com uma coluna desnormalizada a mais só para escolher o índice.

   A migration troca um índice e relaxa um `NOT NULL`: é aditiva para o código anterior enquanto não houver linha com `cliente_id` nulo (§1.3, risco 1). O `Down` recria o índice antigo e o `NOT NULL` (só desfaz o esquema; com linhas por etiqueta gravadas ele falha, o que é o desejado).

3. **D3 — Geração: tetos, ordem, lotes, transação e retomada** (F18-25 a F18-33, F18-37, F18-46; pergunta 8; RNF-DES-03).
   - (a) **Recomendado.** **Uma ocorrência por vez, na ordem das datas, só com os clientes que faltam, gravadas em lotes de até 100 tarefas, com dois tetos de tarefas por execução: 1.000 por empresa e 5.000 no tick inteiro; a próxima data só avança no commit que leva a última tarefa da ocorrência.** No Domain, `GerarDevidas` dá lugar a dois métodos puros, para a Application decidir quando a data avança:
     - `ProximaDevida(hoje)`: a próxima data de referência já devida (data − antecedência ≤ hoje), ou nula (fora de ATIVA, regra esgotada ou nada devido); não muda nada;
     - `ConcluirOcorrencia(data)`: avança a `ProximaData` para a ocorrência seguinte a `data` (e encerra a recorrência quando a regra acaba, como hoje); recusa data diferente da `ProximaData`.

     A `GeracaoRecorrencias`, numa empresa:
     1. lê as recorrências devidas com a próxima data (`DevidasAsync`, já ordenada por `proxima_data, id`) e as põe numa fila em memória pela ocorrência devida `(data, id da recorrência)`: a primeira da fila é sempre a ocorrência mais antiga da empresa, de qualquer recorrência (F18-37, "na ordem das datas de referência");
     2. tira a primeira, `d = ProximaDevida(hoje)`; data anterior ao dia da volta do só leitura → `ConcluirOcorrencia(d)` sem gerar (F18-42, como hoje);
     3. clientes no alvo **agora**: por cliente, o cliente se ativo (como hoje); por etiqueta, os ativos da empresa com a etiqueta exata (`IConsultasRecorrencia.ClientesNoAlvoAsync`, D5), pelo Id;
     4. menos os que já têm a tarefa de `(recorrência, d)` (`ClientesComTarefaAsync`, pelo índice do D2);
     5. cria as tarefas dos que faltam (cliente, responsável pela regra da pergunta 2), até o que resta do teto; cada 100 tarefas pendentes, de uma ou mais ocorrências, viram um commit (`TarefasPorLote = 100`). Se todos os que faltavam couberam, `ConcluirOcorrencia(d)` entra no commit que leva a última tarefa da ocorrência (sem cliente faltando, no próximo commit, F18-32) e a recorrência volta à fila com a ocorrência seguinte, se ela também já é devida; se não couberam, a `ProximaData` fica em `d` e a empresa para ali;
     6. repete até a fila esvaziar ou um teto acabar, e grava o que ficou pendente num último commit.

     **Os tetos.** `TarefasPorEmpresa = 1.000` por empresa e execução, e `TarefasPorExecucao = 5.000` no passo `recorrencias` do tick inteiro, num orçamento (`OrcamentoGeracao`) criado pelo `JobsEndpoints` e repartido entre as empresas na ordem do `ExecutorPorTenant` (pelo Id, como hoje); a empresa que encontra o orçamento zerado sai sem ler nada e fica para o tick seguinte. Contam só as tarefas criadas. Os números, contra o RNF-DES-03 (tudo em menos de 1 min por execução) e os lotes de 100:
     - 1.000 é o dobro do volume de referência da pergunta 8 (500 clientes no alvo por empresa): uma ocorrência devida de todas as recorrências por etiqueta cabe numa execução (F18-46, caso a), e só o atraso transborda. Com o tick a cada 15 min no expediente (`acordu-tick`, deploy e CI), uma semana parada com 500 clientes diários (3.500 tarefas) põe em dia em 4 ticks, uma hora;
     - 5.000 são 50 lotes de 100 (tarefa, itens do checklist e mensagem de outbox de cada uma): na ordem de meio segundo por lote no Neon pelo pooler, ~25 s, metade do minuto, com folga para acordar o banco e para os outros passos do tick (outbox, alertas). Sem o teto do tick, onze empresas atrasadas ao mesmo tempo já passariam do minuto;
     - são constantes da Application (`OpcoesGeracaoRecorrencias`, registradas no DI, sem variável de ambiente nova); os testes funcionais trocam por números pequenos pelo `WebApplicationFactory` para exercitar o transbordo (F18-37). Se a medição do D7 passar do minuto, o F18c baixa os números e anota no registro; nenhum cenário muda.

     **Convívio com o teto de 100 ocorrências de hoje.** Fica, por recorrência e execução, contando também as ocorrências que passam sem tarefa (cliente inativo, alvo vazio, volta do só leitura): limita o trabalho que não cria tarefa e que o teto de tarefas não conta (uma regra diária parada há um ano com a etiqueta sem clientes). A recorrência que chega a 100 sai da fila; as outras seguem.

     **Retomada.** Interrompida no meio (falha, deploy, teto), a ocorrência fica com a `ProximaData` parada em `d` e parte das tarefas gravadas, porque o avanço só vai no commit da última tarefa dela; a próxima execução refaz os passos 3 e 4 e cria só as que faltam, sem duplicar nem pular (F18-27, F18-37). Enquanto a ocorrência não termina, o alvo é o do momento de cada execução: quem ganha a etiqueta entre duas execuções que completam a mesma ocorrência a recebe, e quem a perde não (a ocorrência "é gerada" quando termina; F18-29 trata da ocorrência já terminada). A recorrência por cliente passa pelo mesmo laço com um alvo de no máximo um cliente: as tarefas dela entram nos mesmos lotes (mesma idempotência, F18-17). Duas execuções juntas esbarram no índice do D2 (F18-26), como hoje.

     Por quê: transações curtas no Neon (pooler em modo transação, ADR 0010), uma falha num lote não refaz os anteriores, a retomada não precisa de estado novo (o que falta sai do índice), e o tempo de cada execução fica limitado pelo número de tarefas, não pelo tamanho da etiqueta nem pelos dias parados.
   - (b) **Uma transação por ocorrência** (todos os clientes e o avanço juntos): mais simples, e a interrupção desfaz tudo; mas a transação cresce com a etiqueta (500 clientes ≈ 2.500 linhas presas numa conexão do pooler), o teto teria de caber ocorrências inteiras e um cliente com problema trava a ocorrência inteira a cada execução, para todos.
   - (c) **Um commit por cliente**: retomada igual ao (a), mas 500 idas e voltas ao banco por ocorrência (latência do Neon a cada commit), o que come o minuto do RNF-DES-03.
   - (d) **Cursor de progresso na recorrência** (data em geração e último cliente feito): explícito, mas estado novo para manter, e ainda precisa do índice para a corrida; o `NOT EXISTS` do (a) já diz o que falta.
   - (e) **Só o teto por empresa**, sem o do tick: mais simples (nada passa entre as empresas), mas o tempo da execução cresce com o número de empresas atrasadas ao mesmo tempo (o agendador parado vale para todas), sem limite.
   - (f) **Teto por tempo** (parar a geração depois de N segundos): segue a máquina e o banco, mas o resultado de cada execução deixa de ser determinístico e os testes do F18-37 dependem do relógio real.
   - (g) **Ordem por recorrência** (todas as datas de uma, depois a outra, como hoje): mais simples, mas com o teto uma recorrência atrasada ocuparia as execuções enquanto a data mais antiga de outra espera, contra o "na ordem das datas" do F18-37.

4. **D4 — Contrato do apontamento na tarefa gerada por etiqueta** (F18-47 a F18-51; pergunta 1; ADR 0004).
   - (a) **Recomendado.** **Resolvido no apontamento, pelo tipo, e congelado nele.** O `ComandosApontamento.ContratoDaTarefaAsync` continua com a ordem solicitação → projeto → recorrência; na recorrência por etiqueta, em vez do `ContratoId` da recorrência, pede os contratos do cliente da tarefa do `TipoContrato` da recorrência com a vigência contendo a data do apontamento e não SUSPENSOS (`IConsultasContrato.DoTipoNaDataAsync`), e uma função pura da Application, `Recorrencias/ContratoDaOcorrencia.Escolher`, decide: nenhum → avulso; mais de um (um ENCERRADO e um ATIVO cuja vigência se cruza, que o RF-CTR-02 não impede) → o ATIVO, depois o de início mais recente. "Sem contrato" → avulso sem consulta (F18-49). O `ContratoValidoNaDataAsync` de hoje continua depois (vigência e SUSPENSO, F18-48). O `ContratoId` vai para o apontamento e não muda mais (ADR 0004, item 4; F18-51); a renovação (um contrato termina, outro começa) não pede edição da recorrência (F18-50). A mesma função, com a data de hoje, dá o contrato que a tela mostra nos clientes no alvo (F18-18, F18-21).
   - (b) Congelar o contrato na geração (coluna `contrato_id` na tarefa): é a opção (a) da pergunta 1; coluna nova em `tarefas`, e a tarefa gerada em 28/11 para 01/12 consumiria o contrato que terminou em 30/11.
   - (c) Gravar na recorrência um mapa cliente → contrato: fica velho a cada renovação e a cada cliente que entra na etiqueta.

5. **D5 — Rotas, campos e erros** (F18-01 a F18-16, F18-18 a F18-24, F18-52, F18-55, F18-61, F18-68 a F18-75).
   - (a) **Recomendado.** Nas rotas de hoje (contrato §10), com campos novos, e três leituras novas:
     - `POST /recorrencias`: `clienteId` passa a opcional; novos `etiqueta` e `tipoContrato` (`MENSAL_FIXO`, `BANCO_HORAS`, `AVULSO`; ausente ou nulo = sem contrato). Cliente e etiqueta juntos ou nenhum dos dois → `400` em `errors.alvo` (F18-02); `contratoId` com etiqueta → `errors.contratoId` (F18-06); `tipoContrato` com cliente → `errors.tipoContrato`; valor desconhecido → `errors.tipoContrato` (F18-07). O `tipoContrato` é lido como texto e convertido com `ErroDeCampo.Criar`, como o `entregaNaoLida` do F17f: o enum no binding cairia no `400` sem `errors`.
     - `PATCH /recorrencias/{id}`: na por etiqueta, `etiqueta`, `tipoContrato`, `modelo` e `regra` completos; `clienteId` presente → `errors.alvo` (F18-10); na por cliente, `etiqueta` presente → `errors.alvo` (o resto como hoje). Etiqueta, modelo e tipo valem da próxima ocorrência em diante; a regra recalcula como hoje (F18-09).
     - Detalhe e lista ganham `tipoAlvo` (`CLIENTE`, `ETIQUETA`), `etiqueta`, `tipoContrato` e `quantidadeClientes` (só na por etiqueta, os clientes no alvo hoje); `clienteId` e `clienteNome` ficam nulos na por etiqueta (F18-05, F18-55). O filtro `?clienteId=` da lista traz as do cliente e as por etiqueta que o alcançam hoje (cliente ativo com a etiqueta).
     - `GET /recorrencias/{id}/clientes` (`recorrencia.ver`) → `{ quantidade, itens: [{ cliente: { id, nome }, temContrato, contrato: { id, tipo, inicio, fim } | null, responsavel: { id, nome } | null }] }`, pelo nome, sem paginação (a etiqueta é o limite; 500 linhas curtas). `temContrato` diz se o cliente tem hoje contrato do tipo da recorrência (falso = "horas avulsas", F18-21) e vem sempre; `contrato` só vem para quem tem `contrato.ver` e é nulo para os outros, mesmo quando `temContrato` é verdadeiro (F18-18, F18-75, como o F16-28 tira a comparação de quem não a pode ver). Um campo só, nulo também para "sem permissão", deixaria a tela sem distinguir "horas avulsas" de "não pode ver". `responsavel` pela regra da pergunta 2. Na recorrência por cliente responde o cliente dela (se ativo), com o contrato da recorrência e o responsável do modelo, pelas mesmas regras e a mesma forma.
     - `GET /recorrencias/alvo?etiqueta=&tipoContrato=&responsavelId=` (`recorrencia.ver`) → a mesma resposta, sem salvar, para o formulário (F18-61, F18-71, F18-73, F18-75). A etiqueta passa pelo `Etiquetas.Normalizar`: vazia, só espaços ou acima de 30 caracteres → `400` em `errors.etiqueta` (F18-72, as mensagens do F18-03); `tipoContrato` desconhecido → `errors.tipoContrato`; ausente = sem contrato. `responsavelId` fora da equipe não é erro (a prévia não grava): conta como sem responsável da recorrência, como a geração faria.
     - `GET /recorrencias/{id}/tarefas?clienteId=&pagina=&tamanhoPagina=` (`recorrencia.ver` **e** `tarefa.ver`) → página de `{ tarefaId, dataReferencia, titulo, status, cliente: { id, nome } }`, da data mais recente, e pelo nome do cliente dentro da data (F18-52). A tela agrupa por data. `clienteId` de outra empresa ou que não existe → `404` (F18-69), a mesma resposta, conferido pelo filtro de empresa, como no relatório de horas (read side §6b); cliente da empresa que nunca recebeu tarefa dela → página vazia.
     - Permissões e erros das leituras (todas seguem no só leitura): a política da rota dá o `403` antes de tudo, sem `recorrencia.ver` nas três (F18-24, F18-74) e sem `tarefa.ver` no histórico, com ou sem `recorrencia.ver` (F18-68); o contato cai no `403` do grupo interno (F18-14). Depois, recorrência de outra empresa ou que não existe → `404` nas duas rotas com `{id}` (F18-70), pelo filtro de empresa, sem dizer qual dos dois; depois, o `clienteId` do histórico (F18-69) e os parâmetros da prévia (F18-72). Os clientes no alvo e a prévia saem da mesma consulta pelo filtro de empresa, e o cliente de outra empresa nunca entra (F18-22, F18-73).
     - Nenhum erro novo, nenhuma permissão nova. Ordem de sempre nas gravações (ADR 0015): permissão → `404` → corpo → só leitura no `SaveChanges` (F18-13, F18-15, F18-16).
   - (b) Corpo com `alvo: { tipo, clienteId | etiqueta }`: mais explícito, mas quebra o corpo de quem já cria recorrência por cliente (o front e os testes de hoje).
   - (c) Rotas próprias (`/recorrencias-etiqueta`): duplica as transições, a prévia e a lista, e o filtro por cliente teria de juntar duas rotas.

6. **D6 — Agenda, calendário e Panorama** (F18-57 a F18-59; pergunta 7; contrato §11, §11b, §11d).
   - (a) **Recomendado.** Um item por recorrência e data, com o alvo de hoje:
     - `ConsultasAgenda.RecorrenciasAsync` devolve as por etiqueta com o alvo de hoje numa consulta só para todas (recorrências ATIVAS com `proxima_data ≤ fim` × clientes ativos da empresa com a etiqueta: `cliente_id`, `responsavel_id`), e a Application calcula, com a lista da equipe que a agenda já lê (`EquipeAsync`), a quantidade de clientes e os **responsáveis**: as pessoas da equipe que seriam responsáveis por ao menos uma tarefa (regra da pergunta 2);
     - agenda: `ItemAgendaDto` ganha `etiqueta`, `quantidadeClientes` e `responsaveis` (lista); `cliente` e `responsavel` nulos no item por etiqueta. Filtro `clienteId`: o cliente está no alvo hoje; filtro `responsavelId`: a pessoa está em `responsaveis` (F18-58). Na linha do tempo e no plano da semana, o item entra na faixa de cada pessoa de `responsaveis` e em "Sem responsável" quando a lista vem vazia;
     - calendário: o feed da pessoa traz o item se ela está em `responsaveis`, título `{título} · {etiqueta} (prevista)`, discreto "Tarefa recorrente", `UID` de hoje (`recorrencia-{id}-{aaaammdd}`) (F18-59);
     - Panorama: `proximasRecorrentes[]` ganha `etiqueta`, e `cliente` fica nulo na por etiqueta (F18-57); sem consulta de clientes.
   - (b) Um item por cliente do alvo em cada data: é a opção (a) da pergunta 7; a mesma consulta, sem agrupar, e `UID` com o cliente; 40 clientes enchem o dia.
   - (c) Fora da agenda e do calendário: é a opção (b) da pergunta 7; o `RecorrenciasAsync` filtra `etiqueta IS NULL`.

7. **D7 — Desempenho: plano na CI e medição à mão, com a ocorrência em dia e atrasada** (F18-37, F18-46; RNF-DES-03; convenções §6).
   - (a) **Recomendado.** Pela convenção §6 ("Teste de desempenho"), no F18c:
     - `PlanoRecorrenciaEtiquetaTests` (no `dotnet test`): sete empresas, a que consulta com uma fração das linhas; `EXPLAIN (FORMAT JSON)` de (1) clientes ativos com a etiqueta, (2) clientes que já têm a tarefa da ocorrência, (3) o histórico da recorrência: `tarefas` sempre pelo índice do D2 e `clientes` por um índice que começa por `tenant_id`, sem *seq scan*. Não fixa o índice de `clientes` (o `(tenant_id, nome)` e o `(tenant_id, responsavel_id)` servem os dois);
     - `DesempenhoGeracaoRecorrenciasTests` (`[FatoDeDesempenho]`, à mão), num Postgres próprio, com os tetos de produção do D3: uma empresa no volume do RNF-DES-01 (50 mil solicitações, 200 mil apontamentos, 600 clientes) com recorrências por etiqueta (regra diária) somando 500 clientes ativos no alvo e 50 recorrências por cliente, e outras dez empresas, cinco com 20 recorrências por cliente e cinco com uma recorrência por etiqueta de 200 clientes; mede o passo `recorrencias` do tick (o `ExecutorPorTenant` inteiro, todas as empresas) em dois casos:
       - **(a) uma ocorrência devida** em todas as recorrências: 10 execuções, cada uma num banco restaurado; cada execução gera tudo o que é devido (1.650 tarefas, abaixo dos tetos);
       - **(b) agendador parado por dias** (sete ocorrências devidas em cada recorrência: 3.850 tarefas na empresa grande, 1.400 em cada empresa da etiqueta de 200 e 140 nas outras; a primeira execução bate no teto do tick): execuções seguidas no mesmo banco até nada mais ser devido, três vezes, cada sequência num banco restaurado; ao fim de cada sequência confere que cada recorrência, cliente e data tem exatamente uma tarefa (nem duplicada, nem faltando, F18-37) e que nenhuma execução passou dos tetos.

       Critério do F18-46: **cada** execução medida abaixo de 1 min (o máximo, não só o p95); anota o máximo e o p95 de cada caso, o número de execuções do caso (b) e a máquina na coluna Teste do F18-46 e no registro. Se passar, os tetos do D3 baixam (§1.3, risco 2).

     Sem índice novo em `clientes`: a etiqueta é comparada com `= ANY(etiquetas)` dentro do tenant, que tem no máximo alguns milhares de clientes.
   - (b) Índice GIN em `clientes.etiquetas` com a consulta reescrita para `@>`: só compensa com dezenas de milhares de clientes por empresa, longe do volume do RNF-DES-01, e mais um índice a cada gravação de cliente.

### 1.1 Perguntas da spec §4 e o que cada resposta move

As perguntas são de produto e ficam com o Daniel; as D acima seguem as recomendações.

1. **Contrato.** (a) Congelar na geração: coluna `contrato_id` em `tarefas` (migration do F18a), escolhida pela `ContratoDaOcorrencia` com a data de referência no D3; o D4 vira ler a coluna; F18-50 muda. (b) Não gerar sem contrato: o passo 2 do D3 tira quem não tem contrato do tipo; F18-21 e F18-36 mudam. (c) Sem tipo: some o `tipoContrato`, e a `ContratoDaOcorrencia` escolhe o único vigente (avulso com mais de um). (d) Sempre avulso: some o `tipoContrato` e o D4.
2. **Responsável.** (a) Sempre o da recorrência: a regra vira a de hoje, e `responsaveis` na agenda é uma pessoa só. (b) Modo na recorrência: coluna `modo_responsavel` (migration do F18a) e um campo no formulário. (c) Só o do cliente: some o responsável da recorrência por etiqueta (o campo do modelo fica nulo).
3. **Etiqueta.** (a) Sem maiúsculas e acentos: a consulta dos clientes no alvo passa a `unaccent(lower(...))` sobre `unnest(etiquetas)` (extensão já habilitada), e a lista "clientes no alvo" deixa de bater com o filtro da lista de clientes; o D7 confere o plano de novo. (b) Recusar etiqueta sem clientes: `CriarAsync` e `EditarAsync` consultam os clientes no alvo e dão `400` em `errors.etiqueta`; o F18-05 muda.
4. **Pausar por cliente.** (a) ou (b): uma lista de clientes excluídos (ou pausados) na recorrência, tabela filha nova (migration do F18a), rota para incluir e tirar e o passo 2 do D3 descontando a lista; um PR a mais antes da tela.
5. **Trocar o alvo.** (a) Permitir: o `ClienteId` deixa de ser imutável na recorrência (contra a convenção nova, que teria de prever a exceção), o `PATCH` aceita os dois e recalcula contrato e responsável; F18-10 e F18-63 mudam. (b) Etiqueta fixa: o `PATCH` recusa etiqueta diferente em `errors.etiqueta`.
6. **Histórico.** (a) Também na ficha do cliente: a rota de tarefas da recorrência ganha uma irmã por cliente (`GET /clientes/{id}/recorrencias`) e a ficha, uma seção; um PR de tela a mais. (b) Sem histórico novo: some a rota `/tarefas` do D5 e o F18-52 muda.
7. **Agenda e calendário.** D6 (b) ou (c).
8. **Volume.** (a) Limite por recorrência: `CriarAsync`, `EditarAsync` e a tela consultam o alvo e recusam acima do limite; a geração avisa (sino) quando a etiqueta passa dele. (b) Outro número: o D7 muda, e os tetos do D3 se o número passar de 1.000 clientes por empresa.

### 1.2 Decisões de implementação (sem portão)

- **Camadas.** Domain: `RecorrenciaTarefa` (D1, D3), `Common.Etiquetas.Normalizar` (usada também pelo `Cliente`), `Tarefa.CriarDeRecorrencia(id, recorrencia, dataReferencia, clienteId, responsavelId)` (o cliente e o responsável vêm da Application; na por cliente, o cliente tem de ser o da recorrência). Application: `Recorrencias/` ganha `ResponsavelDaOcorrencia` e `ContratoDaOcorrencia` (funções puras, uma regra cada, usadas pela geração, pelos clientes no alvo, pela agenda e pelo apontamento), `LeituraRecorrencias` (clientes no alvo e histórico, com as permissões) e os DTOs; `GeracaoRecorrencias` reescrita pelo D3, com `OpcoesGeracaoRecorrencias` (tetos e lote) e `OrcamentoGeracao` (o teto do tick). Infrastructure: `RecorrenciaTarefaConfiguration` (colunas, `CHECK`, índice), `TarefaConfiguration` (índice do D2), `ConsultasRecorrencia` (`ClientesNoAlvoAsync`, `ClientesComTarefaAsync`, tarefas da recorrência, quantidades da lista), `ConsultasContrato.DoTipoNaDataAsync`, `ConsultasAgenda`, `ConsultasDashboard`, `AcorduDbContext` (filtro e `ClienteDe`), `DadosDeExemplo`. Api: as rotas do D5 no `RecorrenciasEndpoints`; o `JobsEndpoints` cria o `OrcamentoGeracao` do tick e o passa a cada empresa.
- **Responsável** (pergunta 2), em `ResponsavelDaOcorrencia.Escolher(doCliente, daRecorrencia, ehDaEquipe)`: na por etiqueta, o do cliente se é da equipe, senão o da recorrência se é da equipe, senão nenhum (F18-34, F18-35); na por cliente, o da recorrência se é da equipe, senão nenhum (como hoje, F18-17). "Da equipe" pelo `IMembrosDaEquipe`, com cache por execução no job; na agenda e no calendário, pela lista `EquipeAsync`.
- **Clientes no alvo:** uma consulta LINQ pelos filtros globais, `Ativo && Etiquetas.Contains(etiqueta)` (o Npgsql traduz para `= ANY`), a mesma do filtro `?etiqueta=` da lista de clientes (F18-20). Na lista de recorrências, as quantidades saem numa consulta agrupada pelas etiquetas da página, não uma por linha.
- **Geração sem aviso:** as tarefas geradas emitem o `TarefaCriada` de sempre, uma mensagem de outbox por tarefa (seguimento automático do responsável e feed de atividade), sem sino nem e-mail novos e sem agrupar (spec §3, fora de escopo; limitação aceita no §1.3, item 4).
- **Só leitura e demonstração:** sem código novo. O `ExecutorPorTenant` só percorre as empresas graváveis (F18-42), a volta do só leitura é o passo 1 do D3, e a demonstração gera como qualquer empresa (F18-43). Editar no só leitura cai na guarda (F18-16).
- **Dados de exemplo** (F18-44, F18-45): a remoção já apaga por `ClienteId` as tarefas do cliente de exemplo (a recorrência por etiqueta, sem cliente, fica); a `SituacaoAsync` passa a contar a recorrência sem cliente como dado próprio (convenção nova).
- **Sinais e trilha:** o `ColetorSinais` já sinaliza `recorrencia` pela raiz; nenhuma ação de recorrência vai para a trilha hoje e nenhuma passa a ir.
- **Fluxo BPMN:** nenhum. O passo "Gerar tarefas das recorrências" continua o mesmo, com o mesmo papel e sem status novo; o `gerar-fluxo-bpmn.py` não muda.
- **Front** (F18h, F18i): em `features/recorrencias`, o formulário (`JanelaRecorrencia`) ganha a escolha do alvo e, com etiqueta, o campo com as sugestões de `GET /clientes/etiquetas` (só com `cliente.ver`, F18-62), o tipo de contrato e a contagem do `GET /recorrencias/alvo` (com espera depois da digitação); o detalhe (`PainelRecorrencia`) mostra a etiqueta, o tipo, os clientes no alvo (ligação à ficha só com `cliente.ver`), o aviso de alvo vazio e o histórico (só com `tarefa.ver`); a lista (`TelaRecorrencias`), a etiqueta e a quantidade no lugar do cliente. Agenda (linha do tempo, plano da semana) e Panorama mostram a etiqueta (F18g leva o front deles junto com a API). Ações com `grava` (desligadas no só leitura). Textos sem o nome do fornecedor (ADR 0017).

### 1.3 Riscos

1. **Rollback de código depois de existir recorrência por etiqueta.** O código anterior ao F18a lê `cliente_id` como `Guid`: uma linha nula faz o agendador falhar naquela empresa (falha contada, aviso em #alertas) e a recorrência some das listas (junção interna). Mitigação: nenhuma linha nula existe até o F18e (a primeira rota que cria); voltar a uma revisão anterior ao F18b depois disso pede encerrar antes as recorrências por etiqueta (a ENCERRADA não é varrida). O roteiro de rollback do `docs/deploy-ci-acordu-v1.md` ganha essa nota no F18a.
2. **Atraso longo com etiqueta grande (resolvido pelos tetos do D3).** Sem teto de tarefas, o teto de 100 ocorrências com 500 clientes pediria até 50 mil tarefas numa execução. Com os tetos do D3 (1.000 por empresa, 5.000 no tick), cada execução fica limitada e o resto sai nas seguintes, pela retomada (F18-37). Resta: os números são estimados e o D7 os mede no F18c; se o máximo passar do minuto, baixam (constantes, sem cenário novo). Uma empresa no fim da ordem do `ExecutorPorTenant` espera enquanto as anteriores consomem o orçamento do tick; como cada uma leva no máximo 1.000, só há espera com mais de cinco empresas atrasadas ao mesmo tempo, e por poucos ticks.
3. **Corrida de duas execuções.** A segunda esbarra no índice do D2, a empresa conta falha e sai um aviso em #alertas, como hoje com a recorrência por cliente. Nada duplica.
4. **Outbox e feed sem agrupar (limitação aceita, spec §3, fora de escopo).** Cada tarefa gerada é um `TarefaCriada` na outbox e uma linha "tarefa criada" no feed de atividade (RF-COL-05): uma ocorrência de 500 clientes são 500 mensagens e 500 linhas. O tick processa até 1.000 mensagens da outbox por execução e a geração pode criar até 5.000 tarefas (D3), então o seguimento automático do responsável e o feed podem chegar alguns ticks depois da tarefa (o passo da outbox drena o resto nos ticks seguintes); nada se perde. O tempo da outbox não entra na medição do D7, que é do passo `recorrencias`. Agrupar fica para um marco futuro, se o feed incomodar.
5. **Alvo de hoje em datas futuras.** Agenda, calendário e quantidades mostram o alvo de hoje; a geração usa o do dia (pergunta 7). Um cliente que ganha a etiqueta muda a agenda na hora, e o que perde sai dela.

### 1.4 Plano de teste

- **Domain (unidade):** `RecorrenciaTarefa` (fábricas, invariantes do alvo, `AlterarEtiqueta`, `AlterarTipoContrato`, `ProximaDevida`, `ConcluirOcorrencia`, encerramento no fim da regra, cada transição nas duas formas), `Etiquetas.Normalizar`, `Tarefa.CriarDeRecorrencia` com cliente e responsável.
- **Application (unidade):** `ResponsavelDaOcorrencia` e `ContratoDaOcorrencia` (todas as combinações dos cenários F18-34, F18-35, F18-47 a F18-50), validações do corpo e dos parâmetros da prévia (F18-72), `LeituraRecorrencias` sem `contrato.ver` (`contrato` nulo e `temContrato` preenchido, F18-75); a fila da `GeracaoRecorrencias` com tetos pequenos (ordem das datas entre recorrências, corte no meio de uma ocorrência sem avançar a data, orçamento do tick repartido entre empresas, teto de 100 ocorrências contando as vazias).
- **Integração:** isolamento por tenant e por cliente com uma recorrência por etiqueta (convenção nova); `DadosDeExemplo` (F18-44, F18-45); o `CHECK` e o índice do D2 recusando o que devem; `ClientesNoAlvoAsync` com a grafia exata e o inativo; o plano do D7.
- **Funcional (API):** cada cenário de rota pelo `WebApplicationFactory`, com os casos obrigatórios (`403` do Leitor e do contato, `404` de outra empresa, `409` do `If-Match`, `400` com `errors`, `422` do só leitura); a geração pelo `/internal/jobs/tick` com o relógio falso, inclusive a retomada do F18-27 (tarefas de parte dos clientes semeadas com a `ProximaData` parada) e a corrida do F18-26 (duas chamadas juntas); o F18-37 com os tetos trocados por números pequenos (`OpcoesGeracaoRecorrencias` no `WebApplicationFactory`), ticks seguidos até pôr em dia e a contagem exata de uma tarefa por recorrência, cliente e data; as leituras novas com o `403` sem `recorrencia.ver` e sem `tarefa.ver` (F18-24, F18-68, F18-74) e o `404` de outra empresa e de id inexistente (F18-69, F18-70).
- **Front:** testes das telas em `recorrencias.test.tsx`, `agenda.test.tsx` e `panorama.test.tsx`; o F18-67 confere os textos novos com outro fornecedor configurado (`fornecedorDe`), como os testes do portal do F17.
- **Desempenho:** D7, à mão, os dois casos (em dia e atrasado), anotado na coluna Teste do F18-46.
- **Casos obrigatórios sem cenário próprio:** "portal sem item interno" é o F18-53 e o F18-54 (a etiqueta e a recorrência não aparecem no DTO do portal, que não muda); os checklists do read side ganham as bordas do F18 (§2).

## 2. Impacto nos documentos

Cada documento muda no PR que muda o comportamento.

- **ERS:** RF-REC-03 e RF-REC-06 já entraram com a spec (analista). No F18a, o diagrama de classes (`RecorrenciaTarefa` com `clienteId?`, `etiqueta?`, `tipoContrato?`) e a linha do índice único de §3.4 (`(RecorrenciaId, DataReferencia, ClienteId)`). Nada mais, a não ser que o G2 escolha outra alternativa.
- **Contrato da API e OpenAPI:**
  - §10: campos novos do corpo e das respostas, `errors.alvo` e `errors.tipoContrato`, as rotas `/clientes`, `/alvo` e `/tarefas` (F18e e F18f); o parágrafo "Geração" (lotes, retomada, por etiqueta, contrato pelo tipo no apontamento) no F18b e no F18d, e no F18c os tetos de tarefas por execução, a ordem das datas e a limitação da outbox e do feed (§1.3, item 4); as regras de `temContrato`/`contrato` sem `contrato.ver` e os `403`/`404` das leituras no F18f;
  - §11 (Panorama, `etiqueta` em `proximasRecorrentes`), §11b (item por etiqueta, filtros) e §11d (feed) no F18g;
  - §9 (apontamentos: o contrato da tarefa de recorrência por etiqueta) no F18d;
  - `openapi/interno.json` no F18e, F18f e F18g. `portal.json` e `operacao.json`: sem mudança.
- **Modelo de domínio:** §2 (diagrama da `RecorrenciaTarefa`) e §4.9 (alvo, invariantes, `ProximaDevida`/`ConcluirOcorrencia` no lugar de `GerarDevidas`, idempotência pelo índice do D2, responsável e contrato da ocorrência) no F18a e no F18b.
- **Read side:** §4 (apontamento de tarefa de recorrência por etiqueta no extrato: nada muda, F18d), §6 e §6a (recorrências por etiqueta no Panorama e na agenda, F18g), §8f nova "Recorrências por etiqueta" (clientes no alvo e prévia com `temContrato` e o contrato só com `contrato.ver`, quantidades, histórico, F18f), §9 (índice novo de `tarefas`, `ck_recorrencias_alvo` e o par de testes de desempenho, F18a e F18c), §11 (bordas: cliente inativo com a etiqueta, grafia diferente, contrato SUSPENSO e renovado, ocorrência pela metade, ocorrência cortada pelo teto, leitura sem `contrato.ver`).
- **Segurança:** §3.1 sem permissão nova; nota de que a recorrência por etiqueta não tem cliente e nunca é vista pelo contato (F18a); no F18f, que o histórico pede `recorrencia.ver` e `tarefa.ver` e que o contrato dos clientes no alvo e da prévia só vem com `contrato.ver` (F18-68, F18-75).
- **Deploy e CI:** a nota de rollback do §1.3, risco 1 (F18a). Nenhuma variável nova.
- **Setup da infra:** nenhum.
- **Estrutura do repositório:** nenhuma pasta nova (tudo em `Recorrencias/`).
- **Convenções:** §1, "Raiz com cliente opcional" (D1), registrada neste PR; o código vem no F18a.
- **Fluxo BPMN:** nenhum (§1.2).
- **ADRs:** nenhum novo; a nota no ADR 0002 (abaixo). Conferência com os aceitos (nenhuma D contradiz):
  - 0001: CQRS-lite sem MediatR; leituras novas em LINQ pelos filtros globais, sem SQL cru novo (D5, D6);
  - 0002: o filtro de cliente e a guarda de gravação cobrem a recorrência sem cliente como cobrem a tarefa sem cliente; toda tarefa gerada tem `ClienteId`; o DTO do portal não muda; testes de isolamento com uma recorrência por etiqueta (D1). O ADR fala de "raiz ligada a cliente"; a por etiqueta não é, e o nulo é imutável. **Nota acrescentada ao ADR 0002 neste PR** (no cabeçalho, como as atualizações do 0014 e do 0017; a decisão não muda): a raiz que não é ligada a um cliente (a `Tarefa` sem cliente, a recorrência por etiqueta) tem `ClienteId` nulo fixado na criação, com o filtro de cliente que a esconde do contato, e as regras estão na convenção "Raiz com cliente opcional" (convenções §1);
  - 0004: estimativa em minutos inteiros; contrato resolvido no apontamento e congelado nele; consumo continua calculado (D4);
  - 0008: nenhuma ação nova na trilha;
  - 0009: sinal `recorrencia` de sempre;
  - 0010: nenhum pacote nem variável nova (os tetos são constantes, D3); transações curtas no pooler (D3); o tick segue no Scheduler de 15 min; migration aditiva para o código anterior até existir a primeira linha por etiqueta (§1.3);
  - 0015: o job só nas empresas graváveis; a volta do só leitura sem retroativas; leituras novas seguem no só leitura; gravações pela guarda (D3, D5);
  - 0017: textos novos com os marcadores.
- **`CLAUDE.md`:** sem mudança.
- **Manual e ajuda:** seção de recorrências (alvo por etiqueta, responsável, contrato pelo tipo), Novidades e captura (F18i).
- **`README.md`, `docs/specs/README.md` e `docs/estado.md`:** a coluna Design do F18, o marco em andamento e o estado (orquestrador).

## 3. Divisão em PRs

Cada PR contra a `main`, sem empilhar, com testes e CI verde. **A cadeia é em série:** um PR por vez, na ordem da tabela, cada um com a branch criada da `main` depois do merge do anterior (G3).

| PR | Entrega | Camadas e documentos | Cenários |
|---|---|---|---|
| F18a | Domínio do alvo (D1), `ProximaDevida`/`ConcluirOcorrencia` sem uso ainda, `Etiquetas.Normalizar`, `Tarefa.CriarDeRecorrencia` com cliente e responsável; migration `RecorrenciaPorEtiqueta` (D2, a única do marco); filtro, `ClienteDe`, `DadosDeExemplo`, testes de isolamento; nenhuma rota | Domain, Infrastructure; ERS (diagrama, §3.4), modelo §2 e §4.9, read side §9, segurança, deploy (nota de rollback) | F18-17, F18-44, F18-45 |
| F18b | Geração (D3): fila de ocorrências na ordem das datas, lotes, retomada, responsável pela regra da pergunta 2; `ClientesNoAlvoAsync` e `ClientesComTarefaAsync` | Domain, Application, Infrastructure; contrato §10 (Geração), modelo §4.9 | F18-25, F18-26, F18-27, F18-28, F18-29, F18-30, F18-31, F18-32, F18-33, F18-34, F18-35, F18-36, F18-38, F18-41 |
| F18c | Bordas da geração (tetos de tarefas por execução e orçamento do tick, pausa, encerrada, só leitura, demonstração) e desempenho (D7: plano na CI, medição à mão nos dois casos) | Application, Api (`JobsEndpoints`), testes de integração; contrato §10 (Geração: tetos, outbox), read side §9 e §11 | F18-37, F18-39, F18-40, F18-42, F18-43, F18-46 |
| F18d | Contrato do apontamento pelo tipo (D4: `DoTipoNaDataAsync`, `ContratoDaOcorrencia`); portal e extrato das tarefas geradas | Application, Infrastructure; contrato §9 e §10, read side §4 | F18-47, F18-48, F18-49, F18-50, F18-51, F18-53, F18-54 |
| F18e | Cadastro pela API (D5): criar, editar, pausar, retomar, encerrar e detalhar com alvo etiqueta; erros de campo | Application, Api; contrato §10, OpenAPI | F18-01, F18-02, F18-03, F18-04, F18-06, F18-07, F18-08, F18-09, F18-10, F18-11, F18-12, F18-13, F18-14, F18-15, F18-16 |
| F18f | Leituras (D5): clientes no alvo e prévia do alvo (`temContrato`, contrato só com `contrato.ver`), quantidade no detalhe e na lista, filtro por cliente, histórico; `403` e `404` das leituras | Application, Infrastructure, Api; contrato §10, OpenAPI, read side §8f e §11, segurança | F18-05, F18-18, F18-19, F18-20, F18-21, F18-22, F18-23, F18-24, F18-52, F18-55, F18-68, F18-69, F18-70, F18-71, F18-72, F18-73, F18-74, F18-75 |
| F18g | Agenda, calendário e Panorama (D6), API e front deles | Application, Infrastructure, Api, web; contrato §11, §11b, §11d, OpenAPI, read side §6 e §6a | F18-57, F18-58, F18-59 |
| F18h | Tela: formulário com alvo, sugestões, contagem do alvo, edição | web | F18-60, F18-61, F18-62, F18-63 |
| F18i | Tela: detalhe (clientes no alvo, histórico, aviso), lista, confirmação de encerrar; ajuda, Novidades e captura; spec `Concluída` e `aoConcluirMarco` | web; ajuda, README | F18-56, F18-64, F18-65, F18-66, F18-67 |

Notas da divisão:

- **Geração antes do cadastro:** a primeira recorrência por etiqueta só pode ser criada no F18e, quando a geração (F18b, F18c) e o contrato do apontamento (F18d) já estão na `main`. Até lá os testes semeiam a recorrência pelo domínio e pelo repositório, como o F17 fez com as leituras. Isso também limita o risco 1 do §1.3.
- **F18-17 no F18a:** é a regressão da troca de índice, da raiz e da fábrica da tarefa; os testes de hoje da recorrência por cliente (`RecorrenciasTests`, `GeracaoRecorrenciasTests`, `RecorrenciaTarefaTests`) passam sem mudança de comportamento. O F18b, que mexe no laço, roda os mesmos testes.
- **F18-44 e F18-45 no F18a:** só pedem a raiz e as tarefas semeadas pelo domínio.
- **F18-53 e F18-54 no F18d:** o extrato do F18-53 depende do contrato do apontamento.
- **F18-05 no F18f:** o "zero clientes no alvo" é a `quantidadeClientes` do detalhe, que nasce com as leituras; o `201` sem cliente no alvo já é testado no F18e pelo F18-01.
- **F18-55 no F18f:** o "então" (etiqueta, quantidade e filtro) é da API; a tela da lista vem no F18i e mostra os campos.
- **F18-56 no F18i:** o aviso é da tela; a API dá a quantidade zero no F18f.
- **F18-14 no F18e:** as rotas novas do F18f ficam no grupo interno e herdam o `403` do contato; o teste do F18-14 cobre as rotas que existem no F18e, e o F18f acrescenta as suas ao mesmo teste.
- **F18-37 e F18-46 no F18c:** os tetos e o orçamento do tick entram junto com a medição que os confere; o F18b faz a fila pela ordem das datas, os lotes e a retomada, sem teto de tarefas (só o de 100 ocorrências de hoje), e o F18c acrescenta os tetos, o corte no meio da ocorrência e o orçamento do tick. Até o F18e nenhuma recorrência por etiqueta existe em produção, então o F18b sem teto não gera mais do que hoje. A medição só faz sentido com a geração inteira; o resultado vai para a coluna Teste.
- **F18-68 a F18-75 no F18f:** são as rotas de leitura do F18f (histórico, clientes no alvo, prévia). O F18-70 cobre o `404` de duas rotas, ambas do F18f. O F18-75 diz "ou abre o detalhe": no F18f é a forma da resposta (`contrato` nulo, `temContrato`) que o detalhe usa; a tela é o F18-64, no F18i.
- **F18-61 no F18h:** a contagem da prévia vem do `GET /recorrencias/alvo` do F18f (F18-71); o F18h só a mostra.

Dependências reais: todos dependem do F18a; F18c do F18b; F18d do F18a (a tarefa gerada pode ser semeada); F18e do F18b, F18c e F18d (ordem do primeiro item das notas); F18f do F18e (a quantidade entra no detalhe); F18g do F18f (consulta dos clientes no alvo); F18h e F18i do F18e e do F18f. A série a → b → c → d → e → f → g → h → i respeita todas.

Conferências manuais:

- **F18a:** aplicar a migration num banco local com dados (`dotnet ef database update`) e conferir que só relaxa o `cliente_id`, cria as colunas, o `CHECK` e troca o índice (aditiva).
- **F18c:** rodar a categoria `Desempenho` (D7) e anotar o p95 na coluna Teste do F18-46.
- **F18i:** criar uma recorrência por etiqueta pela tela, conferir a contagem, rodar o tick local e ver as tarefas no histórico e no portal de um dos clientes.

## 4. Registro

Uma linha por PR: o que entrou e as decisões não óbvias que surgiram na implementação.

- 12/12 — rascunho.

# Notas do desenvolvedor — F18c (tetos da geração e desempenho)

Premissas técnicas (decididas aqui, sem mudar cenário):

- **`OpcoesGeracaoRecorrencias`** (Application, singleton no DI pelo `CasosDeUso`, `Padrao` = 100 por lote, 1.000 por empresa, 5.000 por execução) leva também o lote: a constante `GeracaoRecorrencias.TarefasPorLote` saiu para ela (o design §1.2 fala em "tetos e lote"). Classe com construtor que recusa zero ou negativo, sem variável de ambiente (ADR 0010, D3).
- **`OrcamentoGeracao`**: criado pelo `JobsEndpoints` no começo do passo `recorrencias` de cada tick e capturado pelo delegate do `ExecutorPorTenant`, que percorre as empresas uma depois da outra (sem concorrência, sem trava). `ConsumirUma` é `internal`: só a geração gasta.
- **Duas sobrecargas de `ExecutarAsync`**: com o orçamento (o tick) e sem ele, que cria um orçamento próprio de `TarefasPorExecucao` (a empresa sozinha). Os testes de unidade da F18b seguem chamando a sem orçamento.
- **Onde o teto corta:** no topo do laço (`Cabem > 0`) e dentro da ocorrência (`Take(cabem)`). Cortada no meio, a ocorrência não é concluída e a empresa para ali (o `break` sai do laço inteiro, o último commit grava o que ficou pendente). Teto que acaba exatamente no fim de uma ocorrência: ela é concluída (todos os que faltavam couberam) e a seguinte fica para a próxima execução, sem ser lida. Ocorrência sem cliente faltando não consome teto e é concluída enquanto houver teto; com o teto zerado o laço para antes de olhar a próxima, mesmo que ela fosse vazia (D3, passo 6: "até a fila esvaziar ou um teto acabar").
- **"Sai sem ler nada"**: com o orçamento zerado, a geração retorna antes do relógio, do tenant e das devidas (o teste conta as leituras das devidas). O `ExecutorPorTenant` ainda abre o escopo e define o contexto da empresa; é o mínimo dele.
- **Orçamento gasto por tarefa adicionada, não por tarefa gravada.** Se um commit falha depois (corrida, conexão), o orçamento das tarefas desfeitas não volta: o tick gera menos, nunca mais. Conservador e sem estado a desfazer.
- **Responsável resolvido só para quem cabe**: a `FaltamAsync` devolve os clientes, e o responsável é resolvido no laço, tarefa a tarefa, então o corte do teto não consulta a equipe à toa.
- **Pausa, encerramento, só leitura e demonstração**: sem código novo, como o design §1.2 previa. O que os testes cobrem: a pausada e a encerrada não entram nas devidas (`ProximaDevida` nula fora de ATIVA), a retomada recalcula a data a partir do dia da retomada (Domain), a regra que acaba encerra no `ConcluirOcorrencia`, o `ExecutorPorTenant` pula a empresa só leitura e a volta usa o `GravavelDesde` (F14-24), e a demonstração passa pelo executor como qualquer empresa gravável.

Testes:

- **Unidade** (`Application.UnitTests/Recorrencias/GeracaoRecorrenciasTests`, seção F18c): teto da empresa com duas recorrências atrasadas (ordem das datas entre execuções, corte no meio sem avançar a data, 5/5/5/3 até pôr em dia, uma tarefa por recorrência, cliente e data), teto no meio de uma ocorrência maior que um lote (commits de 100, 200, 250 sem avançar a data), teto que acaba no fim da ocorrência, ocorrência vazia sem consumir teto, orçamento repartido entre três empresas (4, 2 e 0, a terceira sem ler as devidas), pausa, retomada, encerrada, fim da regra, volta do só leitura. Para as "três empresas" o teste instancia a própria classe de teste outras vezes (cada instância é uma empresa com os repositórios dela). `OpcoesGeracaoRecorrenciasTests`: os números de produção e a recusa de zero.
- **Funcional**: `GeracaoRecorrenciasTetosTests` sobe outra Api sobre o mesmo banco (`NovaApiAsync`) com `OpcoesGeracaoRecorrencias` pequenas. O teste do orçamento do tick roda antes um tick da Api principal (tetos de produção) para pôr em dia o que as outras empresas do banco compartilhado tiverem devido, e só então semeia as duas empresas dele: assim o orçamento de 6 é só delas. A ordem entre as duas é a do Postgres (`uuid`), comparada pelo texto do Id. `GeracaoRecorrenciasPorEtiquetaTests` ganhou F18-39, F18-40, F18-42 (situação gravada por SQL, como o `SomenteLeituraJobsTests`) e F18-43 (a demonstração criada pela área de operação, apagada no fim; "nada sai" conferido pela contagem de e-mails aos endereços fictícios antes e depois do tick).
- **Plano** (`PlanoRecorrenciaEtiquetaTests`, no `dotnet test`): só as duas consultas que existem hoje (clientes no alvo e clientes com tarefa). A terceira do D7, o histórico da recorrência, nasce com a rota no F18f: o F18f acrescenta o caso a este teste.
- **Desempenho** (`DesempenhoGeracaoRecorrenciasTests`, `[FatoDeDesempenho]`): ver a medição abaixo.

Premissas da medição (D7):

- **Não há periodicidade diária** (RF-REC-02: semanal, mensal, trimestral, anual), e o D7 fala em "regra diária". A medição usa semanais: no caso (a) uma ocorrência devida (hoje) em cada; no (b) sete semanas devidas em cada recorrência. O número de ocorrências e de tarefas é o mesmo de sete dias parados com uma regra diária (1.650 por ocorrência, 11.550 no total), que é o que pesa no tempo.
- **Volume**: a empresa grande tem os 600 clientes, 200 mil apontamentos e 60 contratos da `SemeaduraRelatorioHoras`, 50 mil solicitações e 100 mil tarefas avulsas, mais o histórico das recorrências (20 semanas de tarefas geradas antes da primeira devida). Cinco etiquetas com 510 clientes, um em cada 50 inativo: 500 ativos no alvo. Um cliente em cada 10 tem um responsável interno que não é da equipe (força a consulta da equipe, com cache). As outras dez empresas como o D7 descreve (a de etiqueta com 204 clientes, 200 ativos).
- **"Banco restaurado"**: um molde por caso (`CREATE DATABASE ... TEMPLATE`), e cada execução do caso (a) e cada sequência do (b) numa cópia nova, apagada depois. Uma execução de aquecimento (JIT e modelo do EF), descartada, antes das medidas.
- **O que é medido**: só o passo `recorrencias` do tick (o `ExecutorPorTenant` em todas as empresas, como o `JobsEndpoints` o chama, com o orçamento do tick), num container de serviços novo por execução. A outbox fica fora, como o D7 e o risco 4 do §1.3 dizem.
- **Banco local, não o Neon**: o Postgres 17 do Testcontainers na mesma máquina, sem a latência do pooler. O D3 estimou meio segundo por lote no Neon; a medição local dá o custo do trabalho, não o da rede.

## Medição

14/12/2026, `ACORDU_DESEMPENHO=1 dotnet test tests/Acordu.Infrastructure.IntegrationTests --filter FullyQualifiedName~DesempenhoGeracaoRecorrencias`, Postgres 17 no Testcontainers na mesma máquina (4 CPUs, 15,7 GB, Linux 6.18), tetos de produção (100, 1.000, 5.000). O teste inteiro, com a semeadura, levou 1 min 8 s.

| Caso | Execuções | Tarefas por execução | Máximo | p95 | Mínimo |
|---|---|---|---|---|---|
| (a) uma ocorrência devida em todas | 10, cada uma num banco restaurado | 1.650 | 1,6 s | 1,6 s | 1,3 s |
| (b) sete ocorrências devidas (agendador parado) | 3 sequências de 4 execuções até pôr em dia | até 5.000 (teto do tick), 11.550 no total | 3,6 s | 3,6 s | 0,8 s |

No caso (b), em cada sequência: nenhuma execução passou de 1.000 tarefas numa empresa nem de 5.000 no tick, nada ficou devido no fim, e cada recorrência, cliente ativo no alvo e data devida tem exatamente uma tarefa (nem duplicada, nem faltando).

**Os tetos ficam** (1.000 por empresa, 5.000 por execução): o máximo medido, 3,6 s para 5.000 tarefas, está muito abaixo do minuto do RNF-DES-03. Sem NEEDS_CLARIFICATION.

Ressalva: o banco local não tem a latência do Neon pelo pooler. O D3 estimou ~0,5 s por lote de 100 no Neon (~25 s para 5.000); a medição local mostra que o trabalho do banco e da aplicação é uma fração disso (~0,07 s por lote), então o que sobra para o minuto é a latência de rede de ~50 commits e algumas centenas de consultas curtas por execução (duas por ocorrência, mais a carga de cada recorrência). Com 10 a 20 ms por ida e volta, isso dá poucos segundos. Se o primeiro tick em produção com recorrência por etiqueta (a partir do F18e) passar de ~30 s no log do Cloud Run, vale medir de novo contra o Neon.

# Notas do analista — F18 (etapa 2)

- Issue #210 não lida direto: a CLI do GitHub é vedada ao subagente (processo §2 e §8). Usei o resumo do handoff do orquestrador.
- Código lido: `RecorrenciaTarefa` (raiz com `ClienteId`, `ContratoId` opcional), `GeracaoRecorrencias` (cliente inativo consome as datas; responsável fora da equipe vira nulo; teto de 100 ocorrências por chamada), `ComandosRecorrencia` (cliente fixo depois de criada), `ComandosApontamento.ContratoDaTarefaAsync` (contrato lido da recorrência na hora do apontamento, com a vigência do marco 12), telas em `apps/web/src/features/recorrencias`.
- Para o arquiteto:
  - A recorrência por etiqueta não tem um `ClienteId`; hoje a raiz herda `RaizComCliente` (filtro do ADR 0002). Decidir como fica o filtro por cliente e o portal.
  - O índice único `(RecorrenciaId, DataReferencia)` em `Tarefa` (ERS §3.4, modelo de domínio §4.9, read side) precisa incluir o cliente na recorrência por etiqueta (RF-REC-03 ajustado). Hoje `ProximaData` avança no mesmo commit das tarefas: com muitos clientes, F18-27 pede retomar uma ocorrência pela metade.
  - O contrato do apontamento hoje vem de `RecorrenciaTarefa.ContratoId`; com a pergunta 1 recomendada, vem do tipo + cliente da tarefa + data do apontamento.
  - Agenda, feed ICS e Panorama hoje mostram o cliente da recorrência (contrato §10, §11b, §11d).
  - `DadosDeExemplo` confere "dado próprio" pelas recorrências com `ClienteId` fora dos exemplos (F18-45).
- Documentos que o design deve tocar (a confirmar): ERS §3.4 (modelo lógico), modelo de domínio §4.9, contrato §10, §11, §11b e §11d, read side (agenda, dashboard, índices), segurança §3.1 (sem permissão nova, recomendado), `docs/fluxo-acordu.bpmn` se o passo do agendador mudar.

## Devolução 1 (ajustes 1 a 4 aprovados pelo Daniel)

- F18-37 reescrito (teto de tarefas por execução, na ordem das datas, sem duplicar nem pular); F18-46 mede também o caso atrasado; pergunta 8 e RF-REC-06 citam o teto.
- Leituras novas do F18f: F18-68 e F18-69 (histórico), F18-70 a F18-74 (404 de clientes no alvo/histórico, prévia), F18-75 (sem `contrato.ver`). F18-15 não foi ampliado: o 404 das leituras novas é o F18-70.
- `contrato.ver` em F18-18, F18-21 e F18-64 (precedente F16-28); ERS RF-REC-06 diz o mesmo.
- Fora de escopo: volume na outbox e no feed (limitação aceita).

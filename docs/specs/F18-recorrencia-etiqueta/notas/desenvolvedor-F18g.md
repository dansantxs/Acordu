# Notas do desenvolvedor — F18g (agenda, calendário e Panorama)

Premissas técnicas (decididas aqui, sem mudar cenário):

- **Consulta da agenda.** `ConsultasAgenda.RecorrenciasAsync` junta o cliente à esquerda e, com `clienteId`, traz as por cliente desse cliente e **todas** as por etiqueta; a `LeituraAgenda` confere se o cliente está no alvo. Assim a regra "está no alvo hoje" fica num lugar só (a lista do alvo que a mesma consulta devolve) e tem teste de unidade. O alvo de todas as por etiqueta sai numa consulta só (`SelectMany` sobre `etiquetas` → `unnest`, filtrada pelas etiquetas das recorrências lidas, clientes ativos, grafia exata), como as quantidades da lista do F18f. LINQ pelos filtros globais, sem SQL cru (ADR 0001).
- **`RecorrenciaAgenda`** ganhou `Etiqueta` e `Alvo` (`ClienteNoAlvo` do `Recorrencias/`, reaproveitado), com `Cliente` anulável. O `Responsavel` continua o do modelo (entra como "o da recorrência" na regra).
- **Responsáveis** (`Agenda/ResponsaveisDaRecorrencia`, interno): para cada cliente do alvo, `ResponsavelDaOcorrencia.Escolher` com a equipe de `EquipeAsync`; o resultado sai na ordem da equipe (por nome). A agenda e o `FeedAgenda` usam a mesma função. O feed só lê a equipe quando há alguma por etiqueta.
- **Item**: `ItemAgendaDto` ganhou `etiqueta`, `quantidadeClientes` e `responsaveis` (nulos nos outros itens); na por etiqueta `cliente` e `responsavel` vêm nulos (D6). A por cliente não muda.
- **Etiqueta sem clientes no alvo**: o item continua na agenda (D6 não o tira), com `quantidadeClientes` 0 e `responsaveis` vazia, e cai em "Sem responsável" no front. O aviso de alvo vazio é do detalhe e da lista (F18-56, F18i).
- **Panorama só com a etiqueta.** O handoff fala em "etiqueta e quantidade de clientes nos três lugares", mas o D6 e o F18-57 pedem só a etiqueta no Panorama, "sem consulta de clientes". Segui o design: `proximasRecorrentes[]` com `etiqueta` e `cliente` nulo, e a tela mostra "Etiqueta {x}" no lugar do cliente. O calendário também leva só a etiqueta no título (`{título} · {etiqueta} (prevista)`, D6). A quantidade aparece só na agenda.

Front:

- `LinhaDoTempo.tsx`: `alvoDoItem` ("Etiqueta condomínio · 12 clientes", "1 cliente", "nenhum cliente") no lugar do nome do cliente, e `pessoasDoItem` (o `responsavel` ou os `responsaveis`). Por pessoa, o item entra na faixa de cada responsável e em "Sem responsável" se nenhum é da equipe; por cliente, uma faixa por etiqueta, com o mesmo texto como nome. Na lista por dia (celular), o item numa faixa de várias pessoas mostra os nomes juntos.
- `PlanoDaSemana.tsx`: a por etiqueta fica na coluna de cada responsável e mostra o alvo no chip (só ela: os outros fixos continuam sem o cliente, como antes).
- `TelaPanorama.tsx`: `cliente ?? "Etiqueta {etiqueta}"`.
- Textos novos sem o nome do fornecedor (ADR 0017): nenhum deles o cita.

Testes: unidade em `LeituraAgendaTests` (o falso ganhou a equipe configurável), funcionais em `AgendaRecorrenciaPorEtiquetaTests` (agenda, filtros, isolamento com a mesma etiqueta em outra empresa, sem `recorrencia.ver`, contato do portal `403` em `/agenda`, `/dashboard` e `/agenda/assinatura`, Panorama e feed ICS), e de tela em `agenda.test.tsx` e `panorama.test.tsx`. Os testes de agenda, ICS e dashboard de antes passaram sem mudança.

Documentos: contrato §11 (`etiqueta` em `proximasRecorrentes`), §11b (item por etiqueta e filtros) e §11d (feed), `openapi/interno.json` e `interno.d.ts` regenerados, read side §6 e §6a. ERS, modelo de domínio, segurança, convenções e fluxo BPMN sem mudança (nenhuma rota, permissão ou passo novo).

Rodada 1 (ressalva do revisor, acessibilidade): o `ChipItem` põe o alvo da por etiqueta ("Etiqueta x · N clientes") no texto `sr-only` quando o chip não o mostra (lista por dia, faixa por cliente); quando mostra, não repete. O visual não muda, e o item por cliente segue como antes (o nome do cliente só no `title` e na linha visível). A asserção está no teste "linha do tempo e plano da semana…" do `agenda.test.tsx`, pelo nome acessível do link na lista por dia.

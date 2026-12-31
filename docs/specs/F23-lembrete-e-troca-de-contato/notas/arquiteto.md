# F23 — notas do arquiteto (etapa 3, 31/12/2026; revistas depois da devolução)

O que é decisão está no `design.md`; aqui, o que foi conferido e as leituras da spec.

## Conferido no código

- `Notificacao.DeTexto` (sino e preferências) e `RegistroAtividades.ListarAsync` usam `Enum.GetValues(...).First(...)`: valor desconhecido lança. É a base da D9.
- `SerializadorEventos.Desserializar` lança em evento desconhecido, mas dentro do `try` do `ProcessadorOutbox`: só aquela mensagem falha.
- `SessaoPortal` (filtro do grupo) confere o acesso antes do caso de uso e responde `401` se ele não vale; `PortalAtual` guarda o resultado (`_contato ??=`). Por isso a aprovação precisa reler depois da trava, e nulo ali vira `404` (D7); pelo `ContatoAsync` de hoje viraria `403`.
- `UnitOfWork.SalvarAsync` faz o commit da transação aberta: `ConversaAsync` depois da trava a soltaria.
- `PreferenciasNotificacao.SalvarAsync` regrava a lista inteira com as categorias que a versão conhece; o EF só grava as colunas mapeadas, então uma coluna nova passa intacta (D9). `NotificacoesTests` exige que, nas categorias de hoje, ausente volte ao padrão: a exceção é só da nova.
- O envio pelo Resend tem 15 s de prazo (`ComposicaoApi`).
- `TrocarLinkAsync` acha o acesso pelo hash, e a conferência por requisição (`PortalAtual.DoLinkAsync`), pelo Id: trocar o hash fecha o link sem mexer na sessão, em qualquer versão. O access token do link vale 60 min fixos (`ConfiguracaoJwt.Validade`), com 30 s de tolerância, sem refresh. `token_hash` é `char(64)` único.
- `AvisosAoContatoTests` já exige que o link anterior não abra depois do aviso seguinte; com a D1 (a) continua verdade.
- `RegistrarComentarioAsync` lê o relógio duas vezes: a mensagem de "Enviar e aguardar" fica microssegundos **antes** da espera. Sem o instante único, o F23-25 não a acharia.
- A trilha grava os enums em SCREAMING_SNAKE; é o que o preenchimento da D4 procura em `dados->>'para'`.
- `ComandosSolicitacao.AguardarCliente` só parte de ABERTA ou EM_ANDAMENTO: sair e voltar à espera são sempre duas gravações, e o gatilho vê as duas.
- O `deploy.yml` não define o tempo máximo da requisição, e o setup não diz o do Scheduler: valem os padrões dos provedores (180 s e 300 s, de memória; a conferir no console).
- `If-Match`: `ControleVersao.Esperar` força o UPDATE, o que justifica tratar antes o contato igual ao atual (F23-71).

## Experimento (Postgres 17 em contêiner descartável, 31/12)

Tabelas reduzidas às colunas envolvidas; 90 mil solicitações, 450 mil mensagens e uma empresa com 50 mil solicitações e 2 mil em espera.

- Gatilho: a "versão anterior", mudando só o `status`, saiu e voltou à espera; a data velha foi apagada e entrou uma nova. O `xmin` devolvido pelo `UPDATE` é o da linha gravada.
- Preenchimento pela auditoria: 6 mil esperas, 94 ms; índice parcial, 15 ms.
- Consulta de vencidos, metade já encerrada: 15 ms, só por índices.
- Reserva: 20 conexões ao mesmo tempo, uma reservou; o mesmo depois da reserva vencida; nenhuma depois de enviado.
- Trava: a troca iniciada no meio da emissão de um link esperou por ela e revogou o link novo.
- Dois avisos ao mesmo tempo (segunda rodada, `FOR NO KEY UPDATE`): emitindo A e depois B, sobra só o link de B, termine A antes ou depois; igual com o relógio de B 5 s atrasado; com seis ao mesmo tempo, um abre, e os outros vencem em até 60 min.
- Durante a trava, a inclusão de uma linha com FK para a solicitação levou 23 ms, sem esperar; a gravação da própria solicitação esperou.

Os números são da máquina da nuvem e de tabelas reduzidas: servem para a ordem de grandeza. O F23f mede com o esquema real.

## Não conferido

- Do Resend (o ambiente bloqueia o site): limites do plano; `Idempotency-Key`, a validade dela, se ela fica guardada num pedido recusado ou que falhou, e as respostas `409` e `429`. Tudo na D6 e na D2 está escrito como premissa.
- Prazos padrão do Cloud Scheduler e do Cloud Run: não estão nos documentos nem no `deploy.yml`.

## Leituras da spec

- **F23-24 e F23-31:** na origem EMAIL o assunto é o do fio, e a frase do lembrete é a primeira linha do texto, como nos outros avisos.
- **F23-33, F23-35, F23-41 e RF-NOT-07:** "uma vez por contagem" vale para o aviso à equipe como um todo. Se ele já saiu por não haver quem lembrar, e depois os lembretes que faltavam acabam, não sai outro; a tela mostra. (A primeira versão destas notas lia dois avisos.)
- **F23-36:** o motivo é a falta de liberação, mesmo que o contato também não possa receber.
- **F23-78 e F23-83:** o `404` é de quem já tinha passado pela conferência de acesso quando a troca foi gravada. Quem chega depois, com link, recebe o `401` de todo link revogado (segurança §9).
- **F23-21:** o "limite de envios do dia" é o que couber no ritmo da D2, no tempo da D10 e na cota do provedor.
- **F23-93:** o aviso de anexos recusados ao antigo que respondeu por e-mail não é aviso da solicitação ao contato dela; continua saindo (F23-95, "com os efeitos de sempre").
- **F23-05:** empresa com expediente só aos domingos nunca tem execução em dia útil (R3).
- **F23-115:** no caso raro da D6 em que não se sabe qual tentativa foi entregue, os links das tentativas do mesmo lembrete continuam abrindo; os de avisos anteriores, não.

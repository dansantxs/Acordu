# F23 — notas do arquiteto (etapa 3, 31/12/2026)

O que é decisão está no `design.md`; aqui, o que foi conferido e as leituras da spec.

## Conferido no código

- `Notificacao.DeTexto` (sino e preferências) e `RegistroAtividades.ListarAsync` usam `Enum.GetValues(...).First(...)`: valor desconhecido lança. É a base da D9.
- `SerializadorEventos.Desserializar` lança em evento desconhecido, mas dentro do `try` do `ProcessadorOutbox`: só aquela mensagem falha.
- `PortalAtual` guarda o acesso por escopo (`_contato ??=`): por isso a aprovação precisa reler depois da trava (D7).
- `TrocarLinkAsync` usa `Validar`, e a conferência por requisição, `EstaValido`: a D1 separa os dois sem mexer na sessão. O access token do link vale 60 min, sem refresh.
- `AvisosAoContatoTests` já exige que o link anterior não abra depois do aviso seguinte; com a D1 (a) continua verdade.
- `RegistrarComentarioAsync` lê o relógio duas vezes: a mensagem de "Enviar e aguardar" fica microssegundos **antes** da espera. Sem o instante único, o F23-25 não a acharia.
- A trilha grava os enums em SCREAMING_SNAKE; é o que o preenchimento da D4 procura em `dados->>'para'`.
- `ComandosSolicitacao.AguardarCliente` só parte de ABERTA ou EM_ANDAMENTO: sair e voltar à espera são sempre duas gravações, e o gatilho vê as duas.
- O `deploy.yml` não define o tempo máximo da requisição, e o setup não diz o do Scheduler: valem os padrões dos provedores. O ritmo da D2 leva cerca de 1 min por execução.
- `If-Match`: `ControleVersao.Esperar` força o UPDATE, o que justifica tratar antes o contato igual ao atual (F23-71).

## Experimento (Postgres 17 em contêiner descartável, 31/12)

Tabelas reduzidas às colunas envolvidas; 90 mil solicitações, 450 mil mensagens e uma empresa com 50 mil solicitações e 2 mil em espera.

- Gatilho: a "versão anterior", mudando só o `status`, saiu e voltou à espera; a data velha foi apagada e entrou uma nova. O `xmin` devolvido pelo `UPDATE` é o da linha gravada.
- Preenchimento pela auditoria: 6 mil esperas, 94 ms; índice parcial, 15 ms.
- Consulta de vencidos, metade já encerrada: 15 ms, só por índices.
- Reserva: 20 conexões ao mesmo tempo, uma reservou; o mesmo depois da reserva vencida; nenhuma depois de enviado.
- Trava: a troca iniciada no meio da emissão de um link esperou por ela e revogou o link novo.

Os números são da máquina da nuvem e de tabelas reduzidas: servem para a ordem de grandeza. O F23e mede com o esquema real.

## Não conferido

- Limites do plano do Resend e o cabeçalho `Idempotency-Key`: o ambiente bloqueia o site do Resend.

## Leituras da spec

- **F23-24 e F23-31:** na origem EMAIL o assunto é o do fio, e a frase do lembrete é a primeira linha do texto, como nos outros avisos.
- **F23-33, F23-35 e F23-41:** o aviso "não há quem lembrar" e o "acabou sem resposta" são dois. A mesma espera pode ter os dois se o contato voltar a receber entre um e outro ("a quantidade conta dali").
- **F23-33 depois do primeiro lembrete:** se o contato deixa de receber no meio, o aviso à equipe sai quando o lembrete seguinte venceria.
- **F23-21:** "no mesmo dia" vale até o ritmo da D2 e a cota do provedor.
- **F23-93:** o aviso de anexos recusados ao antigo que respondeu por e-mail não é aviso da solicitação ao contato dela; continua saindo (F23-95, "com os efeitos de sempre").
- **F23-05:** empresa com expediente só aos domingos nunca tem execução em dia útil (R3).
- **Preferências de aviso salvas por uma tela velha:** ela não conhece a categoria nova e a volta ao padrão, que é ligado. Só no deploy do F23f; aceito.

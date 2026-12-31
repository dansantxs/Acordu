# Design — F23: lembrete ao cliente e troca do contato da solicitação

Spec: [spec.md](spec.md). Processo: skill `fabrica:processo` §3.3 (plugin `fabrica`) e `docs/processo.md`. ADRs: 0002, 0003, 0008, 0010, 0015, 0016, 0017. **ADR novo ou emendado: nenhum**; três regras viram convenção (§2). O que foi conferido e medido: [notas/arquiteto.md](notas/arquiteto.md).

| | |
|---|---|
| **Status** | Rascunho |
| **Data** | 31/12/2026 |
| **Issues** | #319, #411 |

Os comportamentos estão nos cenários; aqui fica o **como**, já seguindo a recomendação de cada pergunta da spec §4.

Em uma frase: a solicitação passa a guardar desde quando espera o cliente e quando trocou de contato; o resto da contagem é calculado na hora a partir do que já está gravado, e cada lembrete é uma linha própria, reservada antes do envio e confirmada depois. **Uma tabela, um índice parcial, um gatilho e sete colunas novos; nenhum serviço, pacote ou job do Scheduler novo.**

## 1. Decisões

Conferência contra os ADRs aceitos: nenhuma contradição. 0002: o link continua com hash, expiração e revogação, para uma solicitação só; os DTOs do portal não mudam. 0003: o SLA não muda, e os dias úteis saem do mesmo calendário. 0010: sem SDK, configuração por variável, migrations aditivas. 0015: a rotina roda no `ExecutorPorTenant`. 0016: o lembrete sai pela porta de canal.

### 1.1 Pedem a escolha do Daniel

Além das 6 perguntas da spec §4.

1. **D1 — O lembrete e o link sem senha** (F23-28). Hoje cada aviso a quem não tem conta revoga o link anterior e derruba a sessão aberta por ele. Com um e-mail automático, isso pode acontecer enquanto o contato escreve a resposta, e ele perde o texto.
   - (a) **Recomendado.** O aviso novo **substitui** o link anterior: o link velho não abre mais nada, mas a sessão que ele já abriu segue até o fim dela (no máximo 60 minutos). Vale para todos os avisos automáticos ao contato, porque o caminho é um só. Revogar à mão, reemitir à mão, trocar o contato, inativar e anonimizar continuam cortando na hora. Porque: cumpre o F23-28 ao pé da letra e tira o defeito também dos avisos de hoje.
     - *Custo:* se outra pessoa abriu o link velho, ela continua por até 60 minutos depois do aviso novo, em vez de cair nele. O corte de emergência, que é a revogação, não muda.
     - *Muda a segurança §5.3* ("reemitir revoga o anterior"). Nenhum ADR fala disso.
   - (b) Emitir outro sem mexer no anterior: ficam vários links válidos por 30 dias para a mesma pessoa, e o F23-28 deixa de valer.
   - (c) Reaproveitar o link anterior: impossível sem guardar o token em claro, porque o banco só tem o hash.
   - (d) Aceitar como está: sem código, mas um e-mail que ninguém pediu pode apagar uma resposta em andamento.
2. **D2 — Muitos lembretes no mesmo dia e o limite do provedor de e-mail** (F23-20, F23-21). Ligar a função faz todas as esperas da empresa vencerem no mesmo dia. O repositório não registra o limite do plano do Resend, e este ambiente não alcança o site dele.
   - (a) **Recomendado.** Um ritmo configurável: até 100 envios por execução, 25 por empresa, com meio segundo entre um e outro. O que sobra sai nas execuções seguintes. Se o provedor responder que o limite estourou, a rotina para, nada se perde, e #alertas avisa. Entre 8h e 19h45 isso dá até 1.200 envios por empresa e 4.800 no total por dia.
   - (b) Também um teto diário só para lembretes: protege os outros e-mails, mas adia lembretes para o dia seguinte, contra o F23-21.
   - (c) Sem ritmo: mais simples, mas uma empresa grande pode esbarrar no limite por segundo.
   - **O que o Daniel precisa conferir no painel do Resend antes do deploy do F23h:** o limite por **dia**, por **mês** e por **segundo** do plano em uso. A cota é uma só para todo o Acordu: se os lembretes a gastarem, param junto a confirmação de e-mail, a redefinição de senha e os convites. Se a cota diária for baixa (na casa de 100 por dia, como costuma ser em plano gratuito), o caminho é subir o plano antes de liberar a tela, ou adotar a (b) e mudar o F23-21.

### 1.2 Se a resposta de uma pergunta da spec for outra

| Pergunta | O que muda no design |
|---|---|
| 1 (a), lembrar a resolvida | Um tipo de lembrete a mais, com base em `resolvida_em` e um texto próprio; entra no F23e, e o F23-12 muda. |
| 2 (a) ou (b), nascer ligado | A migration do F23d preenche `lembretes_ligados_em` (todas, ou só no cadastro); a D2 vira condição do deploy do F23e, não do F23h. |
| 3 (a), cancelar sozinha | Uma transição pelo sistema, com motivo e prazo novos na configuração, no F23f; o fluxo BPMN muda. |
| 3 (b), não avisar | O F23f perde o aviso e a categoria nova; a linha que marca o fim continua. |
| 4 (a), link no e-mail | Página pública e token próprios: mais um PR e uma seção na segurança. |
| 4 (b), por solicitação | A coluna sai do contato e vai para a solicitação, com rota própria. |
| 4 (c), nenhuma opção | Sai a coluna do contato e o campo na ficha. |
| 5 (a), antigo continua vendo | Tabela de quem já foi contato e um modo só leitura no portal: mexe em `Ve` e em `Visiveis`; mais um PR. |
| 5 (b), novo só vê o que vem depois | Um corte por data em toda leitura do portal (conversa, anexos, entregas); mais um PR. |
| 6 (a), quem troca escolhe | Um campo no corpo da rota e no evento. |
| 6 (b), avisar o antigo | Um segundo e-mail no F23b, sem link. |
| 6 (c), não avisar | O e-mail sai do F23b, e o F23-106 muda. |

### 1.3 Técnicas (valem pela recomendação se o G2 não disser outra coisa)

Aqui a (a) é sempre a recomendada.

3. **D3 — Onde ficam a espera, a contagem e o histórico** (F23-01 a F23-20, F23-56 a F23-60).
   - (a) **Recomendado.** Guardar só o que não dá para calcular:
     - na solicitação, `aguardando_desde` (preenchida só em AGUARDANDO_CLIENTE) e `contato_trocado_em`;
     - na empresa, `lembretes_ligados_em` (nulo é desligado), `lembretes_intervalo` e `lembretes_quantidade`;
     - no contato, `lembretes_desligados`;
     - uma tabela `lembretes_cliente`: solicitação, contato, tipo, base da contagem, número, reserva e envio.

     A **base** é o maior entre `aguardando_desde`, `contato_trocado_em`, a última mensagem EXTERNA da equipe na espera, `lembretes_ligados_em`, `GravavelDesde` e `EnvioLiberadoEm`. A **quantidade enviada** é a contagem de linhas com aquela base. Mensagem nova, troca ou religar mudam a base, e a contagem volta a zero sem ninguém zerar nada. Porque: o lembrete nunca grava a solicitação, então não derruba com `409` a resposta do cliente nem a tela da equipe.
   - (b) Contador e base gravados na solicitação: leitura direta, mas cada mensagem da equipe e cada lembrete passariam a disputar a versão dela com a resposta do cliente.
   - (c) Só `marcadores_aviso`: não guarda para quem foi nem serve de histórico.
4. **D4 — A versão anterior da API durante o deploy e num rollback** (cuidado da espera aberta por ela). Ela muda o status e não conhece `aguardando_desde`: deixaria a coluna vazia ou, pior, com a data de uma espera antiga, que geraria lembrete indevido.
   - (a) **Recomendado.** Um gatilho no banco, em `solicitacoes`, ao incluir ou mudar o status: fora de AGUARDANDO_CLIENTE a coluna fica vazia; ao entrar sem data, recebe o instante atual. O domínio continua gravando a data dele, e o gatilho só completa o que faltar. Porque: vale para qualquer versão que grave, inclusive na volta de um rollback de dias. Provado no Postgres 17: a espera reaberta pela versão antiga ganha data nova, e a leitura da versão da linha não muda.
     - *Custo:* é o primeiro gatilho do projeto, uma regra que não se vê no C#. Fica em `ScriptsDeDados`, com teste de integração.
   - (b) A rotina adotar a data quando encontrar a coluna vazia: não pega a data velha que sobrou.
   - (c) Descobrir a espera pela auditoria a cada execução: faz de um registro de rastro a fonte de uma regra, e ele vence em 12 meses.
   - **Esperas já abertas na migration:** a data vem do último `solicitacao.status` para AGUARDANDO_CLIENTE na auditoria. Ela guarda 12 meses, e o banco de produção foi zerado em 25/11/2026, então cobre todas; sem registro, vale o instante da migration. Ninguém recebe lembrete por isso, porque a função nasce desligada e conta de quando for ligada.
5. **D5 — Dias úteis** (F23-01 a F23-05).
   - (a) **Recomendado.** No Domain, em `CalendarioUtil`, sem relógio: `SomarDiasUteis(dia, n)`, para a previsão, e `LimiteDoIntervalo(hoje, n)`, que devolve o último dia cuja contagem de `n` dias úteis já se completou em `hoje`. A Application converte esse dia num instante, no fuso da empresa, e venceu o que for anterior a ele. Porque: a consulta compara só um instante, o mesmo para todas as solicitações da empresa, e a regra fica testável sem banco.
   - (b) Contar os dias em SQL: repetiria expediente, feriado e fuso fora do domínio.
   - **Hora de sair:** só em dia útil e com o expediente já aberto. A exceção do F23-05 (expediente que abre depois da última execução do dia) precisa do horário do Scheduler, que vira uma constante da Application (`JanelaDoTick`: segunda a sábado, 7h00 a 19h45, São Paulo), com teste e nota no deploy-ci §5. Antes de abrir, só sai o que venceu num dia anterior e de empresa cuja abertura de hoje não terá mais execução.
6. **D6 — Não repetir e não perder** (F23-16 a F23-23).
   - (a) **Recomendado.** Reserva antes, confirmação depois. Para cada solicitação vencida:
     1. numa transação curta, trava a linha da solicitação para leitura, relê status, contato e base e grava a linha com `reservado_ate` daqui a 10 minutos. O índice único (empresa, solicitação, base, tipo, número) deixa uma execução só reservar;
     2. fora da transação, envia, com o Id da linha como **chave de idempotência**;
     3. grava `enviado_em`.

     Falha solta a reserva, e a execução seguinte tenta. Queda no meio deixa a reserva vencer sozinha antes da execução seguinte. Porque: nada se perde, e o caso raro (o provedor aceitou e o processo caiu antes de confirmar) é resolvido pela chave, que o provedor usa para não entregar de novo. Provado: 20 reservas ao mesmo tempo, uma só vence, também depois da reserva vencida.
     - *A confirmar no F23e:* o cabeçalho `Idempotency-Key` do Resend, que conheço mas não pude conferir aqui. Sem ele, sobra a chance de um e-mail repetido só nesse caso raro.
   - (b) Marcar antes e desmarcar na falha, como o `AlertasSla`: na queda no meio, o lembrete se perde.
   - (c) Marcar depois: duas execuções ao mesmo tempo mandam dois.
   - (d) Passar pela outbox: ela desiste de vez depois de 5 tentativas, contra o F23-17, e um dia cheio atrasaria os outros avisos.
   - Quem já estava recebendo a entrega no instante exato da troca ou da resposta conta como lembrado antes dela; é uma janela de milissegundos, e o link que foi junto cai com a troca.
7. **D7 — Troca ao mesmo tempo que outra coisa** (F23-75 a F23-79, F23-83, F23-93).
   - (a) **Recomendado.** Uma **trava da linha da solicitação**, num ponto só da Infrastructure (`ITravaDaSolicitacao`), como a da entrega formal:
     - a troca, a aprovação e a reprovação travam para gravar e **só depois** leem. Assim, quem aprova depois da troca recebe `404`, e não `409`, e quem troca depois da aprovação encontra FECHADA;
     - os avisos ao contato e a reserva do lembrete travam para leitura antes de emitir link ou enviar, e recomeçam se o contato mudou. Sem isso, um aviso em andamento criaria um link para o antigo **logo depois** de a troca revogar os dele, e esse link abriria a solicitação por 30 dias.

     A aprovação e a reprovação releem também o acesso do portal depois da trava, porque a sessão de link não olha o contato da solicitação.
   - (b) Só a versão da linha (`xmin`): não vê o link criado no meio e devolve `409` onde a spec pede `404`.
   - A **resposta** do antigo não trava, porque há envio de arquivo no meio. Em AGUARDANDO_CLIENTE ela pode receber `409`, com os anexos descartados; nos outros status, entra. É o que o F23-77 aceita.
   - **Contato inativado no mesmo instante** (F23-79): a troca não grava o cliente, então nunca o reativa. Se passar, a solicitação fica com contato inativo, e nenhum link funciona.
8. **D8 — API da troca e da configuração** (F23-44 a F23-55, F23-62, F23-64 a F23-75).
   - (a) **Recomendado.** Rotas próprias, como a troca de contrato e o recebimento por e-mail:

     | Rota | Permissão | Corpo e resposta |
     |---|---|---|
     | `PUT /solicitacoes/{id}/contato`, `If-Match` opcional | `solicitacao.editar` | `{ contatoId }` → `200` com a solicitação |
     | `GET /solicitacoes/{id}/lembretes` | `solicitacao.ver` | espera atual e histórico |
     | `GET` e `PUT /configuracoes/lembretes` | `configuracao.gerenciar` | `{ ligado, intervaloDiasUteis, quantidade }` |

     A tela velha não conhece essas rotas e não tem como mudar o que elas guardam (F23-52). No contato, `recebeLembretes` entra no `POST` e no `PATCH` de hoje como campo **opcional: ausente não muda nada**, a única exceção à regra "ausente apaga" desse formulário, escrita no contrato. O campo é obrigatório na resposta.
   - (b) Pôr tudo nos `PUT` que já existem: a tela velha apagaria o que não conhece.
   - **Recusas da troca, nesta ordem:** `403` → `404` → contato igual ao atual, `200` sem gravar → `422 transicao-invalida` (encerrada ou cliente inativo) → `400` em `contatoId`, com a mesma mensagem em todos os casos do F23-68 → `422 empresa-somente-leitura` → `409`.
9. **D9 — Valor novo que a versão anterior não sabe ler.** O sino, as preferências de aviso e o feed leem o tipo gravado e **lançam erro** num valor desconhecido. Depois de um rollback, uma troca no feed ou um aviso de sem resposta no sino quebraria essas telas inteiras.
   - (a) **Recomendado.** O F23a faz os três leitores pularem o valor que não conhecem, e os tipos novos só entram depois: o do feed no F23b, e o do sino no F23f. **Um deploy com o F23a precisa ir ao ar antes do que leva o F23b.** Porque: a versão para a qual se volta já sabe ler.
   - (b) Reaproveitar tipos existentes: a troca apareceria no feed como outra coisa, e desligar o e-mail de SLA desligaria também este.
   - (c) Aceitar o risco, como nos marcos anteriores.

### 1.4 Decisões de implementação (sem portão)

**Troca**
- `Solicitacao.TrocarContato(contatoId, agora)`: recusa FECHADA e CANCELADA, não faz nada se o contato é o mesmo, grava `ContatoTrocadoEm` e registra `SolicitacaoContatoAlterado` (anterior, novo, instante). A Application confere cliente ativo e contato ativo do mesmo cliente.
- Contato igual ao atual sai **antes** de aplicar o `If-Match`, senão a linha seria regravada; o caso de uso termina no `SalvarAsync` mesmo assim, para soltar a trava.
- **Links:** na mesma transação, revoga os do antigo **nesta** solicitação, inclusive os já substituídos (D1), que ainda podem ter sessão aberta.
- **Auditoria:** `solicitacao.contato`, com `de` e `para` por Id; frase "trocou o contato da solicitação", sem nome. **Feed:** `SOLICITACAO_CONTATO`, sem nome.
- **E-mail ao novo:** manipulador pós-commit em `AvisosAoContato`. Se o contato já mudou de novo, não sai nada: o da troca seguinte cuida. O texto segue o status na hora do envio; em RESOLVIDA, a data é `ResolvidaEm` mais os dias da empresa, no fuso dela.
- **Fio:** o e-mail da troca sai com assunto próprio e fora do fio, porque o novo nunca viu o e-mail original. Os seguintes seguem a regra de hoje (RF-NOT-06) e se agrupam entre si na caixa dele.
- **Aviso na fila:** já lê o contato na hora do envio, então vai ao novo. O de anexos recusados continua indo a quem respondeu, mesmo que seja o antigo: é resposta ao e-mail dele, só com o número.
- **Detalhe da equipe:** campo novo `contatoSemAviso` (nulo, `SEM_CONTATO`, `INATIVO`, `ANONIMIZADO`, `CLIENTE_INATIVO`), para o F23-61.

**Links (D1)**
- Coluna `substituido_em` em `acessos_portal`. Trocar o link por sessão exige que esteja vazia; a conferência por requisição não olha para ela. A lista de links válidos da equipe mostra só os não substituídos.
- A substituição acontece **depois** de o e-mail sair. Se o envio falha, o link anterior continua servindo.
- Se o provedor responde que já tinha aceitado aquele envio, o link recém-criado é revogado e nada é substituído, porque o e-mail entregue leva o anterior.

**Rotina**
- Passo `lembretes-cliente` no tick, depois da outbox, pelo `ExecutorPorTenant`. Empresa desligada, sem envio liberado ou de demonstração sai com uma leitura só; fora do expediente, com duas. Cliente de exemplo fica fora na consulta.
- A consulta devolve quem venceu, com os fatos (enviados na base, último envio, fim já marcado, contato e motivo). Um serviço puro do Domain, `ProximoPassoDoLembrete`, decide: enviar o número N, avisar que não há quem lembrar, avisar que acabou sem resposta, ou nada.
- **Mensagem da espera:** "Enviar e aguardar" passa a usar um instante só para a mensagem e para a espera. Para as gravadas pela versão anterior, a consulta aceita 5 segundos de folga.
- **Uma solicitação que falha não para as outras.** O passo soma as falhas e entra em `FalhasAsync` e na resposta do tick (`lembretesEnviados`, `avisosSemResposta`).
- **Rodízio:** cada execução começa por uma empresa diferente, para as grandes não ficarem sempre na frente.
- **Gravação por SQL**, fora do change tracker (ADR 0015, item 3): `lembretes_cliente` é classificada como **da empresa**, e a própria reserva confere no `INSERT` que a empresa grava.
- `MensagemEmail` ganha `ChaveDeIdempotencia` opcional. O adaptador do Resend a manda no cabeçalho e traduz o limite estourado em `LimiteDeEnvioException`, que faz a rotina parar; a Application não conhece o provedor.
- **Texto:** assunto "Lembrete: a solicitação #N aguarda sua resposta". Na origem EMAIL o assunto é o do fio, e essa frase vira a primeira linha, como em todo aviso de hoje.

**Fim dos lembretes**
- Dois tipos de linha: `SEM_QUEM_LEMBRAR`, com o motivo, e `SEM_RESPOSTA`. Cada um sai no máximo uma vez por base. Só o segundo encerra a contagem; depois do primeiro, se o contato voltar a receber, o lembrete sai (F23-35), e a contagem dele ainda pode terminar em `SEM_RESPOSTA`.
- Categoria nova `SEM_RESPOSTA` ("Cliente sem resposta"), com e-mail ligado por padrão. A chave de idempotência é por pessoa, para a nova tentativa não repetir a quem já recebeu.

**Configuração**
- `lembretes_ligados_em` só muda ao passar de desligado para ligado. Mudar intervalo ou quantidade não recomeça a contagem. Auditoria `configuracao.lembretes`, com antes e depois. `RestaurarDemonstracao` volta tudo ao padrão.
- O corpo recebe os números como decimais e confere que são inteiros, para o erro sair no campo (F23-46).

**Tela**
- `JanelaContatoDaSolicitacao`, ao lado da `JanelaContrato`. No `409`, relê a solicitação, mantém a escolha se ela ainda valer e deixa tentar de novo.
- A situação dos lembretes fica no painel da solicitação, com consulta própria, pedida só em espera ou ao abrir o histórico.
- A seção "Lembretes ao cliente" das Configurações é o **último** PR: até ela existir, ninguém liga a função pela tela.

**Migrations**
- `TrocaDeContato` (F23a): `contato_trocado_em`. `LinkSubstituido` (F23b): `substituido_em`. `LembretesAoCliente` (F23d): o resto, com o gatilho antes do preenchimento, para nada escapar entre os dois.
- `lembretes_desligados` guarda o "não", com padrão falso, para o contato criado pela versão anterior nascer permitido.
- O preenchimento regrava as solicitações em espera: uma tela aberta nelas durante o deploy recebe um `409` e recarrega.

**Desempenho e retenção**
- Índice parcial `(tenant_id, aguardando_desde)`, só das linhas em AGUARDANDO_CLIENTE. As mensagens usam o índice que já existe. Medido no Postgres 17 com uma empresa de 50 mil solicitações, 2 mil em espera: 15 ms por execução, sem varrer a tabela. A migration levou cerca de 0,1 s com 90 mil solicitações. O F23e deixa o par de testes de plano e de desempenho, como no F17f.
- `lembretes_cliente` fica enquanto a solicitação existir e sai com a empresa e com os exemplos. São no máximo 7 linhas por contagem, só com Ids. Reserva que nunca foi enviada, de uma base que passou, é apagada na reserva seguinte da mesma solicitação.

### 1.5 Riscos

- **R1 — Cota do e-mail.** O mais pesado: é dividida com os e-mails da conta (D2). A conferência do plano é condição do deploy do F23h.
- **R2 — Rollback.** Seguro para esperas, contagem e contatos (D4). Voltar para antes do F23a depois de alguém trocar um contato quebra o feed daquela empresa; por isso o deploy intermediário da D9. O evento da troca que estiver na fila num rollback não é entregue: a troca vale, e o e-mail ao novo se perde.
- **R3 — Empresa que só abre aos domingos** nunca recebe execução em dia útil, então os lembretes dela não saem. Mudar o Scheduler gastaria a cota do Neon para um caso raro; a ajuda diz isso.
- **R4 — Diminuir o intervalo** numa empresa com muitas esperas faz vencer várias de uma vez. Sai uma por solicitação, no ritmo da D2; a tela avisa ao salvar.
- **R5 — Download já autorizado.** O endereço de um anexo vale 5 minutos; quem o pediu logo antes da troca ainda baixa nesse tempo. É assim hoje em toda revogação.

## 2. Impacto nos documentos

- **ERS:** RF-NOT-07, RF-SOL-16 e os ajustes já estão neste PR.
- **ADR:** nenhum.
- **Convenções §1** (três regras que outros marcos seguirão):
  - "Trava da solicitação": quem dá acesso ao contato, ou decide por ele, trava a linha antes de ler (F23a);
  - "Valor novo lido por versão anterior": o leitor tolerante vai ao ar antes do valor (F23a);
  - "Coluna nova que a versão anterior deixaria incoerente": gatilho em `ScriptsDeDados`, com teste (F23d).
- **Convenções §5**, junto de "Avisos internos": envio agendado por reserva, chave de idempotência e confirmação (F23e).
- **Modelo de domínio:** §4.3, `TrocarContato` e `ContatoTrocadoEm` (F23a), `AguardandoDesde` (F23d); §4.1 e §4.11, opção do contato, configuração e dias úteis (F23d); §4.10, link substituído (F23b); seção nova do `LembreteCliente` (F23e, F23f); §7, o evento e os avisos (F23a, F23b).
- **Contrato da API:** §7, troca e `contatoSemAviso` (F23a, F23c), lembretes (F23g); §4.2 e §6 (F23d); §11, categoria (F23f); §11a e §11f, ações e feed (F23a, F23b, F23d); §12a, troca, lembrete e link (F23b, F23e); §12b, sem resposta (F23f). **OpenAPI:** `interno.json` em F23a, F23c, F23d, F23f e F23g; `portal.json` e `operacao.json`, nenhum.
- **Read side:** seção nova com a consulta de vencidos e a previsão (F23e, F23g); §9, índices e medida (F23d, F23e); §11, casos de borda.
- **Segurança:** §3.2, "só as que ele abriu ou em que é o contato" passa a "só as em que é o contato agora" (F23a); §5.3, o link substituído (F23b); §3.1, rotas; §8, ações (F23a, F23d).
- **Deploy e CI:** §5, passo do tick, ritmo e `JanelaDoTick` (F23e); §7, `Lembretes__EnviosPorExecucao`, `Lembretes__EnviosPorEmpresa` e `Lembretes__IntervaloEntreEnviosMs`, com padrão no código (F23e); §8, limites do rollback (F23a).
- **Setup de infra:** parte D, os limites do plano do Resend, com a data da conferência (F23e).
- **Estrutura do repositório:** nenhum.
- **Fluxo BPMN:** o lembrete e o aviso de sem resposta entram no trecho de AGUARDANDO_CLIENTE (F23f).
- **Política de privacidade:** nenhum (spec §5).
- **Ajuda:** a da troca no F23c; a dos lembretes, a do portal e as Novidades no F23h.
- **README, `docs/specs/README.md`, `docs/estado.md`:** no começo (orquestrador) e no F23h.

## 3. Divisão em PRs

Cada PR contra a `main`, sem empilhar, com testes e CI verde, um depois do merge do anterior. A `main` pode ir para produção em qualquer ponto. Dois cuidados de deploy: um com o F23a antes do que leva o F23b (D9), e a cota do Resend conferida antes do F23h (D2).

| PR | Entrega | Depende de | Cenários |
|---|---|---|---|
| F23a | Troca na API: domínio, rota, trava, links do antigo, portal, auditoria; leitores tolerantes | — | F23-64, F23-65, F23-66, F23-67, F23-68, F23-69, F23-70, F23-71, F23-72, F23-73, F23-74, F23-75, F23-76, F23-77, F23-78, F23-79, F23-80, F23-81, F23-82, F23-83, F23-84, F23-85, F23-86, F23-87, F23-88, F23-100, F23-103 |
| F23b | Avisos da troca: e-mail ao novo, feed e link que não derruba a sessão (D1) | F23a | F23-89, F23-90, F23-91, F23-92, F23-93, F23-94, F23-95, F23-96, F23-97, F23-101, F23-102 |
| F23c | Tela da troca e aviso de contato que não recebe, com a ajuda da troca | F23b | F23-61, F23-105, F23-106, F23-107, F23-108 |
| F23d | Base do lembrete: espera registrada, gatilho, dias úteis, configuração e opção do contato na API | — | F23-44, F23-45, F23-46, F23-47, F23-48, F23-49, F23-52, F23-53, F23-54, F23-55 |
| F23e | A rotina e o e-mail do lembrete | F23b, F23d | F23-01, F23-02, F23-03, F23-04, F23-05, F23-06, F23-07, F23-08, F23-09, F23-10, F23-11, F23-12, F23-13, F23-14, F23-15, F23-16, F23-17, F23-18, F23-19, F23-20, F23-21, F23-22, F23-23, F23-24, F23-25, F23-26, F23-27, F23-28, F23-29, F23-30, F23-31, F23-32, F23-37 |
| F23f | Quem não recebe, fim dos lembretes e aviso à equipe; lembretes depois da troca | F23e | F23-33, F23-34, F23-35, F23-36, F23-38, F23-39, F23-40, F23-41, F23-42, F23-43, F23-50, F23-51, F23-98, F23-99, F23-104 |
| F23g | O que a equipe vê na solicitação, API e tela | F23f | F23-56, F23-57, F23-58, F23-59, F23-60, F23-62, F23-63 |
| F23h | Telas da configuração e do contato, ajuda, Novidades e acessibilidade do marco; spec `Concluída`, `aoConcluirMarco`, `Closes #319` e `#411` | F23c, F23g | F23-109, F23-110, F23-111, F23-112, F23-113 |

Conferência: 113 cenários, cada um em exatamente um PR (27, 11, 5, 10, 33, 15, 7 e 5).

- **Troca e lembrete são independentes** até o F23d. O F23e só precisa do F23b por causa da D1; se o lembrete tiver de sair antes, o link muda de PR, e F23-60, F23-98 e F23-99 ficam para o último dos dois.
- **F23a sem o e-mail ao novo:** nenhuma tela chama a rota até o F23c.
- **F23e é o maior em cenários, não em código:** boa parte dos primeiros quinze são casos de uma mesma conta, já entregue no F23d, e vários confirmam o que não muda.
- **F23e antes do F23f:** quem não pode receber fica sem lembrete e sem aviso à equipe. Ninguém nota, porque a função só se liga pela tela no F23h.
- **F23-75 a F23-79 e F23-16:** testes de integração com duas conexões, nas duas ordens.

## 4. Registro

Uma linha por PR: o que entrou e as decisões não óbvias que surgiram na implementação.

- 31/12 — rascunho.

# Design — F23: lembrete ao cliente e troca do contato da solicitação

Spec: [spec.md](spec.md). Processo: skill `fabrica:processo` §3.3 (plugin `fabrica`) e `docs/processo.md`. ADRs: 0002, 0003, 0008, 0010, 0015, 0016, 0017. **ADR novo ou emendado: nenhum**; quatro regras viram convenção (§2). O que foi conferido e medido: [notas/arquiteto.md](notas/arquiteto.md).

| | |
|---|---|
| **Status** | Aprovado |
| **Data** | 31/12/2026 |
| **Issues** | #319, #411 |

Os comportamentos estão nos cenários; aqui fica o **como**, já seguindo a recomendação de cada pergunta da spec §4.

Em uma frase: a solicitação passa a guardar desde quando espera o cliente e quando trocou de contato; o resto da contagem é calculado na hora a partir do que já está gravado, e cada lembrete é uma linha própria, reservada antes do envio e confirmada depois. **Uma tabela, um índice parcial, um gatilho e sete colunas novos; nenhum serviço, pacote ou job do Scheduler novo.**

## 1. Decisões

Conferência contra os ADRs aceitos: nenhuma contradição. 0002: o link continua com hash, expiração e revogação, para uma solicitação só; os DTOs do portal não mudam. 0003: o SLA não muda, e os dias úteis saem do mesmo calendário. 0010: sem SDK, configuração por variável, migrations aditivas. 0015: a rotina roda no `ExecutorPorTenant`. 0016: o lembrete sai pela porta de canal.

### 1.1 Pedem a escolha do Daniel

**Decididas no chat em 31/12/2026 ("Aceitar as 8"): D1 (a) e D2 (a).**

Além das 6 perguntas da spec §4.

1. **D1 — O lembrete e o link sem senha** (F23-28, F23-114 a F23-118). Hoje cada aviso a quem não tem conta revoga o link anterior e derruba a sessão aberta por ele. Com um e-mail automático, isso pode acontecer enquanto o contato escreve a resposta, e ele perde o texto.
   - (a) **Recomendado.** O aviso novo **substitui** o link anterior: o link velho não abre mais nada, mas a sessão que ele já abriu segue até o fim dela (no máximo 60 minutos). Vale para todos os avisos automáticos ao contato, porque o caminho é um só. Revogar ou gerar outro à mão, trocar o contato, inativar e anonimizar cortam na hora também essa sessão. Porque: tira o defeito do lembrete e dos avisos de hoje, sem coluna nova e sem risco num rollback (§1.4).
     - *Custo:* um PR pequeno (F23b) e cinco cenários. Se outra pessoa abriu o link velho, ela continua por até 60 minutos depois do aviso novo, em vez de cair nele; o corte de emergência, que é a revogação, não muda.
     - *Muda a segurança §5.3* ("reemitir revoga o anterior"). Nenhum ADR fala disso.
   - (b) Emitir outro sem mexer no anterior: ficam vários links válidos por 30 dias para a mesma pessoa, e o F23-28 e o F23-115 deixam de valer.
   - (c) Reaproveitar o link anterior: impossível sem guardar o token em claro, porque o banco só tem o hash.
   - (d) Deixar como está: nenhum código. Sai o F23b: o F23-114 e o F23-118 deixam de valer, o F23-116 perde o sentido, o F23-115 já vale hoje, e o F23-117 vai para o F23a. Um envio que falha também continua matando o link que o contato tinha. Perde-se uma resposta só quando o lembrete sai com o contato escrevendo: raro por solicitação, mas é um e-mail que ninguém pediu apagando o que ele mesmo pede. **É a escolha certa se o objetivo for o marco mais curto.**
2. **D2 — Muitos lembretes no mesmo dia e o limite do provedor de e-mail** (F23-20, F23-21). Ligar a função faz todas as esperas da empresa vencerem no mesmo dia. O repositório não registra o limite do plano do Resend, e este ambiente não alcança o site dele.
   - (a) **Recomendado.** Um ritmo configurável: até 60 e-mails por execução, 25 por empresa, com meio segundo entre um e outro, dentro do tempo da D10. O que sobra sai nas execuções seguintes e, passado o limite do dia, no dia útil seguinte (F23-21). Contam também os e-mails à equipe.
     - **Quanto cabe por dia:** a rotina só envia da hora em que a empresa abre até a última execução, às 19h45, de 15 em 15 minutos. São tetos; o tempo pode reduzir:

       | A empresa abre às | Execuções no dia | Por empresa | No Acordu todo |
       |---|---|---|---|
       | 8h | 48 | 1.200 | 2.880 |
       | 9h | 44 | 1.100 | 2.640 |
       | 14h | 24 | 600 | 1.440 |
     - **Limite por segundo:** a rotina espera o que o provedor pedir (até 2 segundos) e tenta aquele e-mail mais uma vez; se recusar de novo, ele fica para a próxima execução, e ela segue.
     - **Cota do dia ou do mês:** a rotina para na hora, nada se perde, e #alertas avisa. As execuções seguintes tentam um e-mail só, até voltar a passar.
   - (b) Também um teto diário só para lembretes: protege os outros e-mails, e o F23-21 aceita que o excedente saia no dia útil seguinte. Contra: adia lembretes mesmo quando sobra cota, e o número certo depende de um plano que ainda não conhecemos.
   - (c) Sem ritmo: mais simples, mas uma empresa grande pode esbarrar no limite por segundo.
   - **O que o Daniel precisa conferir no painel do Resend antes do deploy do F23i:** o limite por **dia**, por **mês** e por **segundo** do plano em uso. A cota é uma só para todo o Acordu: se os lembretes a gastarem, param junto a confirmação de e-mail, a redefinição de senha e os convites. Se a cota diária for baixa (na casa de 100 por dia, como costuma ser em plano gratuito), o caminho é subir o plano antes de liberar a tela, ou adotar a (b), com um teto que deixe folga para os outros e-mails. A spec não muda em nenhum dos dois casos.

### 1.2 Se a resposta de uma pergunta da spec for outra

| Pergunta | O que muda no design |
|---|---|
| 1 (a), lembrar a resolvida | Um tipo de lembrete a mais, com base em `resolvida_em` e um texto próprio; entra no F23f, e o F23-12 muda. |
| 2 (a) ou (b), nascer ligado | A migration preenche `lembretes_ligados_em` (todas, ou só no cadastro); a D2 vira condição do deploy do F23f, não do F23i. |
| 3 (a), cancelar sozinha | Uma transição pelo sistema, com motivo e prazo novos na configuração, no F23g; o fluxo BPMN muda. |
| 3 (b), não avisar | O F23g perde o aviso e a categoria nova; a linha que marca o fim continua. |
| 4 (a), link no e-mail | Página pública e token próprios: mais um PR e uma seção na segurança. |
| 4 (b), por solicitação | A coluna sai do contato e vai para a solicitação, com rota própria. |
| 4 (c), nenhuma opção | Sai a coluna do contato e o campo na ficha. |
| 5 (a), antigo continua vendo | Tabela de quem já foi contato e um modo só leitura no portal: mexe em `Ve` e em `Visiveis`; mais um PR. |
| 5 (b), novo só vê o que vem depois | Um corte por data em toda leitura do portal (conversa, anexos, entregas); mais um PR. |
| 6 (a), quem troca escolhe | Um campo no corpo da rota e no evento. |
| 6 (b), avisar o antigo | Um segundo e-mail no F23c, sem link. |
| 6 (c), não avisar | O e-mail sai do F23c, e o F23-106 muda. |

### 1.3 Técnicas (valem pela recomendação se o G2 não disser outra coisa)

Aqui a (a) é sempre a recomendada.

3. **D3 — Onde ficam a espera, a contagem e o histórico** (F23-01 a F23-20, F23-56 a F23-60).
   - (a) **Recomendado.** Guardar só o que não dá para calcular:
     - na solicitação, `aguardando_desde` (preenchida só em AGUARDANDO_CLIENTE) e `contato_trocado_em`;
     - na empresa, `lembretes_ligados_em` (nulo é desligado), `lembretes_intervalo` e `lembretes_quantidade`;
     - no contato, `lembretes_desligados`;
     - uma tabela `lembretes_cliente`: solicitação, contato, tipo, base da contagem, número, motivo, reserva, primeira e última tentativa e envio. Para o aviso à equipe, também quantas tentativas e quem já recebeu o e-mail (§1.4).

     A **base** é o maior entre `aguardando_desde`, `contato_trocado_em`, a última mensagem EXTERNA da equipe na espera, `lembretes_ligados_em`, `GravavelDesde` e, quando existe, `EnvioLiberadoEm`. A **quantidade enviada** é a contagem de linhas com aquela base. Mensagem nova, troca, liberação ou religar mudam a base, e a contagem volta a zero sem ninguém zerar nada. Porque: o lembrete nunca grava a solicitação, então não derruba com `409` a resposta do cliente nem a tela da equipe.
   - (b) Contador e base gravados na solicitação: leitura direta, mas cada mensagem da equipe e cada lembrete passariam a disputar a versão dela com a resposta do cliente.
   - (c) Só `marcadores_aviso`: não guarda para quem foi nem serve de histórico.
4. **D4 — A versão anterior da API durante o deploy e num rollback** (F23-122, F23-123). Ela muda o status e não conhece `aguardando_desde`: deixaria a coluna vazia ou, pior, com a data de uma espera antiga, que geraria lembrete indevido.
   - (a) **Recomendado.** Um gatilho no banco, em `solicitacoes`, ao incluir ou mudar o status: fora de AGUARDANDO_CLIENTE a coluna fica vazia; ao entrar sem data, recebe o instante atual. O domínio continua gravando a data dele, e o gatilho só completa o que faltar. Porque: vale para qualquer versão que grave, inclusive na volta de um rollback de dias. Provado no Postgres 17: a espera reaberta pela versão antiga ganha data nova, e a leitura da versão da linha não muda.
     - *Custo:* é o primeiro gatilho do projeto, uma regra que não se vê no C#. Fica em `ScriptsDeDados`, com teste de integração.
   - (b) A rotina adotar a data quando encontrar a coluna vazia: não pega a data velha que sobrou.
   - (c) Descobrir a espera pela auditoria a cada execução: faz de um registro de rastro a fonte de uma regra, e ele vence em 12 meses.
   - **Esperas já abertas na migration:** a data vem do último `solicitacao.status` para AGUARDANDO_CLIENTE na auditoria. Ela guarda 12 meses, e o banco de produção foi zerado em 25/11/2026, então cobre todas; sem registro, vale o instante da migration.
5. **D5 — Dias úteis** (F23-01 a F23-05).
   - (a) **Recomendado.** No Domain, em `CalendarioUtil`, sem relógio: `SomarDiasUteis(dia, n)`, para a previsão, e `LimiteDoIntervalo(hoje, n)`, que devolve o último dia cuja contagem de `n` dias úteis já se completou em `hoje`. A Application converte esse dia num instante, no fuso da empresa, e venceu o que for anterior a ele. Porque: a consulta compara só um instante, o mesmo para todas as solicitações da empresa, e a regra fica testável sem banco.
   - (b) Contar os dias em SQL: repetiria expediente, feriado e fuso fora do domínio.
   - **Hora de sair:** em dia útil, da hora de abertura em diante, também depois da de fechamento. **Exceção do F23-05:** se o último dia útil não teve nenhuma execução depois da abertura, o que já estava vencido nele sai na primeira execução de hoje, sendo hoje dia útil, sem esperar abrir. Para saber isso, a janela do Scheduler vira uma constante da Application (`JanelaDoTick`: segunda a sábado, 7h00 a 19h45, São Paulo), com teste e nota no deploy-ci §5.
6. **D6 — Não repetir e não perder** (F23-16 a F23-23).
   - (a) **Recomendado.** Reserva antes, confirmação depois. Para cada solicitação vencida:
     1. numa transação curta, sob a trava da D7, relê status, contato e base, grava a linha com `reservado_ate` daqui a 10 minutos e emite o link. O índice único (empresa, solicitação, base, tipo, número) deixa uma execução só reservar;
     2. fora da transação, envia, com o Id da linha como **chave de idempotência**;
     3. conforme o resultado:

     | O provedor | A linha | Os links |
     |---|---|---|
     | aceitou | `enviado_em` | o novo substitui os anteriores (D1) |
     | recusou | fica, só com a reserva solta; a próxima execução tenta com a mesma chave | o novo é revogado; o anterior continua abrindo |
     | não se sabe (tempo esgotado, conexão caída, erro 5xx, processo morto) | igual, ou a reserva vence sozinha | **nenhum muda**: o e-mail pode ter chegado, e o link dele precisa abrir |
     | "chave já usada com outro conteúdo" | `enviado_em`: uma tentativa anterior já tinha saído | o novo é revogado; os emitidos antes de `primeira_tentativa_em` são substituídos, e os das tentativas continuam |

     A última linha é o caso comum depois de um tempo esgotado, porque cada tentativa leva um link diferente. A linha nunca é apagada enquanto a base valer, então a chave não muda. `primeira_tentativa_em` é gravada na primeira reserva, com o `EmitidoEm` do link daquela tentativa, e não muda mais. Porque: nada se perde, e só se repete se a chave vencer. Provado: 20 reservas ao mesmo tempo, uma só vence, também depois da reserva vencida.
     - **Premissa, a conferir na documentação do Resend como primeira tarefa do F23f:** o cabeçalho `Idempotency-Key`; mesma chave com corpo diferente dá `409 invalid_idempotent_request`; envio com a mesma chave ainda em andamento dá outro `409`, que conta como "não se sabe"; a chave vale 24 horas; e o `429` diz se é o limite por segundo ou a cota (D2).
     - **Outra premissa, conferida junto:** o provedor **não guarda a chave de um pedido que recusou ou que falhou nele**. Se guardar, a tentativa seguinte receberia "chave já usada com outro conteúdo" sem nada ter saído, e a tabela a contaria como enviada. Se esta premissa cair, mudam duas coisas no F23f:
       - a chave deixa de ser o Id da linha e passa a uma coluna, trocada a cada recusa certa; no "não se sabe", ela continua a mesma;
       - na última linha da tabela, nenhum link anterior é substituído, só o novo é revogado: na dúvida, o link que o contato já tem continua abrindo, até o aviso seguinte.
     - **O que sobra:** se não se soube o resultado e a tentativa seguinte só ocorrer mais de 24 horas depois (fim de semana, parada longa), o contato pode receber dois.
     - **Plano B, se não houver chave de idempotência, ou ela não funcionar assim:** "não se sabe" depois de o pedido ter saído conta como enviado, com o link novo e os anteriores abrindo; só o que certamente não saiu é tentado de novo. Troca um possível repetido por um possível perdido, e o lembrete seguinte cobre.
   - (b) Token do link calculado a partir do Id do lembrete, para o corpo se repetir: enfraquece a regra do token aleatório (segurança §5.3), e o corpo ainda mudaria com o título ou o nome.
   - (c) Marcar antes e desmarcar na falha, como o `AlertasSla`: na queda no meio, o lembrete se perde.
   - (d) Marcar depois: duas execuções ao mesmo tempo mandam dois.
   - (e) Passar pela outbox: ela desiste de vez depois de 5 tentativas, contra o F23-17, e um dia cheio atrasaria os outros avisos.
7. **D7 — Troca e avisos ao mesmo tempo que outra coisa** (F23-75 a F23-79, F23-83, F23-93, F23-117).
   - (a) **Recomendado.** Uma **trava da linha da solicitação**, num ponto só da Infrastructure (`ITravaDaSolicitacao`), como a da entrega formal: trava e **só depois** lê. É um tipo de trava só, que espera outra igual e a gravação da solicitação, mas não segura quem grava uma mensagem nova. Passam por ela:

     | Quem | O que a trava cobre |
     |---|---|
     | Troca do contato | da leitura até o commit |
     | Aprovar e reprovar no portal | da leitura até o commit |
     | Emissão do link num aviso, e a reserva do lembrete | reler status e contato, inserir o link, commit. **O envio fica fora** |
     | Substituição dos links, depois do envio | ler os do par (solicitação, contato), gravar, commit |
     | Gerar link à mão e revogar | da leitura até o commit; o e-mail do link fica fora |

     - **Sem a trava na emissão**, um aviso em andamento criaria um link para o antigo logo depois de a troca revogar os dele, e esse link abriria a solicitação por 30 dias.
     - **Gerar link à mão entra** para ter ordem com os avisos, mas continua valendo para qualquer contato ativo do cliente, como hoje: não confere se é o da solicitação.
     - **`ConversaAsync` vem antes da trava.** Ela salva, e salvar faz o commit da transação aberta, o que soltaria a trava no meio. A ordem em `AvisosAoContato` passa a ser: conferências e conversa; trava, releitura e link; envio; substituição.
     - Se o contato mudou entre a leitura e a trava, o aviso recomeça com o novo. Para contato com conta, que não recebe link, a releitura é a mesma.
   - **Dois avisos ao mesmo tempo (F23-117):** cada um substitui só os links emitidos **antes** do próprio, por (`EmitidoEm`, Id). Debaixo da trava, `EmitidoEm` é sempre maior que o do último link do par (o mecanismo está em §1.4). Provado nas duas ordens, com um relógio 5 segundos atrasado e com seis ao mesmo tempo: sobra um link, o do aviso mais recente.
   - **O `404` do F23-78:** o filtro do portal confere o acesso antes do caso de uso e guarda o resultado na requisição. Aprovar e reprovar passam a **reler** o acesso depois da trava (`IPortalAtual.RelerAsync`). Se ele sumiu nesse meio-tempo, ou se a solicitação não é mais dele, a resposta é `404`; hoje a primeira viraria `403`. Quem chega com a troca já gravada nem passa do filtro: com link, `401` (F23-83); com conta, `404` (F23-81).
   - A **resposta** do antigo não trava, porque há envio de arquivo no meio. Em AGUARDANDO_CLIENTE ela pode receber `409`, com os anexos descartados; nos outros status, entra. É o que o F23-77 aceita.
   - **Contato inativado no mesmo instante** (F23-79): a troca não grava o cliente, então nunca o reativa. Se passar, a solicitação fica com contato inativo, e nenhum link funciona.
   - (b) Só a versão da linha (`xmin`): não vê o link criado no meio e devolve `409` onde a spec pede `404`.
8. **D8 — API da troca e da configuração** (F23-44 a F23-55, F23-62, F23-64 a F23-75, F23-121).
   - (a) **Recomendado.** Rotas próprias, como a troca de contrato e o recebimento por e-mail:

     | Rota | Permissão | Corpo e resposta |
     |---|---|---|
     | `PUT /solicitacoes/{id}/contato`, `If-Match` opcional | `solicitacao.editar` | `{ contatoId }` → `200` com a solicitação |
     | `GET /solicitacoes/{id}/lembretes` | `solicitacao.ver` | espera atual e histórico |
     | `GET` e `PUT /configuracoes/lembretes` | `configuracao.gerenciar` | `{ ligado, intervaloDiasUteis, quantidade }` |

     A tela velha não conhece essas rotas e não tem como mudar o que elas guardam (F23-52). No contato, `recebeLembretes` entra no `POST` e no `PATCH` de hoje como campo **opcional: ausente não muda nada**, a única exceção à regra "ausente apaga" desse formulário, escrita no contrato. O campo é obrigatório na resposta.
   - (b) Pôr tudo nos `PUT` que já existem: a tela velha apagaria o que não conhece.
   - **Respostas da troca, nesta ordem:**
     1. `403` sem permissão;
     2. `404` de outra empresa ou inexistente;
     3. `400` em `contatoId`, se ele não veio. Vem antes da comparação, senão "nenhum" seria igual ao atual numa solicitação sem contato;
     4. `200` sem gravar nada, se já é o contato atual, mesmo inativo, com a solicitação encerrada ou com o `If-Match` velho;
     5. `422 transicao-invalida`: encerrada ou cliente inativo;
     6. `400` em `contatoId`, com a mesma mensagem em todos os casos do F23-68;
     7. `422 empresa-somente-leitura`;
     8. `409`.
9. **D9 — Valor novo que uma versão anterior não sabe ler** (F23-124, F23-125). O sino e o feed leem o tipo gravado e **lançam erro** num valor desconhecido. Depois de um rollback, uma troca no feed ou um aviso de sem resposta no sino quebraria essas telas inteiras.
   - (a) **Recomendado.** Dois cuidados:
     - **Sino e feed:** o F23a faz as consultas trazerem só os tipos que a versão conhece, inclusive nas contagens. Os tipos novos entram depois: o do feed no F23c, e o do sino no F23g. **Um deploy com o F23a precisa ir ao ar antes do que leva o F23c**, para a versão a que se volta já saber ler.
     - **Preferências:** a escolha sobre o aviso novo fica numa **coluna própria** (`sem_resposta_email_desligado`), fora da lista de hoje. Nenhuma versão anterior a conhece, então nenhuma a regrava nem tropeça nela. **O F23-125 vale assim até na versão no ar hoje**, que regrava a lista inteira. E, no `PUT`, só para esta categoria, ausente não muda nada, por causa da tela velha.
   - (b) Reaproveitar tipos existentes: a troca apareceria no feed como outra coisa, e desligar o e-mail de SLA desligaria também este.
   - (c) Aceitar o risco, como nos marcos anteriores.
10. **D10 — Tempo da execução** (F23-21, F23-22). O tick é uma requisição só. O `deploy.yml` e o setup não fixam prazo nenhum, então valem os padrões dos provedores: 180 segundos no Scheduler e 300 no Cloud Run, pelo que conheço, a conferir no console no F23f.
    - (a) **Recomendado.** O passo do lembrete é o **último**, depois da outbox, dos alertas de SLA, dos cronômetros e das sugestões, e tem orçamento de tempo: não começa um envio novo depois de 60 segundos dele nem de 100 segundos do tick. No pior caso, um envio que gasta os 15 segundos, espera 2 e tenta de novo, o passo acaba em 132 segundos. O que ficou sai na execução seguinte; se nem começar por falta de tempo, #alertas avisa.
    - (b) Um job próprio no Scheduler: o plano gratuito tem 3 e já usamos 2 (ADR 0010), e acordaria o banco mais vezes.
    - (c) Só o teto por quantidade: 60 envios lentos chegariam a 15 minutos.

### 1.4 Decisões de implementação (sem portão)

**Troca**
- `Solicitacao.TrocarContato(contatoId, agora)`: recusa FECHADA e CANCELADA, não faz nada se o contato é o mesmo, grava `ContatoTrocadoEm` e registra `SolicitacaoContatoAlterado` (anterior, novo, instante). A Application confere cliente ativo e contato ativo do mesmo cliente.
- Contato igual ao atual sai **antes** de aplicar o `If-Match`, senão a linha seria regravada; o caso de uso termina no `SalvarAsync` mesmo assim, para soltar a trava.
- **Links:** na mesma transação, revoga todos os do antigo **nesta** solicitação, inclusive os já substituídos, que ainda podem ter sessão aberta.
- **Auditoria:** `solicitacao.contato`, com `de` e `para` por Id; frase "trocou o contato da solicitação", sem nome. **Feed:** `SOLICITACAO_CONTATO`, sem nome.
- **E-mail ao novo:** manipulador pós-commit em `AvisosAoContato`. Se o contato já mudou de novo, não sai nada: o da troca seguinte cuida. O texto segue o status na hora do envio; em RESOLVIDA, a data é `ResolvidaEm` mais os dias da empresa, no fuso dela.
- **Fio:** o e-mail da troca sai com assunto próprio e fora do fio, porque o novo nunca viu o e-mail original. Os seguintes seguem a regra de hoje (RF-NOT-06) e se agrupam entre si na caixa dele.
- **Aviso na fila:** já lê o contato na hora do envio, então vai ao novo. O de anexos recusados continua indo a quem respondeu, mesmo que seja o antigo: é resposta ao e-mail dele, só com o número.
- **Detalhe da equipe:** campo novo `contatoSemAviso` (nulo, `SEM_CONTATO`, `INATIVO`, `ANONIMIZADO`, `CLIENTE_INATIVO`), para o F23-61. Com `CLIENTE_INATIVO`, que prevalece sobre os outros, a tela mostra o motivo sem a ação de trocar.

**Links (D1)**
- `AcessoPortal.Substituir(agora)` faz duas coisas, sem coluna nova:
  - troca o hash por um texto que não é hash de token nenhum (`substituido:` e o Id, com 64 caracteres): o link não é mais encontrado e recebe a recusa de sempre;
  - encurta `expira_em` para daqui a 61 minutos, se for depois disso. A sessão de link vale 60 minutos e 30 segundos de tolerância, então nenhuma cai antes da hora.
- **Ordem dos links do par (solicitação, contato):** o `EmitidoEm` de um link novo é o maior entre o relógio e o `EmitidoEm` do último link do par mais 1 microssegundo.
  - O último é lido **depois** da trava, contando também os revogados, os vencidos e os substituídos.
  - Assim, a ordem dos links é a ordem em que as emissões pegaram a trava, mesmo com o relógio de uma instância adiantado.
  - A conta fica num ponto só, usado pelos avisos, pelo lembrete e pelo **link gerado à mão**.
- **Vale em qualquer versão:** a anterior também não acha o hash, então um rollback não reabre link substituído. Uma coluna `substituido_em` não daria isso.
- **Revogar à mão** (F23-116) corta **todos** os não revogados do par (solicitação, contato), e não só o do Id recebido, que pode já ter sido substituído. Se o do Id já estava revogado, nada muda, como hoje. A trilha guarda os Ids cortados.
- Gerar à mão, trocar, inativar e anonimizar já pegam todos os não revogados, e um substituído não é revogado.
- A lista de links da equipe esconde os substituídos.
- Se a substituição falhar depois do envio (o contato foi inativado no mesmo instante, por exemplo), ela relê e tenta uma vez; falhando de novo, só registra no log. Nunca devolve a mensagem à outbox, que mandaria o e-mail outra vez.
- Falha do envio de qualquer aviso segue a tabela da D6. Os avisos da outbox continuam sem chave de idempotência, como hoje.

**Rotina**
- Passo `lembretes-cliente`, o último do tick (D10), pelo `ExecutorPorTenant`. Empresa desligada ou de demonstração sai com uma leitura só; fora da hora de sair, com duas. Cliente de exemplo fica fora na consulta.
- **Empresa sem envio liberado (F23-36) não sai cedo:** conta pelos outros marcos, e quem vence cai em "sem quem lembrar" com o motivo `ENVIO_NAO_LIBERADO`, que prevalece sobre os do contato. O `AvisoInterno` já manda ao sino de todos e, por e-mail, só a quem criou a empresa.
- A consulta devolve quem venceu, com os fatos (enviados na base, último envio, aviso já dado, contato e motivo). Um serviço puro do Domain, `ProximoPassoDoLembrete`, decide: enviar o número N, avisar a equipe, encerrar, ou nada. Diminuir o intervalo (F23-119) não pede código: o passo é sempre um por solicitação e por vez, e o seguinte conta do último envio.
- **Ordem:** primeiro quem nunca foi tentado, depois pela última tentativa. Um endereço que sempre falha não toma a vez dos outros.
- **Mensagem da espera:** "Enviar e aguardar" passa a usar um instante só para a mensagem e para a espera. Para as gravadas pela versão anterior, a consulta aceita 5 segundos de folga.
- **Uma solicitação que falha não para as outras.** O passo soma as falhas e entra em `FalhasAsync` e na resposta do tick (`lembretesEnviados`, `avisosSemResposta`).
- **Rodízio:** cada execução começa por uma empresa diferente, para as mesmas não ficarem sempre na frente.
- **Gravação por SQL**, fora do change tracker (ADR 0015, item 3): `lembretes_cliente` é classificada como **da empresa**, e a própria reserva confere no `INSERT` que a empresa grava.
- `MensagemEmail` ganha `ChaveDeIdempotencia` opcional. O adaptador do Resend a manda no cabeçalho, lê da recusa só o nome do erro e a traduz em exceções próprias (já aceito, limite por segundo, cota); a Application não conhece o provedor.
- **Texto:** assunto "Lembrete: a solicitação #N aguarda sua resposta". Na origem EMAIL o assunto é o do fio, e essa frase vira a primeira linha, como em todo aviso de hoje.

**Aviso à equipe**
- Uma linha do tipo `SEM_RESPOSTA` por base, no máximo, com o motivo ou sem ele:
  - **sem motivo**, os lembretes acabaram, e a contagem está encerrada, mesmo que a empresa aumente a quantidade (F23-51);
  - **com motivo**, não havia quem lembrar, e a contagem não encerra: se o contato voltar a receber, saem só os lembretes que faltam (F23-35).
- Se eles também acabarem, a mesma linha perde o motivo e encerra a contagem, **sem segundo aviso** ("uma vez por contagem"); a tela passa a dizer que acabaram sem resposta.
- Categoria nova `SEM_RESPOSTA` ("Cliente sem resposta"), com e-mail ligado por padrão.
- **Um destinatário que sempre falha não prende o aviso nem o repete aos outros:**
  - primeiro o sino de todos, que já é idempotente; depois os e-mails, um a um. O `AvisoInterno` ganha essa separação;
  - cada e-mail aceito grava o Id da pessoa na linha, e a nova tentativa manda só a quem falta, sem depender das 24 horas da chave;
  - depois de 3 tentativas com falha, o aviso é concluído assim mesmo: todos o têm no sino, e a falha vai ao log e à contagem do passo. Parar pela cota não conta como tentativa;
  - a chave de idempotência, por linha e pessoa, cobre só o "não se sabe", com a mesma sobra da D6.
- O limite de 3 é só do aviso à equipe. O lembrete ao contato continua tentando a cada execução (F23-17), porque não tem outro caminho.

**Configuração**
- `lembretes_ligados_em` só muda ao passar de desligado para ligado. Mudar intervalo ou quantidade não recomeça a contagem. Auditoria `configuracao.lembretes`, com antes e depois. `RestaurarDemonstracao` volta tudo ao padrão.
- O corpo recebe os números como decimais e confere que são inteiros, para o erro sair no campo (F23-46).
- **A rota só entra no F23i, junto da tela.** Se a API já deixasse ligar antes de a rotina estar pronta, a base ficaria parada naquele dia, e o deploy da rotina mandaria de uma vez um lembrete a cada espera antiga, sem o aviso à equipe. Sem a rota, ninguém liga, e não é preciso uma variável de proteção.

**Tela**
- `JanelaContatoDaSolicitacao`, ao lado da `JanelaContrato`. No `409`, relê a solicitação, mantém a escolha se ela ainda valer e deixa tentar de novo.
- A situação dos lembretes fica no painel da solicitação, com consulta própria, pedida só em espera ou ao abrir o histórico.
- **A situação sai do estado dos lembretes**, pelo mesmo `ProximoPassoDoLembrete` da rotina, e não de o aviso à equipe ter saído (F23-56 a F23-58). Vale a primeira que servir:
  1. **acabaram sem resposta:** a contagem está encerrada, ou todos saíram e passou mais um intervalo. Vale mesmo que o contato tenha deixado de receber depois, ou que o aviso anterior tenha sido por falta de quem lembrar;
  2. **todos saíram**, e o último intervalo ainda corre: mostra os enviados, sem próximo;
  3. **não há quem lembrar**, com o motivo de agora (os do F23-57);
  4. **o dia previsto** do próximo.
- O aviso do intervalo menor (F23-120) compara com o valor gravado, só com os lembretes ligados, e aparece ao digitar, sem consultar quantas são.

**Migrations**
- `TrocaDeContato` (F23a): `contato_trocado_em`. `LembretesAoCliente` (F23e): as colunas da D3 e a tabela, com o gatilho antes do preenchimento, para nada escapar entre os dois. `PreferenciaSemResposta` (F23g): a coluna da D9.
- `lembretes_desligados` guarda o "não", com padrão falso, para o contato criado pela versão anterior nascer permitido.
- O preenchimento regrava as solicitações em espera: uma tela aberta nelas durante o deploy recebe um `409` e recarrega.

**Desempenho e retenção**
- Índice parcial `(tenant_id, aguardando_desde)`, só das linhas em AGUARDANDO_CLIENTE. As mensagens usam o índice que já existe. Medido no Postgres 17 com uma empresa de 50 mil solicitações, 2 mil em espera: 15 ms por execução, sem varrer a tabela. A migration levou cerca de 0,1 s com 90 mil solicitações. O F23f deixa o par de testes de plano e de desempenho, como no F17f.
- `lembretes_cliente` fica enquanto a solicitação existir e sai com a empresa e com os exemplos. São no máximo 6 linhas por contagem, só com Ids. Reserva que nunca foi enviada, de uma base que passou, é apagada na reserva seguinte da mesma solicitação.

### 1.5 Riscos

- **R1 — Cota do e-mail.** O mais pesado: é dividida com os e-mails da conta (D2). A conferência do plano é condição do deploy do F23i.
- **R2 — Rollback.** Seguro para esperas, contagem, contatos, preferências (D4, D9) e links: um substituído não volta a abrir em versão nenhuma. **Só não se pode voltar para antes do F23a** depois de gravar uma troca no feed ou um aviso de sem resposta no sino: essas telas quebrariam. Por isso o deploy intermediário da D9. O evento da troca que estiver na fila num rollback não é entregue: a troca vale, e o e-mail ao novo se perde.
- **R3 — Empresa que só abre aos domingos** nunca recebe execução em dia útil, então os lembretes dela não saem. Mudar o Scheduler gastaria a cota do Neon para um caso raro; a ajuda diz isso.
- **R4 — Diminuir o intervalo** numa empresa com muitas esperas faz vencer várias de uma vez. Sai um por solicitação (F23-119), no ritmo da D2, e a tela avisa antes de salvar (F23-120).
- **R5 — Idempotência do provedor não conferida** (D6). Sem ela, vale o plano B.
- **R6 — Download já autorizado.** O endereço de um anexo vale 5 minutos; quem o pediu logo antes da troca ainda baixa nesse tempo. É assim hoje em toda revogação.

## 2. Impacto nos documentos

- **ERS:** RF-NOT-07, RF-SOL-16 e os ajustes já estão neste PR.
- **ADR:** nenhum.
- **Convenções §1** (três regras que outros marcos seguirão):
  - "Trava da solicitação": quem dá acesso ao contato, ou decide por ele, trava a linha antes de ler, e o envio fica fora (F23a);
  - "Valor novo lido por versão anterior": o leitor tolerante vai ao ar antes do valor, e escolha que a versão anterior regravaria ganha coluna própria (F23a);
  - "Coluna nova que a versão anterior deixaria incoerente": gatilho em `ScriptsDeDados`, com teste (F23e).
- **Convenções §5**, junto de "Avisos internos": envio agendado por reserva, chave de idempotência e confirmação, com orçamento de tempo (F23f).
- **Modelo de domínio:** §4.3, `TrocarContato` e `ContatoTrocadoEm` (F23a), `AguardandoDesde` (F23e); §4.1 e §4.11, opção do contato, configuração e dias úteis (F23e); §4.10, link substituído (F23b); seção nova do `LembreteCliente` (F23f, F23g); §7, o evento e os avisos (F23a, F23c).
- **Contrato da API:** §7, troca e `contatoSemAviso` (F23a, F23d), lembretes (F23h); §4.2, configuração (F23i); §6, contato (F23e); §11, categoria e a exceção do `PUT` de preferências (F23g); §11a e §11f, ações e feed (F23a, F23c, F23i); revogação do link pelo par (F23b); §12a, troca, lembrete e link (F23b, F23c, F23f); §12b, sem resposta (F23g). **OpenAPI:** `interno.json` em F23a, F23d, F23e, F23g, F23h e F23i; `portal.json` e `operacao.json`, nenhum.
- **Read side:** seção nova com a consulta de vencidos e a previsão (F23f, F23h); §9, índices e medida (F23e, F23f); §11, casos de borda.
- **Segurança:** §3.2, "só as que ele abriu ou em que é o contato" passa a "só as em que é o contato agora" (F23a); §5.3, link substituído, sessão que segue e revogação pelo par (F23b); §3.1, rotas; §8, ações (F23a, F23i).
- **Deploy e CI:** §5, passo do tick, ritmo, orçamento de tempo, prazos do Scheduler e do Cloud Run e `JanelaDoTick` (F23f); §7, `Lembretes__EnviosPorExecucao`, `Lembretes__EnviosPorEmpresa`, `Lembretes__IntervaloEntreEnviosMs` e `Lembretes__SegundosPorExecucao`, com padrão no código (F23f); §8, limites do rollback (F23a).
- **Setup de infra:** parte D, os limites do plano do Resend, com a data da conferência (F23f).
- **Estrutura do repositório:** nenhum.
- **Fluxo BPMN:** o lembrete e o aviso de sem resposta entram no trecho de AGUARDANDO_CLIENTE (F23g).
- **Política de privacidade:** nenhum (spec §5).
- **Ajuda:** a da troca no F23d; a dos lembretes, a do portal e as Novidades no F23i.
- **README, `docs/specs/README.md`, `docs/estado.md`:** no começo (orquestrador) e no F23i.

## 3. Divisão em PRs

Cada PR contra a `main`, sem empilhar, com testes e CI verde, um depois do merge do anterior. A `main` funciona se for publicada em qualquer ponto, com **duas ressalvas de deploy**:
- **antes do deploy que leva o F23c, um deploy com o F23a.** Publicar os dois juntos funciona, mas deixa sem volta segura para a versão de hoje (D9, R2);
- **antes do deploy que leva o F23i, a cota do Resend conferida** (D2).

| PR | Entrega | Depende de | Cenários |
|---|---|---|---|
| F23a | Troca na API: domínio, rota, trava, links do antigo, portal, auditoria; sino e feed tolerantes | — | F23-64, F23-65, F23-66, F23-67, F23-68, F23-69, F23-70, F23-71, F23-72, F23-73, F23-74, F23-75, F23-76, F23-77, F23-78, F23-79, F23-80, F23-81, F23-82, F23-83, F23-84, F23-85, F23-86, F23-87, F23-88, F23-100, F23-103, F23-124 |
| F23b | Link substituído (D1), em todos os avisos ao contato | F23a | F23-114, F23-115, F23-116, F23-117, F23-118 |
| F23c | Avisos da troca: e-mail ao novo e feed | F23b; **deploy** do F23a | F23-89, F23-90, F23-91, F23-92, F23-93, F23-94, F23-95, F23-96, F23-97, F23-101, F23-102 |
| F23d | Tela da troca e aviso de contato que não recebe, com a ajuda da troca | F23c | F23-61, F23-105, F23-106, F23-107, F23-108 |
| F23e | Base do lembrete: espera registrada, gatilho, dias úteis, colunas da configuração e opção do contato na API | — | F23-53, F23-54, F23-55 |
| F23f | A rotina e o e-mail do lembrete | F23b, F23e | F23-01, F23-02, F23-03, F23-04, F23-05, F23-06, F23-07, F23-08, F23-09, F23-10, F23-11, F23-12, F23-13, F23-14, F23-15, F23-16, F23-17, F23-18, F23-19, F23-20, F23-21, F23-22, F23-23, F23-24, F23-25, F23-26, F23-27, F23-28, F23-29, F23-30, F23-31, F23-32, F23-37, F23-122, F23-123 |
| F23g | Quem não recebe, fim dos lembretes e aviso à equipe; lembretes depois da troca | F23f; **deploy** do F23a | F23-33, F23-34, F23-35, F23-36, F23-38, F23-39, F23-40, F23-41, F23-42, F23-43, F23-50, F23-51, F23-98, F23-99, F23-104, F23-119, F23-125 |
| F23h | O que a equipe vê na solicitação, API e tela | F23g | F23-56, F23-57, F23-58, F23-59, F23-60, F23-62, F23-63, F23-121 |
| F23i | Configuração, API e tela, e tela do contato; ajuda, Novidades e acessibilidade do marco; spec `Concluída`, `aoConcluirMarco`, `Closes #319` e `#411` | F23d, F23h; **cota do Resend** | F23-44, F23-45, F23-46, F23-47, F23-48, F23-49, F23-52, F23-109, F23-110, F23-111, F23-112, F23-113, F23-120 |

Conferência: 125 cenários, cada um em exatamente um PR (28, 5, 11, 5, 3, 35, 17, 8 e 13).

- **Troca e lembrete são independentes** até o F23e. O F23f só precisa do F23b por causa da D1, e o F23b, só da trava do F23a.
- **F23a sem o e-mail ao novo:** nenhuma tela chama a rota até o F23d.
- **F23e tem poucos cenários de propósito:** o que ele prepara (espera, gatilho, dias úteis) tem testes próprios de domínio e de banco, e só vira comportamento no F23f.
- **F23f é o maior em cenários, não em código:** boa parte dos primeiros quinze são casos de uma mesma conta, e vários confirmam o que não muda. Os testes ligam a função pelo domínio.
- **F23-124** é provado no F23a com um tipo desconhecido gravado direto no banco. **F23-125** é provado no F23g também com a gravação que a versão de hoje faz.
- **F23-16, F23-75 a F23-79 e F23-117:** testes de integração com duas conexões, nas duas ordens.

## 4. Registro

Uma linha por PR: o que entrou e as decisões não óbvias que surgiram na implementação.

- 31/12 — rascunho.
- 31/12 — revisado depois da conferência antes do G2: resultado do envio e links (D6), link substituído sem coluna (D1), trava única (D7), preferência em coluna própria (D9), tempo da execução (D10), configuração no último PR.
- 31/12 — ajustes da segunda conferência: chave guardada numa recusa (D6), ordem dos links, tentativas do aviso à equipe, situação na tela pelo estado dos lembretes.
- 31/12 — G2: PR #417 mesclado; as 6 perguntas da spec, a D1 e a D2 aceitas no chat ("Aceitar as 8").
- 31/12 — F23a: troca na API. A trava devolve a solicitação já relida, porque o EF repetiria a leitura de antes dela. O aviso que cruza com a troca relê o contato depois da trava e vai ao novo. Marcar o sino como lido também ignora a categoria desconhecida, para ela voltar como não lida.
- 31/12 — F23b: link substituído em todos os avisos ao contato, sem migration. A emissão e o acerto dos links depois do envio ficam num ponto só (`LinksDoContato`), que o F23f reaproveita. O adaptador do Resend passa a distinguir a recusa certa (`EmailRecusadoException`) do "não se sabe", e o prazo esgotado deixa de sair como cancelamento, que a outbox não contava como falha. O acerto que falha no banco é desfeito no próprio escopo (rollback e mudanças esquecidas), para a segunda tentativa e os manipuladores seguintes não herdarem a transação abortada. **Limite do rollback:** a versão anterior não reabre link substituído, mas o lista na tela da equipe por até 61 minutos; e nela, revogar corta só o link do Id, não a sessão dos substituídos. Para cortá-las ali: gerar outro link à mão, trocar ou inativar o contato.
- 02/01 — F23a e F23b conferidos no deploy de 02/01 (`915ec03`, execução 53319839924, terceira tentativa; as duas primeiras pararam na conferência da CI, antes de publicar): migration `TrocaDeContato` aplicada e health verde nos passos do workflow; pela borda, de fora, health `200`, `PUT /solicitacoes/{id}/contato` com `401` sem login e os cabeçalhos do SPA. A condição de deploy do F23c e do F23g está cumprida. Falta à mão: com um contato sem conta, a página aberta pelo link aceitar a resposta depois de um aviso novo, e o link antigo não abrir.

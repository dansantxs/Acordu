# Design — F22: anonimizar contato a pedido do titular (LGPD)

Spec: [spec.md](spec.md). Processo: skill `fabrica:processo` §3.3 (plugin `fabrica`) e `docs/processo.md`. ADRs: 0002, 0008, 0010, 0015, 0016, 0017, 0020. **ADR novo: nenhum; o 0015 ganha uma emenda curta se a pergunta 10 for aprovada como recomendada** (D2). O que foi conferido no código e as premissas: [notas/arquiteto.md](notas/arquiteto.md).

| | |
|---|---|
| **Status** | Aprovado |
| **Data** | 29/12/2026 |
| **Issue** | #316 |

Os comportamentos estão nos cenários; aqui fica o **como**, já seguindo a recomendação de cada pergunta da spec §4.

Em uma frase: a anonimização troca o cadastro do contato pelo rótulo, corta o acesso e apaga a conta sem outro uso numa transação só; as mensagens não são regravadas, e quem lê o nome de um autor passa a descobrir, pelos convites aceitos, se naquele instante a conta agia como um contato anonimizado. **Duas colunas e um índice novos, sem tabela, pacote nem variável de ambiente.**

## 1. Decisões

Conferência contra os ADRs aceitos: só a D2 toca o texto de um, o 0015, e a emenda depende da pergunta 10. 0002: o portal continua com DTOs próprios, e o único `IgnoreQueryFilters` novo é o da D4, na Infrastructure. 0008: a trilha não é alterada. 0015: a guarda recusa o pedido da equipe na empresa só leitura. 0020: o corte é o da sessão conferida a cada requisição. Só as opções não recomendadas das perguntas 7 (c) e 9 (a) pediriam emenda.

### 1.1 Pedem a escolha do Daniel

**Decididas no chat em 29/12/2026 ("Aceitar as 13"): D1 (a), D2 (a) e a emenda ao ADR 0015.**

Além das 11 perguntas da spec §4, que não se repetem aqui.

1. **D1 — Como o que ele fez pela conta passa a mostrar o rótulo** (F22-12 a F22-15, F22-18, F22-28, F22-37, F22-51, F22-81, F22-82). Mensagens, arquivos, feed e trilha guardam o Id da **conta**, não o do contato.
   - (a) **Recomendado.** Resolver na leitura, sem regravar nada. Para a conta U no instante t, vale o último convite aceito por ela na empresa até t (`convites_portal` ou `convites_equipe`); se for de um contato anonimizado, sai a referência desse contato (Id do contato e rótulo), nunca a da conta. Porque: acerta o período também com acesso revogado antes e com dois contatos na mesma conta, vale para a trilha sem alterá-la, e a mensagem que entra no mesmo instante já sai com o rótulo, sem travar o portal nem o e-mail.
   - (b) Regravar o autor das linhas na anonimização. O vínculo some das mensagens, mas é irreversível se errar o período, exige travar portal, e-mail e triagem, e não resolve a trilha (ADR 0008) nem o que está na outbox.
   - (c) Coluna `contato_id` em cada tabela com autor. Leitura direta, mas são várias tabelas, um preenchimento do passado pela mesma regra da (a), e a trilha continua de fora.
   - **O que se aceita com a (a):**
     - quando a conta fica (uso em outra empresa), o **banco** ainda liga, só por Id, o contato anonimizado à conta. Nenhuma tela, resposta ou exportação da empresa faz essa ligação: quem agiu, o item da trilha e os filtros por Id também passam pela regra (§1.3);
     - quem guardou uma exportação ou uma tela de antes da anonimização continua com o que copiou;
     - os convites aceitos deixam de poder ser expurgados (hoje não são);
     - depois da primeira anonimização, voltar a API para uma versão anterior ao F22a faria as mensagens da conta que ficou mostrarem o nome de novo. O cadastro continua com o rótulo. Problema em produção se corrige para a frente.
2. **D2 — Como se refaz depois de restaurar um backup** (F22-66 a F22-74; pergunta 10). A trilha volta no tempo com o banco, então não serve de fonte. Em todas as opções a fonte é o log da API: cada anonimização escreve ali uma linha com empresa, cliente, contato, quem fez, número do rótulo e instante, sem dado pessoal.
   - (a) **Recomendado.** Um comando de manutenção na própria imagem da API, `refazer-anonimizacoes`, que lê as linhas da entrada padrão. Quem opera o roda na própria máquina, com a connection string do banco restaurado, antes de a API apontar para ele. Porque: usa o mesmo código da ação e os mesmos testes, sem rota nem token novo.
     - *Risco:* só o roda quem tem a senha do banco, e essa pessoa já pode mudar qualquer coisa nele. O comando não dá poder novo a ninguém. Sobra o risco de esquecer o passo, que o guia cobre.
   - (b) Rota interna com o `X-Job-Token`: evita rodar algo na máquina.
     - *Risco:* o token que hoje só dispara tarefas de rotina passaria a apagar, sem volta, contatos e contas de qualquer empresa e a escrever na trilha em nome de outra pessoa. Se vazar, o estrago é definitivo, e a rota ficaria exposta o ano inteiro para um uso raro.
   - (c) SQL no guia: sem código novo.
     - *Risco:* repete à mão, num dia de incidente, a regra que decide se uma conta é apagada. Um erro apaga a conta errada ou deixa os dados de volta, e nenhum teste o pega.
   - **Emenda ao ADR 0015, a aprovar com a pergunta 10.** Refazer também na empresa só leitura (F22-73) não está previsto: o item 2 diz que "só a mudança de situação, feita pelo sistema ou pela área da Nebrys, passa, num escopo marcado para isso", e o item 3 só trata de gravação fora do change tracker. Texto proposto para o item 2: *"Passa também, em outro escopo marcado, a reposição de anonimizações depois de restaurar um backup (F22): só `Cliente` (com o contato), `ConvitePortal`, `AcessoPortal` e `Vinculo`, só pelo comando de manutenção."* Sem a emenda, vale a opção (b) da pergunta 10, e o comando informa essas empresas como não refeitas.
   - **Depende de o log durar mais que os 14 dias do backup.** O padrão do Cloud Logging é 30 dias, mas a retenção do projeto não está documentada nem foi conferida: conferi-la no console é condição de aceite do F22c.

### 1.2 Técnicas (valem pela recomendação se o G2 não disser outra coisa)

Aqui a (a) é sempre a recomendada.

3. **D3 — O que fica gravado no contato, e o número** (F22-01 a F22-05, F22-07, F22-47).
   - (a) **Recomendado.** `nome` = "Contato removido N"; `email` = texto vazio; `telefone`, `cargo` e `usuario_id` nulos; `ativo` = falso; colunas novas, anuláveis, `anonimizado_em` (`timestamptz`) e `numero_anonimizacao` (`integer`). N = **maior** número do cliente + 1, e não a contagem: depois de uma restauração pode faltar um número no meio (F22-74), e a contagem repetiria um já usado. Um índice único parcial (`cliente_id`, `numero_anonimizacao`, onde não é nulo) garante isso na corrida. Porque: toda leitura que já usa o contato mostra o rótulo sem mudar, inclusive na versão anterior da API. O e-mail vazio nunca casa com um remetente e fica fora do índice de e-mails, que só tem ativos.
   - (b) Calcular o rótulo na leitura, só com a coluna de número: todas as leituras de contato mudariam.
   - (c) `email` anulável: a versão anterior, no ar durante o deploy, quebraria ao ler.
4. **D4 — Conta sem outro uso** (F22-23 a F22-29; pergunta 4).
   - (a) **Recomendado.** Candidatas: a conta ligada ao contato e as que aceitaram convite dele. Cada uma é travada com `TravaDaConta`, em ordem de Id e antes de gravar, e só depois da trava se decide. **Fica** se houver qualquer um destes, em qualquer empresa:
     - vínculo que não seja o deste contato;
     - convite de equipe aceito, ou convite do portal aceito por outro contato **ainda não anonimizado**;
     - outro contato ligado a ela;
     - empresa criada por ela, sessão ou refresh em outra empresa, aceite de textos legais;
     - registro dela na trilha de outra empresa (quem foi indicado para a demonstração e já saiu não deixa outro sinal);
     - e-mail na lista de operadores (ADR 0014).

     **Contato já anonimizado não segura a conta** (decidido pelo Daniel no chat em 30/12: "Apagar a conta"; F22-83), nem o que sobrou só por causa dele na empresa dele: sessão, refresh e trilha. Sem isso, dois contatos da mesma pessoa, os dois anonimizados, guardariam o nome e o e-mail para sempre. **Menos na empresa de demonstração**, em que a sessão, o refresh e a trilha seguram sempre: a indicação retirada só aparece neles, e ignorá-los poderia apagar a conta de quem teve esse papel.

     Senão, é apagada com sessões, refresh, tokens, trocas de e-mail, códigos e segundo fator, no mesmo `SaveChanges`. O aceite de convite já trava e relê a conta: ou ele termina antes e a conta fica, ou não a encontra e é recusado (F22-29). As condições vão numa consulta só, sem parar na primeira, e resposta, trilha e log não dizem o resultado (F22-28).
   - (b) Marcar a conta e apagar num job: a pessoa ainda entraria até lá, e haveria um estado a mais.
   - Registro que ainda aponte para a conta apagada mostra o rótulo, pela D1; fora do período de contato, "Usuário removido", como já faz a auditoria.
5. **D5 — Concorrência** (F22-44 a F22-49).
   - (a) **Recomendado.** Duas versões, nenhuma trava nova. A anonimização sempre confere e muda a versão do **cliente**, mesmo sem `If-Match`: duas ao mesmo tempo, no mesmo cliente, dão `409` a uma. E `contatos` ganha a sua (`xmin`, sem coluna física): edição, reativação ou aceite que leu o contato antes não o regrava e recebe `409`. Provado num Postgres descartável: a segunda gravação do mesmo contato falha, e a de outro contato do mesmo cliente passa.
   - (b) Travar a linha do cliente em todos os caminhos que tocam contato: mais espera, e um caminho novo pode esquecer.
   - (c) Exigir `If-Match` na edição e na reativação: quebra quem usa a rota sem ele.
   - **Muda o que existe hoje, desde o F22a:** duas gravações simultâneas no mesmo contato dão `409 conflito-versao` à segunda, também sem `If-Match`. Vale para editar, inativar, reativar, revogar o acesso e aceitar o convite do portal, e para **inativar o cliente**, que revoga o acesso de todos os contatos com conta (`RevogarTodosAsync`) e por isso grava cada um deles. Antes, sem `If-Match`, as duas passavam. Nada fica pela metade: a transação volta inteira.
     - Ficha: editar, inativar (contato ou cliente) e revogar mostram o erro na janela, e reativar, num aviso ("O recurso foi alterado por outra requisição. Recarregue e tente de novo."). A tela já trata esse `409`; nada muda nela.
     - Aceite do convite: o formulário mostra a mesma mensagem e continua aberto. Se a disputa foi com uma edição, enviar de novo funciona, porque a API relê o contato. Se foi com a anonimização, a nova tentativa mostra "Este convite não vale mais".
     - Importação e conversão da triagem não são afetadas: só incluem contato novo ou apontam para um existente, sem alterá-lo.
   - Mensagem, e-mail ou conversão em andamento não disputam nada: entram com o rótulo (D1). Link ou convite criado no mesmo instante não abre, porque o contato está inativo. A importação (F21) só inclui contatos.
6. **D6 — Aviso do sino** (F22-17, F22-79, F22-80; pergunta 7). Só o "Entrega lida… por {nome}" copia nome de contato.
   - (a) **Recomendado.** Nas chaves `entrega-lida:{entregaId}`, a leitura do sino **ignora o título gravado** e monta outro com o que a entrega aponta: número da solicitação, nome do arquivo e nome atual de quem leu primeiro. Não distingue título novo de antigo nem corta texto, então um arquivo com ", por " sai inteiro e o nome aparece uma vez só. Se a entrega não existir mais, sai "Entrega lida", nunca o título gravado. Porque: vale igual para o aviso anterior ao marco, o criado durante o deploy e o novo.
   - (b) Trocar o texto na anonimização: um aviso criado no mesmo instante escaparia.
   - (c) Cortar o nome do título antigo na leitura: com ", por " no arquivo, não há corte seguro.
   - Título gravado daqui em diante: "Entrega lida em #N: {arquivo}", sem o nome. A migration regrava os antigos do mesmo modo, montando-os das tabelas, sem recortar o texto.
7. **D7 — API** (F22-07, F22-08, F22-40 a F22-45, F22-56 a F22-59).
   - (a) **Recomendado.** Uma rota de ação, como a reativação, e a prévia no mesmo caminho, ambas com `cliente.gerenciar`:

     | Rota | Resposta |
     |---|---|
     | `POST /api/v1/clientes/{id}/contatos/{contatoId}/anonimizacao`, sem corpo, `If-Match` opcional (a tela sempre manda) | `200` com `ContatoDto` |
     | `GET` no mesmo caminho | `200 { solicitacoesEmAberto, itensNaTriagem, outrosCadastros: [{ cliente: { id, nome }, ativo }] }` |

     `ContatoDto` ganha `anonimizadoEm`; no anonimizado, `email` vem vazio, `temConta` falso e `acessoPortal` nulo. Nenhum `type` de erro novo:

     | Caso | Resposta |
     |---|---|
     | sem permissão, ou contato do portal | `403 sem-permissao` |
     | de outra empresa, de outro cliente ou inexistente | `404 nao-encontrado` |
     | `If-Match` malformado | `400 validacao` |
     | versão velha | `409 conflito-versao` |
     | empresa só leitura | `422 empresa-somente-leitura` (a prévia funciona) |
     | `POST` em contato já anonimizado | `200` com o contato como está, sem gravar nem registrar |
     | prévia, edição, reativação ou convite de anonimizado | `422 transicao-invalida` |
     | link ou solicitação com ele | `400` em `contatoId`, como hoje no inativo |

   - (b) `DELETE …/contatos/{id}?anonimizar=true`: o `DELETE` já é inativar, e um parâmetro esquecido trocaria uma ação reversível por uma sem volta.
   - `itensNaTriagem` vai a quem tem `cliente.gerenciar`; o caminho para a triagem, só a quem tem `solicitacao.criar`. `outrosCadastros` lê só a empresa, pelos filtros globais, e deixa de fora os já anonimizados.
8. **D8 — Tela** (F22-53 a F22-63; pergunta 2).
   - (a) **Recomendado.** Janela própria, `JanelaAnonimizarContato`, sobre `Janela`, `CampoTexto`, `Alerta` e `Botao`, porque precisa de campo e de carga. Abre com o texto fixo e busca a prévia; o botão só libera com o nome digitado e a prévia carregada. Se a prévia falhar, a janela mostra o erro e "Tentar de novo".
   - (b) Estender a `Confirmacao`, usada por todas as outras ações: ganharia campo, carga e validação que só esta usa.

### 1.3 Decisões de implementação (sem portão)

**Domínio e leitura**
- `Cliente.AnonimizarContato(contatoId, em, numero?)` usa o maior número + 1 quando não recebe um e devolve falso se já estava anonimizado; vale em cliente inativo. `AtualizarContato`, `ReativarContato` e a ligação à conta recusam o anonimizado com `TransicaoInvalidaException`.
- A regra da D1 mora só em `Nomes`. `DeAutoresAsync` passa a receber Id, instante e papel: cliente (só convites do portal), equipe (não consulta) ou desconhecido (trilha e feed). O feed usa "desconhecido" porque a mudança de status feita pelo contato é gravada como se fosse da equipe.
- Passam a usá-la: conversa da equipe, conversa do portal, arquivos da ficha, feed, auditoria e o CSV dela. As demais leituras de nome são só de equipe ou já partem do contato.
- Custo: uma consulta pequena a mais por página que tenha autor cliente ou de papel desconhecido; usa o índice de `convites_portal` por empresa. O F22a mede com o volume dos testes de desempenho e cria índice por `usuario_id` se precisar.
- **Auditoria** (F22-51, F22-81): a regra vale para quem agiu e para o alvo do tipo `usuario`. No período do contato anonimizado, o alvo sai como `contato`, com o Id dele, na lista, nos Detalhes e no CSV. A trilha gravada não muda.
- **Filtros** (F22-82): sem esta regra, filtrar pelo Id da conta traria registros já com o rótulo e revelaria a ligação.
  - Auditoria, `usuarioId` e `alvoId`: comparam com o que é mostrado. O Id da conta não traz os registros do período; o do contato traz.
  - Feed, `GET /atividades?pessoaId=`: continua só para autor da equipe e deixa de fora o período do contato. Hoje traz a mudança de status feita pelo contato, porque ela é gravada como da equipe.
- Os `dados` da trilha não levam Id de conta de contato: conferidos, só `contatoId`, `clienteId`, `interacaoId` e Ids da equipe.

**Comando**
- Ordem: permissão, `404`, já anonimizado, versão, trava das contas, `RevogacaoAcessoPortal`, domínio, contas, trilha, `SalvarAsync`. O log sai depois do commit.
- As contas saem por remoção rastreada, não por `ExecuteDelete`, que conflitaria com as sessões que a revogação já carregou. A lista de tabelas da conta passa a ser uma só, usada também pelo `ApagadorDeEmpresa`, com teste que falha se surgir tabela da conta fora dela.
- `EmpresaDeDemonstracao.IndicarAsync` cria vínculo sem travar a conta; passa a tomar a `TravaDaConta`.
- Trilha: ação `contato.anonimizacao`, alvo o contato, dados `{ clienteId }`, frase "anonimizou um contato". A revogação do acesso não gera registro à parte.
- **Linha de log** (F22b, F22-67): `Information`, com `EventId` próprio e os seis campos da D2, só quando algo mudou. O F22b já a escreve, para nenhuma anonimização ficar sem ela. A cláusula do F22-67 "dura mais que o backup mais antigo" não tem teste automático: é **aceite manual do F22c**, conferindo a retenção no console, com o valor registrado no guia e nas notas.

**Refazer** (F22c)
- **Duas camadas.** O caso de uso da rota confere permissão, `404` e versão, e chama um núcleo sem permissão, que recebe autor, instante e número. O comando chama só o núcleo. Assim não finge ser um usuário com `cliente.gerenciar`: abre um escopo por linha com `ContextoTenant.DefinirEquipe(empresa)`, sem usuário nem permissões, como o `ExecutorPorTenant`.
- **Trilha:** criada com o autor e o instante da linha do log e sem IP, em vez de vir do contexto e do relógio.
- **Só leitura:** o comando marca o escopo do `AcorduDbContext`, como `PermitirMudancaDeSituacao` já faz; a guarda deixa passar só os quatro tipos da emenda. A rota nunca marca. Um teste confere que só o comando chama a marca.
- **Entrada e saída:** uma linha por anonimização. Cada uma tem a própria transação e uma falha não para as outras. Saída por Id: refeita, já estava, não existe ou falhou, com o total. Código de saída diferente de zero se alguma falhou; "não existe" não é falha.
- **Número já usado:** só acontece se alguém anonimizar no banco restaurado antes do comando. O contato é anonimizado com o próximo número, e a saída avisa: apagar os dados vem antes do rótulo.
- **Onde entra:** `Program.cs` olha o argumento **antes** de montar a API. O comando não chama `AddAcorduApi`, que exige as chaves do JWT, do HMAC e do segundo fator: monta só `AddInfrastructure`, o núcleo com o que ele usa da Application e a lista de operadores. Não abre porta nem inicia serviço de fundo. Um teste o roda só com as duas variáveis abaixo.
- **Variáveis:** `ConnectionStrings__Acordu` e `Operacao__Operadores`. Sem uma delas, ou com a lista vazia, termina com erro antes de tocar no banco, porque a D4 usa a lista para não apagar a conta de um operador que também é contato. Lista vazia só com a opção explícita `--sem-operadores`.

**Tela**
- "Anonimizar" fica ao lado de Editar e Inativar nos ativos, e de Reativar nos inativos; aparece também em cliente inativo. Usa a propriedade `grava`, que já a desabilita em só leitura.
- Textos, a revisar no PR:
  - Título: "Anonimizar {nome}?". Botão: "Anonimizar contato".
  - "Não tem volta. O nome, o e-mail, o telefone e o cargo são apagados, e o histórico passa a mostrar "Contato removido" e um número."
  - "O acesso ao portal e os links param de funcionar. A conta dele no portal também é apagada, se não tiver outro uso."
  - "Continuam guardados: o que está escrito nas mensagens, os anexos e os dados do cliente. O registro de auditoria, com o IP, fica por até 12 meses, e as cópias de segurança, por até 14 dias."
  - Conforme a prévia: solicitações em aberto, itens na triagem e outros cadastros com o mesmo e-mail.
- Comparação do nome: sem maiúsculas, acentos nem espaços nas pontas.
- `409`: a janela mantém o erro, recarrega o cliente e deixa tentar de novo.
- Sucesso: a janela fecha, a lista de inativos abre, o foco vai ao título "Contatos" (o botão de origem sumiu) e o aviso diz "Contato anonimizado.", sem o nome.

**Política de privacidade**
- Versão 3, mudando juntos `privacidade.md`, `versoes.ts` (com a impressão), `TextosLegais.VersaoPrivacidade`, o `enum` do OpenAPI e os testes. Contato do portal não recebe "ciente". Se os textos forem publicados antes do F22d, a versão nova pede "ciente" à equipe.

**Migration** (F22a)
- Duas colunas anuláveis, índice parcial e o ajuste dos títulos do sino, em `ScriptsDeDados`. Aditiva; a versão anterior ignora as colunas. O EF escreve um `AddColumn` de `xmin`, que o Npgsql não executa, como nas outras tabelas.

### 1.4 Riscos

- **R1 — Leitura nova que esqueça a regra da D1.** Uma tela futura que busque o nome direto na conta mostraria o nome antigo. Vira convenção (§2), e o F22a tem um teste que percorre as rotas com autor e procura o nome da conta.
- **R2 — Aviso do sino criado pela versão anterior durante o deploy.** O título gravado leva o nome e fica no banco até sair em 90 dias. Nenhuma tela o mostra (D6).
- **R3 — Queda entre o commit e o log.** Aquela anonimização não apareceria na busca do guia. O guia manda conferir também a trilha do banco antigo, se ele ainda abrir. Escrever antes do commit seria pior: refazer apagaria um contato cuja anonimização falhou.
- **R4 — Tempo de resposta.** Apagar a conta custa alguns comandos a mais no mesmo lote. A diferença é pequena e só a vê quem já tem `cliente.gerenciar`; aceito.
- **R5 — F22b em produção sem o F22c.** Uma anonimização chamada direto na API deixaria a conta do portal, e repeti-la não faz nada (F22-07). Saída: **não fazer deploy da `main` entre o merge do F22b e o do F22c**. O deploy é manual, então basta não dispará-lo; o orquestrador anota a trava no `docs/estado.md` e na descrição do F22b, e o F22c a retira. Correção urgente nesse intervalo: reverter o F22b antes do deploy (ele não tem migration). Fazer o F22c procurar contas que sobraram seria código para um caso que a ordem evita.
- **R6 — Demonstração já semeada em produção.** O contato dela está ligado à conta sem convite aceito, então a regra da D1 não a encontra. Efeito nas conversas: nenhum. A conta fictícia não tem senha, ninguém entra com ela, e os dados semeados não têm mensagem do contato pela conta. Anonimizá-lo corta o acesso e apaga a conta fictícia, achada pela ligação direta (D4). "Restaurar" a demonstração recria tudo. Não há correção de dados a fazer, e a semeadura não muda.

## 2. Impacto nos documentos

- **ERS:** RF-CLI-12 e RNF-PRIV-04 já estão neste PR.
- **ADR:** nenhum novo. O 0015 recebe a emenda da D2 no item 2, com nota no cabeçalho (F22c), se a pergunta 10 for aprovada como recomendada. A regra que outros marcos seguirão é de código e vira **convenção §1, "Nome de autor"** (F22a): nome de quem agiu sai só de `Nomes`, com papel e instante, também para o Id e para filtros; convite aceito não se expurga nem se altera; caminho novo que ligue conta a contato grava o convite aceito.
- **Convenções §1**, "Guarda de só leitura": o segundo escopo marcado (F22c). "Trava da conta" (F22c): a anonimização e a indicação da demonstração entram na lista, e a lista de tabelas da conta é única.
- **Modelo de domínio:** §3.3 e §4.1, `AnonimizarContato`, `AnonimizadoEm`, o número e as recusas (F22a); §4.10.1, a conta apagada (F22c).
- **Contrato da API:** §4.2, o `409 conflito-versao` na disputa pelo mesmo contato, mesmo sem `If-Match`, em editar, inativar, reativar e revogar o acesso; §4.1, o mesmo em inativar o cliente; §2, no aceite do convite do portal (F22a, que cria a versão); §4.2, `POST` e a frase "A conta global dele continua existindo", que passa a valer só para revogar e inativar (F22b, F22c), e a prévia (F22d); §11a, a ação nova (F22b), e quem, alvo e filtros no período anonimizado (F22a); §11f, o mesmo no `pessoaId` do feed (F22a). O Id do autor anonimizado passa a ser o do contato (F22a). **OpenAPI:** `interno.json` em F22a, F22b e F22d (rotas, `anonimizadoEm`, versão da política); `portal.json` e `operacao.json`, nenhum.
- **Read side:** §8c e §8e e a parte do sino, resolução do autor e título montado na leitura; §9, índice novo (F22a); consulta da prévia (F22d).
- **Segurança:** §3.1, rotas (F22b, F22d); §6, a frase de LGPD, que hoje promete a anonimização, e a leitura de entrega (F22a, F22b); §4, conta apagada e trava (F22c); §8, a ação, a linha de log (F22b) e o comando de refazer, com quem pode rodá-lo (F22c).
- **Deploy e CI:** §8, retenção do log contra a do backup, e a proibição de voltar para antes do F22a depois da primeira anonimização (F22c).
- **Setup de infra**, "Restore" (F22c). Hoje o passo a passo só restaura num Postgres local, para conferir o backup; não há restauração de produção escrita. O F22c acrescenta essa parte, toda manual, e a experimenta uma vez num banco de teste:
  1. Cortar o acesso ao banco antigo. **Proposta, a experimentar no F22c:** no SQL Editor do Neon, como `acordu_migrator`, `REVOKE ALL ON ALL TABLES IN SCHEMA public FROM acordu_app`. O Postgres confere a permissão a cada comando, então deve valer também para as conexões já abertas da API e do pooler. Trocar a senha não basta: só barra conexão nova. Conferir que uma leitura e uma gravação pela API falham antes de seguir. Se não se sustentar, o F22c escolhe outro corte. Banco antigo fora do ar: nada a cortar.
  2. Restaurar o dump num banco **novo** do Neon, que a API ainda não conhece, com as permissões da Parte B.
  3. Aplicar as migrations nele. A cópia pode ser anterior ao F22a, e o comando precisa das colunas.
  4. Buscar no log, com `gcloud logging read`, as anonimizações desde a hora da cópia.
  5. Rodar o comando; repetir se algo falhou. A imagem sai de um build local do mesmo commit que será publicado, sem login no Artifact Registry. As duas variáveis vêm do ambiente, para a senha não ficar no comando: a connection string do banco novo e os **e-mails reais** dos operadores (o secret do GitHub não pode ser lido de volta). O `-i` é o que entrega o arquivo à entrada padrão.
     ```
     docker build --platform linux/amd64 -f docker/api.Dockerfile -t acordu-api .
     docker run --rm -i -e ConnectionStrings__Acordu -e Operacao__Operadores \
       acordu-api refazer-anonimizacoes < anonimizacoes.txt
     ```
  6. Reabrir: pôr as connection strings do banco novo nos secrets `API_CONNECTION_STRING` e `NEON_MIGRATOR` (deploy e backup usam o segundo) e fazer o deploy.
- **Estrutura do repositório:** só o que for pasta nova; a previsão é nenhuma.
- **Fluxo BPMN:** nenhum; nenhum passo, papel ou status muda.
- **Política de privacidade, ajuda de Clientes e Novidades (equipe):** F22d. O guia do portal não muda.
- **CLAUDE.md:** nenhum.
- **README, `docs/specs/README.md` e `docs/estado.md`:** no começo (orquestrador) e no F22d.

## 3. Divisão em PRs

Cada PR contra a `main`, sem empilhar, com testes e CI verde, nesta ordem, um depois do merge do anterior. Até o F22d nenhuma tela chama a rota. A `main` pode ir para produção em qualquer ponto, **menos entre o merge do F22b e o do F22c** (R5).

| PR | Entrega | Depende de | Cenários |
|---|---|---|---|
| F22a | Histórico com o rótulo: domínio, migration, versão de `contatos` (com teste do `409` nas rotas de hoje), `Nomes` com papel e instante, auditoria, filtros da auditoria e do feed, sino | — | F22-10, F22-11, F22-12, F22-13, F22-14, F22-15, F22-16, F22-17, F22-18, F22-19, F22-51, F22-79, F22-80, F22-81, F22-82 |
| F22b | A ação na API: comando, rota, corte do acesso, trilha, linha de log e concorrência | F22a | F22-01, F22-02, F22-03, F22-04, F22-05, F22-06, F22-07, F22-08, F22-09, F22-20, F22-21, F22-22, F22-30, F22-31, F22-32, F22-33, F22-34, F22-35, F22-36, F22-37, F22-38, F22-39, F22-40, F22-41, F22-42, F22-43, F22-44, F22-45, F22-46, F22-47, F22-48, F22-49, F22-50, F22-52, F22-67 |
| F22c | Conta sem outro uso; comando de refazer, emenda do ADR 0015, guia de restauração e aceite manual da retenção do log (F22-67); libera o deploy (R5) | F22b | F22-23, F22-24, F22-25, F22-26, F22-27, F22-28, F22-29, F22-66, F22-68, F22-69, F22-70, F22-71, F22-72, F22-73, F22-74, F22-83 |
| F22d | Prévia, tela, política versão 3, ajuda e Novidades; spec `Concluída`, `aoConcluirMarco`, `Closes #316` | F22c | F22-53, F22-54, F22-55, F22-56, F22-57, F22-58, F22-59, F22-60, F22-61, F22-62, F22-63, F22-64, F22-65, F22-75, F22-76, F22-77, F22-78 |

Conferência: 83 cenários, cada um em exatamente um PR (15, 35, 16 e 17).

- **F22a sem a rota:** os testes anonimizam pelo domínio e conferem as leituras. O F22b repete os principais pela rota.
- **F22b é o maior em cenários, não em código:** boa parte confirma o que o contato inativo já garante (F22-21, F22-22, F22-31 a F22-36, F22-38, F22-39).
- **F22c não se divide:** refazer precisa da conta apagada (F22-69), e as duas partes sem volta saem juntas da trava de deploy do R5. Vai em commits separados, conta e depois comando.
- **F22-09 e F22-43** citam a conta: contam no F22b, e o F22c os repete com a conta incluída.
- **F22-46 a F22-49:** testes de integração com duas conexões, gravando entre a leitura e o `SalvarAsync`.

## 4. Registro

Uma linha por PR: o que entrou e as decisões não óbvias que surgiram na implementação.

- 29/12 — rascunho; ajustado às devoluções 1 e 2 (F22-67 a F22-81, comando de manutenção no lugar da rota) e às ressalvas da aprovação (F22-72 reescrito, F22-82).
- 30/12 — **F22a** (PR #412): domínio, migration, `Nomes` com papel e instante, filtros e sino. Não óbvio: feed e trilha usam sempre o papel desconhecido, porque a aprovação do contato é gravada como da equipe e a conversão de e-mail pela equipe, como do cliente; a mensagem do cliente olha só os convites do portal; sem índice por `usuario_id` (pior p95 de 42 ms com 50 mil registros); o título do sino é gravado sem o nome, e três testes do F17 passaram a ler o sino pela API ou o título novo.
- 30/12 — **F22b** (PR #413): caso de uso, rota, corte do acesso, trilha e linha de log (EventId 700). Não óbvio: a versão do cliente não basta na corrida, porque o banco acusa o índice do número antes, então a violação também vira `409`; `ControleVersao.Esperar` deixava passar `If-Match` velho quando só uma filha mudava, e a ficha do cliente passou a reler no `409`; já anonimizado responde `200` também em só leitura; a trava é só da conta ligada (as outras candidatas da D4 ficam para o F22c).
- 30/12 — **F22c** (PR #414): conta sem outro uso apagada, comando `refazer-anonimizacoes`, emenda do ADR 0015 e guia de restauração em produção. Não óbvio: contato já anonimizado não segura a conta (F22-83, decidido no chat), menos na demonstração; o login sem segundo fator e o link de senha também travam e releem a conta; em produção o log não traz mais os comandos SQL do EF, que diriam se a conta foi apagada; o comando só aceita a linha inteira do log, e a de número já usado fica para o fim; o corte do banco antigo por `REVOKE` foi experimentado num Postgres 17 local, e o do Neon não; retenção do log de 30 dias conferida no console em 30/12 (F22-67).
- 31/12 — **F22d** (PR #415): prévia, janela e lista, política de privacidade versão 3, ajuda e Novidades. Não óbvio: a confirmação só libera com o nome certo e a prévia na tela, e não sem ela; a janela mostra também o e-mail e o cargo, porque digitar o nome não separa dois contatos homônimos; sem resposta do servidor, ela diz que não dá para saber se valeu e repetir é seguro; depois de anonimizar, o que ficou guardado de telas fechadas sai do navegador; a contagem da triagem aparece a quem tem `cliente.gerenciar`, e o link só a quem tem `solicitacao.criar`; resolvida não conta como em aberto.
- 31/12 — conferido no deploy de 31/12 (`3fbe8fa`, execução 53004071320): migration `AnonimizacaoDeContato` aplicada e health verde nos passos do workflow; pela borda, de fora, health `200`, a rota da anonimização com `401` sem login, a página de entrar e os cabeçalhos do SPA. `/privacidade` responde "Página não encontrada": os textos legais seguem sem publicar (#194), e a versão 3 não pede "ciente" a ninguém. Faltam à mão: uma anonimização numa empresa de teste com a linha no Cloud Logging, a tela com leitor de tela, no Firefox e no Safari, e o guia de restauração no Neon.

# F23b — premissas e o que o testador e os próximos PRs precisam saber

## Premissas

- **Recusa × não se sabe (D6).** Só `EmailRecusadoException` revoga o link novo. No Resend, é o 4xx, inclusive o 429; o 408, o 409, o 5xx, a queda de conexão e o tempo esgotado são "não se sabe", e nenhum link muda.
- **Tempo esgotado.** O prazo do `HttpClient` saía como cancelamento, que a outbox não conta como falha: a mensagem voltaria sem limite de tentativas, cada uma com mais um link que abre. O adaptador agora o traduz em `TimeoutException`. Vale para todo e-mail.
- **Várias falhas sem resposta** deixam mais de um link abrindo, até um aviso sair e substituir todos. É a D6.
- **Revogar pelo Id de um link já revogado** não muda os outros, como o design manda. A trilha registra a ação, como antes, com `revogados` vazio.
- **Leitura dos links do par** (`LinksNaoRevogadosAsync(solicitacaoId, contatoId)`) agora é sempre a do banco: descarta a instância já rastreada, senão o EF devolveria a de antes da trava.
- **Inativar e anonimizar não pegam a trava**, como no F23a, e isso tem dois efeitos:
  - na **emissão**: se a inativação leu os links antes de o aviso gravar o novo, esse fica sem revogar. Não abre com o contato inativo, mas volta a abrir se ele for reativado, até vencer;
  - na **substituição**: se a inativação grava no meio, a substituição relê e tenta de novo; se é a substituição que grava antes, a inativação recebe `409`, como já podia acontecer. Nenhum link fica sem revogar por isso.
- **Falha do acerto no banco** (devolução 1): um erro de SQL na trava ou na leitura deixava a transação abortada no escopo da mensagem. A segunda tentativa e os manipuladores seguintes falhavam, e o e-mail saía de novo. Agora cada falha é desfeita por `IAcessosDoPortal.DesfazerAsync`. Preferi isso a um escopo próprio porque não abre outra conexão por aviso nem repete na Application a montagem do tenant, e só esquece os links do par: o que mais estiver pendente no contexto fica.

## Para o testador

- `Apoio/EnvioControlado`: outra Api em que cada envio para até o teste soltar (`parar: true`) ou lança `Erro`. O que sai vai para a `CaixaDeEmails`.
- `LinkSubstituidoFalhaNoBancoTests`: o comando do acerto falha no próprio Postgres (erro na trava, na leitura ou na gravação, ou conexão derrubada), uma ou duas vezes.
- O relógio dos testes é parado: dois links emitidos nele diferem em 1 microssegundo.
- Para reenviar um aviso que falhou, sem esperar o horário: `ProcessadorOutbox.ProcessarAsync([id])`.
- Falta o lembrete do F23-114: a rotina só existe no F23f. Ela usa o mesmo caminho.

## Para o F23c e o F23f

- O e-mail ao contato novo (F23c), se passar pelo `AvisarAsync` do `AvisosAoContato`, já emite e substitui.
- O lembrete (F23f) usa `LinksDoContato`: `EmitirAsync` com a trava presa, sem gravar; depois do envio, `SubstituirAnterioresAsync` ou `DescartarAsync`, que travam, gravam e nunca lançam. O caso "chave já usada com outro conteúdo" pede um corte por `primeira_tentativa_em`, que ainda não existe ali.
- Chame `SubstituirAnterioresAsync` e `DescartarAsync` sem transação aberta: numa falha, `DesfazerAsync` encerra a transação atual, com o que o chamador tivesse gravado nela.

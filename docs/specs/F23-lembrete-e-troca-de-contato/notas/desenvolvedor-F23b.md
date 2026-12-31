# F23b — premissas e o que o testador e os próximos PRs precisam saber

## Premissas

- **Recusa × não se sabe (D6).** Só `EmailRecusadoException` revoga o link novo. No Resend, é o 4xx, inclusive o 429; o 408, o 409, o 5xx, a queda de conexão e o tempo esgotado são "não se sabe", e nenhum link muda.
- **Tempo esgotado.** O prazo do `HttpClient` saía como cancelamento, que a outbox não conta como falha: a mensagem voltaria sem limite de tentativas, cada uma com mais um link que abre. O adaptador agora o traduz em `TimeoutException`. Vale para todo e-mail.
- **Várias falhas sem resposta** deixam mais de um link abrindo, até um aviso sair e substituir todos. É a D6.
- **Revogar pelo Id de um link já revogado** não muda os outros, como o design manda. A trilha registra a ação, como antes, com `revogados` vazio.
- **Leitura dos links do par** (`LinksNaoRevogadosAsync(solicitacaoId, contatoId)`) agora é sempre a do banco: descarta a instância já rastreada, senão o EF devolveria a de antes da trava.
- **Inativar e anonimizar não pegam a trava**, como no F23a. Se gravam no meio da substituição, ela relê e tenta de novo; se for a substituição que grava antes, a inativação recebe `409`, como já podia acontecer. O link que um aviso emite nesse instante fica sem revogar, mas não abre com o contato inativo; se o contato for reativado, volta a abrir até vencer.

## Para o testador

- `Apoio/EnvioControlado`: outra Api em que cada envio para até o teste soltar (`parar: true`) ou lança `Erro`. O que sai vai para a `CaixaDeEmails`.
- O relógio dos testes é parado: dois links emitidos nele diferem em 1 microssegundo.
- Para reenviar um aviso que falhou, sem esperar o horário: `ProcessadorOutbox.ProcessarAsync([id])`.
- Falta o lembrete do F23-114: a rotina só existe no F23f. Ela usa o mesmo caminho.

## Para o F23c e o F23f

- O e-mail ao contato novo (F23c), se passar pelo `AvisarAsync` do `AvisosAoContato`, já emite e substitui.
- O lembrete (F23f) usa `LinksDoContato`: `EmitirAsync` com a trava presa, sem gravar; depois do envio, `SubstituirAnterioresAsync` ou `DescartarAsync`, que travam, gravam e nunca lançam. O caso "chave já usada com outro conteúdo" pede um corte por `primeira_tentativa_em`, que ainda não existe ali.

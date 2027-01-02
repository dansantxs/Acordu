# F23b — notas do testador

**Parecer: aprovado com ressalvas.** Nenhum defeito encontrado.

## O que foi acrescentado (`LinkSubstituidoTests`)

- F23-114: aviso no fim da sessão não a estica; a abertura do link não dá cookie de renovação.
- F23-115: corpo da recusa (fora o `traceId`) igual ao do revogado e ao do inexistente.
- F23-116 e isolamento: o aviso não substitui link de outro contato, outra solicitação nem outra empresa; revogar sem permissão (403) ou de outra empresa (404) não corta a sessão.
- F23-117: dois avisos com nenhum, um ou os dois recusados, nas duas ordens; em nenhum instante o contato fica sem link.
- F23-118: a outbox conta cada falha e desiste na quinta; o link anterior abre o tempo todo; link à mão com envio falho devolve `201` com `emailEnviado: false`.

## Ressalvas para a descrição do PR

- Falhas sem resposta repetidas deixam até seis links abrindo (o anterior e um por tentativa), até um aviso sair. É a D6.
- Inativar o contato no meio da substituição pode deixar o link em voo sem revogar; não abre com o contato inativo, mas volta a abrir se for reativado (premissa do desenvolvedor).
- O adaptador SMTP não distingue a recusa: toda falha dele conta como "não se sabe".
- O "ou um lembrete" do F23-114 fica para o F23f.

## Efeito nos outros e-mails

Os `catch` que excluíam `OperationCanceledException` (link à mão, convite da operação, `ServicoAutenticacao`) passam a tratar o tempo esgotado do Resend como falha de envio, em vez de cancelamento.

## Reteste depois da devolução 1

**Parecer: aprovado com ressalvas** (as de cima continuam valendo).

- `LinkSubstituidoFalhaNoBancoTests` confere o que promete: um e-mail só, mensagem concluída, feed gravado, link anterior abrindo quando o acerto falha duas vezes. A variante de gravação é a que pega mudança pendente indo num save alheio.
- Acrescentado em `AcessosDoPortalTests`: conexão derrubada por fora, sem o Npgsql saber, com a transação sã e abortada. `DesfazerAsync` não lança e o contexto continua.
- O "nunca lança" depende de o descarte da transação do Npgsql engolir a falha do rollback: `AcertarAsync` chama `DesfazerAsync` sem proteção própria. O teste acima avisa se isso mudar numa atualização.

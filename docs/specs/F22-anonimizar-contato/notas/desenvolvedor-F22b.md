# F22b — notas do desenvolvedor

30/12/2026. Só o que não está no design nem no contrato §4.2.

## Premissas e decisões

- **Mesmo número, na corrida.** O caso de uso confere a versão do cliente sempre, com ou sem `If-Match`, mas isso não basta: os comandos vão num lote só, e o Postgres acusa o índice único do número antes de o EF contar as linhas do cliente. Sem tratar, saía `500`. A violação é reconhecida pelo nome do índice (`IContatosSimultaneos.NumeroGravadoNoMeio`, como no #401) e vira `409 conflito-versao`. O nome do índice, fixado no mapeamento, é o que já estava no banco: sem migration.
- **Defeito antigo corrigido em `ControleVersao.Esperar`.** Com a versão velha e só uma filha da raiz mudada, nenhum `UPDATE` da raiz saía, e o `If-Match` velho era aceito. Valia para editar, inativar e reativar contato, e valeria para o F22-44. Bastou inverter a ordem das duas linhas. Vale para toda rota com `If-Match`, como o contrato §1 já prometia.
- **A ficha relê no `409`** (`features/clientes/conflito.ts`, devolução 1). Com o defeito corrigido, a ficha aberta de antes passou a receber `409` nas ações de contato. O erro só aparece depois da releitura, senão a segunda tentativa iria com a versão velha. O formulário não recebe os valores novos: salvar de novo grava o que está na janela por cima do que a outra pessoa gravou, e a mensagem diz isso.
- **`If-Match` malformado** traz `errors["If-Match"]` (F22-45). O leitor é o mesmo de todas as rotas, então a mudança vale para todas; o status e o tipo não mudaram.
- **Convidar o anonimizado** dá `transicao-invalida` (D7). Antes saía `validacao`, como em todo inativo.
- **Já anonimizado responde `200` também em empresa só leitura e com versão velha:** nada é gravado. `If-Match` malformado continua `400`.
- **Trava só a conta ligada ao contato.** Travar as outras candidatas da D4 não teria uso sem apagar conta. Não há releitura depois da trava: a versão do contato e a do cliente pegam o que mudou no meio (`409`).
- **Log por uma porta** (`IRegistroDeAnonimizacao`): a Application não tem pacote de log. EventId 700; o texto da linha é o que o guia do F22c vai procurar.
- **Título do sino gravado pela versão anterior durante o deploy:** aceitos os 90 dias (R2). Sem limpeza.

## Para os próximos PRs

- **F22c**
  - Repetir F22-09 e F22-43 com a conta incluída, e o F22-37 com conta nova depois de a antiga ser apagada.
  - Travar todas as contas candidatas, em ordem de Id, e reler depois da trava (`ITravaDaConta` trava uma por chamada).
  - Separar o núcleo sem permissão de `AnonimizacaoDeContato`: aqui ficaria sem uso. O comando de refazer passa o número do log e não tem autor da equipe no contexto (`UsuarioId!`).
  - Mudar o texto ou os campos da linha de log muda o guia de restauração.
  - F22-67: falta o aceite manual da retenção.
- **F22d:** mandar a `versao` do cliente no `If-Match` e usar o `useReleituraNoConflito`. Um `409` pode vir de outra pessoa ter anonimizado outro contato do mesmo cliente: reler e deixar confirmar de novo.
- **Deploy:** nada vai a produção entre o merge deste PR e o do F22c (R5).

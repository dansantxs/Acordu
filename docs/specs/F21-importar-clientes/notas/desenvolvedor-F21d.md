# Notas do desenvolvedor — F21d (prévia de contatos)

Cenários: F21-04, F21-29 a F21-37, F21-50, F21-72 e F21-73. A parte da prévia de contatos do F21-10, F21-19, F21-44, F21-45, F21-47 a F21-49, F21-52, F21-54 e F21-57 já tem teste.

## Premissas

1. **Contato que já existe num cliente inativo fica "já existe"**, e não com o erro do F21-33. O termo da spec §2 diz que "já existe" vence os outros erros, com duas exceções que não são essa: nada da linha seria gravado, e reenviar o arquivo depois de inativar o cliente não devolve linhas recusadas.
2. **Erro da ligação e erro de coluna se somam** (F21-17): um erro de ligação por linha, na coluna que identifica o cliente, junto dos de Nome do contato, E-mail, Telefone e Cargo, na ordem do modelo.
3. **Mais de um cliente vem antes de inativo** (design §1.4): dois clientes com o dado são erro de ambiguidade mesmo que só um esteja ativo.
4. **A sugestão do F21-73** só aparece se o nome da coluna Cliente é de exatamente um cliente. Com dois, esvaziar o documento só trocaria um erro por outro. Se esse cliente tem outro documento, pode ser outra empresa (spec §2): a sugestão fica, porque o cenário a pede, mas a mensagem avisa e pede para conferir, sem mostrar o documento cadastrado (devolução 1). Se está inativo, a sugestão aparece, e a prévia seguinte mostra o erro.
5. **Documento inválido não sugere o nome:** segue o F21-19, que pede para corrigir o documento.
6. **`cliente` na resposta** é só o nome, como no design. Vem também na linha com erro que identifica um cliente (inativo, e-mail inválido) e é nulo com campos a mais, porque o valor pode ser de outra coluna.
7. **Repetição:** o erro vai em E-mail. Linha sem cliente identificado não conta como repetida, porque não se sabe de quem é o contato.
8. **`ClientesParaLigar` é um índice à parte**, no molde do `IndiceDaEquipe`, e o `IndiceDeClientes` não mudou: a regra é outra (o documento não cai no nome, e todos os de cada chave contam).
9. **Segunda leitura só dos clientes citados**, em vez de todos os contatos da empresa. A consulta sai sempre, com a lista vazia se nenhuma linha se ligou, para o número ser fixo.

## Para os próximos PRs

- F21e: a confirmação usa `ClientesParaLigar`, `ContatosAtivosAsync` e `ConferenciaDeContatos` depois da trava, como a prévia; `LigacaoAoCliente.Cliente` traz o Id para carregar os clientes das linhas novas. A resposta pede um DTO próprio, com `LinhaDaPreviaDeContatosDto` e `GRAVADA`.

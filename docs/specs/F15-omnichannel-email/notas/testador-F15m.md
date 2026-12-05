# Notas do testador — F15m (etapa 5)

Cenários F15-75, F15-80, F15-81, F15-83, F15-100, F15-101, F15-102, F15-104, F15-106.

## Conferido (verifica o "então")
- F15-75 e F15-106: Api confere mensagem EXTERNA do contato, canal E-mail, autor, anexos copiados com o mesmo conteúdo, item e arquivos fora da triagem, retomada (F15-31), RESOLVIDA mantida, colega, nada ao contato, sino e e-mail do responsável e seguidores (liberada e não liberada).
- F15-80, F15-81, F15-83, F15-101, F15-102, F15-104: `RegrasComunsTriagemEmailTests` percorre as três ações (80, 81, 83) ou converter e juntar (101, 102), com estado completo antes e depois (item, solicitações, mensagens, contatos, trilha, arquivos); F15-104 confere quem, quando, motivo, ids e ausência de endereço e texto.
- F15-100: FECHADA e CANCELADA, 409 `solicitacao-encerrada`, nada muda.
- Casos obrigatórios: 403 (sem `solicitacao.comentar`, Leitor, contato do portal), 404 de outra empresa, 400 com `errors`, portal com a mensagem e sem a nota do sistema e sem a rota no contrato. `If-Match` não se aplica (D10).

## Acrescentado
- `Juntar_ItemOuContatoDeOutraEmpresa_404NoItemE400NoContatoENadaMuda` (item de B visto por A: 404; contato de B com solicitação de A: 400 em `contatoId`; nada muda em A nem em B).

## Observações para o PR
- A mensagem juntada e a nota dos recusados: sem aviso de anexos recusados ao contato (decisão do desenvolvedor, coerente com F15-106).
- Coluna Teste preenchida nos nove cenários.

## Verificação
`JuncaoTriagemEmailTests` e `RegrasComunsTriagemEmailTests` (Api, 25) verdes; `node scripts/conferir-specs.mjs` ok.

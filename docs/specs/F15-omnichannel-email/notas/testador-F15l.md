# Notas do testador — F15l (etapa 5)

Cenários F15-73, F15-74, F15-78, F15-82, F15-84, F15-99, F15-105.

## Conferido (verifica o "então")
- F15-73: Api confere protocolo, origem, título, descrição, contato, prioridade, mensagem EXTERNA no canal E-mail com anexos na chave da solicitação (conteúdo igual), item e arquivos fora da triagem, aviso de recebida só ao contato escolhido; contrato/SLA; aviso à equipe.
- F15-74: contato novo com nome e e-mail; próximo e-mail dele abre solicitação e não vai à triagem.
- F15-78, F15-82, F15-84, F15-99, F15-105: Api e Application, sempre com "nada muda" (item, arquivos, solicitações, contatos).
- Casos obrigatórios: 403 (Leitor, contato do portal, cadastrar sem `cliente.gerenciar`), 404 de outra empresa (item, cliente), 400 com `errors`, portal sem a nota do sistema e sem a rota no contrato. `If-Match` não se aplica (D10).

## Acrescentado
- `Converter_ContatoDeOutraEmpresa_400NoContatoIdENadaMuda` (contato de B com o cliente de A: 400 em `contatoId`, nada muda em A nem em B).

## Aviso sem o fio e sem a lista de recusados
Não é defeito. F15-73 pede só que o aviso de recebida "vá ao contato escolhido"; F15-105 remete ao F15-18 (sem aviso). O fio (F15-16) e a lista de recusados (F15-15) são do F15-10, e o F15-73 só reaproveita dele a criação da solicitação. Fica como ressalva para o PR: o aviso da conversão sai fora da conversa do programa de e-mail do remetente e sem a lista de anexos recusados (a equipe a vê na nota do sistema).

## Verificação
`ConversaoTriagemEmailTests` (Api, 18) verdes. Coluna Teste preenchida nos sete cenários.

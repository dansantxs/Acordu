# Notas do testador — F21e

Parecer: aprovado com ressalvas. Nenhum defeito achado.

## Acrescentado

- `ImportacaoClientesTests.ConfirmacaoContatosAceite.cs`: entre a prévia e a confirmação de contatos, cliente renomeado (a linha só com o nome passa a erro, a com documento entra), cliente cadastrado e contato inativado; a trilha não aparece para outra empresa.
- Coluna Teste de F21-39 a F21-49, F21-52 a F21-55, F21-57, F21-58, F21-70 e F21-71.

## Ressalvas

- F21-58: a medida é dos casos de uso, sem o HTTP e o JSON da resposta (o read side diz isso). Pior caso registrado 0,4 s contra 10 s. Não rodei de novo.
- Quem cadastra o contato à mão e perde a corrida para a importação recebe `500` (premissa 6 do desenvolvedor). Fora dos cenários; cabe uma issue.

## Para o F21f

- Ainda com a coluna Teste vazia: F21-56 e F21-59 a F21-69.

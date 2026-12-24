# Notas do testador — F20f (login em duas etapas, API)

Cenários F20-46 a F20-52, F20-56 a F20-58, F20-60 e F20-67 a F20-70: verificados. Sem defeito.

## Ajustado

- `SegundoFatorTests.TrocaDeSenha_FatorLigadoAntesDaTrava_…`: o login depois da recusa passou de `200` para `202`. É o previsto em F20-46 (o fator ligou no meio; a senha antiga continua certa, e a errada daria `401`).

## Acrescentado (`LoginComSegundoFatorTests`)

- Contato do portal com o fator: `202`, código, sessão só do portal (`403` na rota da equipe).
- Desafio invalidado pela troca de senha em Minha conta e por desligar e ligar de novo.
- Convites (equipe e portal): senha errada não pede o código nem o gasta; senha e código somados, com a senha certa no meio, bloqueiam, e o código certo não cria vínculo nem sessão.

## Observações (não reprovam; já nas notas do desenvolvedor)

- As telas dos convites não têm o campo do código até o F20g.
- Redefinir a senha zera o bloqueio também com o fator ligado.

## Rodada 1

Os testes novos verificam o "então" (contagem, trilha, vínculo e sessão). Sem defeito.

Acrescentado (`LoginComSegundoFatorTests`):

- Conexão abortada depois do código certo (login e os dois convites): o código não é gasto, nada abre, e o mesmo código vale na tentativa seguinte.
- Conexão abortada depois da senha errada na área de operação: a falha conta e vai à trilha.

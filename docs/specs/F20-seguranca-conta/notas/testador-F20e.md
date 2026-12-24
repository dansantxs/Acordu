# Notas do testador — F20e (segundo fator na conta, API)

Cenários F20-33, F20-35 a F20-38, F20-42 a F20-45, F20-53 a F20-55 e F20-59: os testes do desenvolvedor verificam o "então" de todos. Sem defeito.

## Acrescentado (`SegundoFatorTests`)

- Isolamento: o expurgo (F20-33) e os códigos novos (F20-53) de uma conta não tocam no fator de outra.
- Senha errada ou vazia ao desligar e ao gerar: nada muda e o código não é gasto.
- Trilha de gerar e desligar: empresa da sessão, a conta no alvo, sem dados.
- O código que confirmou a ativação não vale de novo; o mesmo código do aplicativo em duas requisições simultâneas passa uma vez.
- Corridas: duas confirmações; fator ligado no meio de uma troca de senha sem código.
- Código de recuperação na troca de e-mail (aviso e trilha) e o aviso dele com o fornecedor configurado.
- Chave que não abre o segredo: trocas, consulta e confirmação pendente sem `500`.
- Limite da D15 nas quatro rotas.

## Observações (não reprovam)

1. Vale para a tela (F20g) o que a API não cobre: QR, copiar e baixar, aviso de que os códigos não voltam (F20-42, F20-43).

## Rodada 1

Os testes novos da rodada verificam o "então". Sem defeito. Reforçados: mensagem exata na troca com código (antes só se o campo existia), nada na trilha nem e-mail nas recusas, contagem de falhas zerada.

Acrescentado (`SegundoFatorTests`):

- Ativação com redefinição para a mesma senha antes da trava (sem teste até então).
- Troca de senha comum (Minha conta, sem redefinição) antes da trava: confirmação, desligamento, códigos novos e troca de e-mail.
- Fator desligado antes da trava de uma troca com código: a troca passa sem gastar o código (premissa 11, exceção à comparação do carimbo).
- Log 305: não aparece quando a chave atual ou a anterior abre; aparece também na troca de senha.

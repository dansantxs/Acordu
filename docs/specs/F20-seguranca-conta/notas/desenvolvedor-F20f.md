# Notas do desenvolvedor — F20f (login em duas etapas, API)

Cenários: F20-46 a F20-52, F20-56, F20-57, F20-58, F20-60, F20-67 a F20-70. Telas e QR no F20g; segundo fator na área de operação no F20h.

## Onde fica cada coisa

- `Api/Seguranca/EmissorDesafio`: assina e lê o desafio. A leitura não confere a validade; quem recusa o vencido é o caso de uso, que o registra na trilha.
- `ServicoAutenticacao.SegundoFator.cs` (parte do `ServicoAutenticacao`): a etapa do código e o código nos aceites.
- `FalhasDaConta`: toda falha contada para o bloqueio, sob a trava da conta e com o retorno do `AccessFailedAsync` conferido. Usado no login, nos convites, nas ações da conta e, desde a rodada 1, na abertura da área de operação.

## Premissas

1. Sem vínculo, a senha certa recebe o `401` de hoje também com o fator ligado, sem pedir o código. Se o vínculo sair entre as duas etapas, o código certo recebe `401` (motivo `sem-vinculo`) e não é gasto.
2. A senha certa com o fator ligado não grava nada na trilha: o `login.sucesso` é do código certo.
3. O desafio não é de uso único: dentro dos 5 min serve para outra tentativa (é o que deixa corrigir um código errado). O código, sim, vale uma vez.
4. O código vazio ou fora do formato é recusado antes de ler o desafio: com o desafio vencido e o código fora do formato, a resposta é o `400`.
5. Motivos do `login.falha` na etapa do código: `codigo`, `desafio-vencido` (também quando a senha ou o fator mudou depois do desafio), `bloqueado` e `sem-vinculo`. O `email` é o da conta. Desafio sem a assinatura do Acordu não vai à trilha.
6. A validade é conferida sem tolerância e em segundos inteiros.
7. Convite: a senha é conferida antes da transação (é ela que conta) e de novo no hash relido sob a trava; se a redefinição ou a troca de senha gravou no meio, `400` da senha incorreta, sem contar. O código errado grava só a falha. Falha de código no convite não vai à trilha, como a senha errada de hoje.
8. O uso do código de recuperação no convite vai à trilha da empresa do convite (é a da sessão que abre).
9. O e-mail do código de recuperação sai depois do commit, sem o token da requisição; a falha vai ao log (evento 300) e a sessão abre.
10. Na abertura da área de operação, a senha certa deixou de zerar a contagem com o fator ligado, e a falha é contada por `FalhasDaConta` (rodada 1); a resposta e a trilha são as mesmas.
11. SPA: o `202` vira uma mensagem na tela de entrar, sem abrir sessão.

## Para o F20g

- Os dois aceites de convite recebem `400` em `errors.codigo`, e as telas de hoje não têm o campo: a mensagem não aparece. Ninguém liga o fator antes do F20g.

## Para o Daniel

- Redefinir a senha zera a contagem e o bloqueio também com o fator ligado (F20-58 pede "como hoje"; contrato: "desbloqueia a conta"). Quem controla a caixa de e-mail ganha 5 tentativas de código por redefinição, no ritmo dos limites de `/auth`. Mantido; mudar é uma decisão.

## Testes do F20e que mudaram

- Em `SegundoFatorTests`, os testes do desenvolvedor que conferiam a senha pelo login passaram de `200` para `202` (com o fator ligado, a senha certa agora pede o código).

## Rodada 1

1. **A contagem não depende da conexão do cliente.** `FalhasDaConta.ContarAsync` não recebe mais o token da requisição, e a recusa na trilha (`login.falha`, `operacao.sessao.falha`) também grava sem ele. Na etapa do código, nos convites e nas ações da conta, o trecho sem o token começa na própria conferência do código: abortar entre conferir e contar também conta.
   - Antes da conferência (esperar a trava, reler a conta), o token da requisição ainda vale: quem desiste ali não teve código nenhum conferido, e a espera não fica presa.
   - Depois do código certo, o token também vale: a transação volta, o código não é gasto e nenhuma sessão abre para quem já foi embora.
2. **Área de operação:** a falha passa por `FalhasDaConta`. Além de perder falhas, a contagem antiga respondia `409` a senhas erradas simultâneas (a gravação da trilha levava junto a conta em conflito), o que revelava a rota; agora é sempre o `404`.
3. Contrato §11a com os motivos do `login.falha`; coluna Teste da spec com os nomes completos.
4. Testes: conexão abortada (`Login_`, `Convite_` e `Desligamento_ConexaoAbortadaDepois…`, com o interceptor `AbortarAntesDoComando`), senhas erradas simultâneas na operação e vínculo removido entre as etapas. Conferido que os da conexão abortada e o da operação falham com o código anterior; o do vínculo removido já passava (faltava o teste da premissa 1).

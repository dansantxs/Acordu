# F20h — notas do desenvolvedor

Segundo fator na área de operação e desligamento pela operação (F20-62 a F20-66; design D12 e D16; ADR 0021, itens 7 e 8).

## Onde está

- `Seguranca/ServicoOperacao`: as duas etapas. `Seguranca/SegundoFatorDasContas`: o desligamento. `Seguranca/AvisoDaConta`: o e-mail da conta depois do commit.
- `ConferenciaDoSegundoFator`: o desafio (validade, hash do carimbo) saiu do `ServicoAutenticacao` para cá, para o login e a área usarem o mesmo.
- `Api/Seguranca/EmissorDesafio`: a audiência passou a ser parâmetro (`acordu-segundo-fator`, a do login, ou `acordu-operacao-codigo`).
- `apps/web/src/areaOperacao`: `EntradaOperacao` (duas etapas) e `DesligamentoSegundoFator` (`/operacao/segundo-fator`).

## Premissas

1. **A primeira etapa aceita não grava nada:** nem trilha nem contagem. A senha certa nunca zera as falhas, também em `sem-segundo-fator`; só o código certo zera.
2. **Código vazio ou fora do formato:** `404` com o motivo `codigo`, sem contar para o bloqueio (ADR 0021, item 4), mas com o mesmo trabalho das outras recusas.
3. **Desafio que o Acordu não assinou, ou corpo sem os campos:** `desafio-vencido` na trilha, sem conta e com o e-mail vazio. O corpo que não é JSON não chega à rota (como na primeira etapa, desde o F14k) e não grava nada.
4. **O desafio não é de uso único** nos 5 min; o código é. Uma segunda sessão com o mesmo desafio precisa de outro código.
5. **O desligamento mantém as sessões abertas**, como o desligamento em Minha conta: a pessoa pediu para entrar, não para sair. O operador que desliga o próprio fator continua na sessão atual até ela acabar e depois não abre a área.
6. **As recusas do desligamento distinguem** "sem conta" de "sem o segundo fator": só um operador as vê, e é o que ele precisa para achar o erro de digitação.
7. **O e-mail do desligamento é o mesmo "segundo fator desligado"** de Minha conta. Sai também para conta de empresa só leitura e para e-mail não confirmado; `.invalid` não recebe, e a falha no envio só vai ao log (evento 306), porque o fator já está desligado.
8. **Telas:** a janela de confirmação fecha na recusa do campo, e o foco vai ao e-mail; falha do servidor fica na janela. A etapa da senha não usa o `useEnvioUnico` (já existia, tem dois campos; issue #384).
9. **SQL do D16:** troca também o `concurrency_stamp`, para uma gravação do Acordu em andamento na mesma conta perder em vez de sobrescrever. Rodado num banco com as migrations da branch e duas contas: 1 `UPDATE`, 10 códigos e 1 fator apagados, a outra conta intacta.

## Não mudou

- **Fluxo BPMN:** não tem o passo da entrada na área nem o segundo fator; nenhum passo mudou.
- **ADRs 0014 e 0021:** o texto já descreve o que o código faz.
- **Ajuda e Novidades:** já diziam que, sem o aplicativo e os códigos, o fornecedor desliga; agora é verdade.
- **Capturas da ajuda:** nenhuma abre a área de operação.

## Conferência no navegador

API e Postgres de verdade, com um operador configurado, build de produção: 1280 px no claro e 375 px no escuro, sem rolagem lateral. Senha errada, código errado, código do aplicativo, código de recuperação, desligamento e recusa no campo, com a trilha e os e-mails (Mailpit) conferidos. A fumaça cobre as mesmas telas com a API simulada, com axe e CSP.

A recusa no campo do e-mail some ao digitar: enquanto ela marca o campo como inválido, o navegador não envia o formulário, e o primeiro clique se perdia (a fumaça pegou).

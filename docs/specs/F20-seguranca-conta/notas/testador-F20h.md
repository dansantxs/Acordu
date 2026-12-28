# F20h — notas do testador

Testes acrescentados: `OperacaoComSegundoFatorTests.Bordas.cs` (parcial da classe do desenvolvedor) e os casos de rede,
memória do desafio, teclado e sessão vencida em `apps/web/src/areaOperacao/segundoFator.test.tsx`. Nenhum defeito encontrado.

Cobrem: bloqueio somado entre login, Minha conta e área; código de uso único entre o login e a área, também em paralelo;
conta que muda entre as etapas (rotas de Minha conta e antes da trava); desafio de outro uso no mesmo 404 da rota
inexistente; conexão abortada depois da senha errada; desligamento (desafios de antes com o fator religado, credencial que
não é sessão de operação, conta do portal, ao mesmo tempo que o código do login).

Observação: o desligamento ao mesmo tempo que o código do login é um teste de corrida sem ponto de parada; confere o fim
(fator apagado, sem 500), não a ordem.

A suíte funcional inteira não foi rodada por esta etapa (o orquestrador a roda à parte).

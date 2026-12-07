# Notas do testador — F15n (etapa 5)

Cenários F15-90, F15-91, F15-92 e F15-109. Os testes do desenvolvedor já verificavam o "então" inteiro de cada um (nada aberto nem na triagem, nada respondido, conta para o sino, aviso uma vez por hora, isolamento entre empresas, log só com o desfecho em todos os resultados da API e do Worker). Faltavam as bordas e dois isolamentos.

## Testes escritos

Api (`LimitesEntradaEmailTests`):
- `Entregar_DuasEmpresasRetidasNaMesmaHora_CadaUmaAvisaASuaEquipe`: o aviso e o retido de uma empresa não seguram nem duplicam os da outra na mesma hora.
- `Entregar_EmpresaDepoisDasVinteEQuatroHoras_RecebeDeNovoEAvisaDeNovo`: o máximo do dia entra, o seguinte é retido, 23h59 depois ainda é retido, 24h01 depois entra de novo; um aviso por hora cheia com retido.
- `Responder_SolicitacaoDepoisDeUmaHora_RespostaEntraDeNovo`: o máximo entra, o seguinte é retido, 61 minutos depois entra.

Application (`ComandosEntradaEmailTests`): `ReceberAsync_RemetenteUmAbaixoDoLimiteDaHora_Abre`, `ReceberAsync_EmpresaUmAbaixoDoLimiteDoDia_Abre`, `ReceberAsync_SolicitacaoUmAbaixoDoLimiteDeRespostas_Entra`, `ReceberAsync_SemRemetenteIdentificavelComNovasDeOutrosNaHora_NaoEhRetidoPeloRemetente`, `ReceberAsync_SemRemetenteIdentificavelComEmpresaNoLimite_RetidaPelaEmpresa`, `ReceberAsync_Retido_RegistroSemConteudoNemSolicitacaoNemItem`.

Application (`OpcoesEmailEntradaTests`): `DaConfiguracao_LimitesEmBranco_Padroes` (vazio e só espaços valem como ausente, como nas outras variáveis).

Coluna Teste da spec atualizada nas três linhas.

## Observações (para a descrição do PR)

- Borda exata de 60 minutos / 24 horas: a contagem usa `RecebidoEm >= agora - janela`, então o registro de exatamente 1 h (ou 24 h) atrás ainda conta. A spec não diz; os testes usam 59/61 minutos e 23h59/24h01 e não fixam o instante exato.
- O aviso é por hora cheia UTC: dois retidos com minutos de diferença na virada da hora avisam duas vezes (premissa do desenvolvedor, confirmada pelo teste de 23h59/24h01).

## Teste intermitente (1 de 1113 na suíte funcional)

Nos testes do desenvolvedor não achei dependência do relógio real: a Api usa o `RelogioDeTeste` da fixture, as integrações `Dados.Agora` e as unidades `Falsos.Agora`; não há `UtcNow`, `TimeProvider.System`, `Task.Delay` nem sorteio; cada teste cria a sua empresa; a Api não tem serviço em segundo plano. A classe do F15n passou 9 vezes seguidas.

O que apareceu em duas rodadas da suíte funcional inteira (1116 testes, 13 min cada):
1. **Defeito no meu teste, já corrigido:** `Entregar_EmpresaDepoisDasVinteEQuatroHoras_...` contava avisos por hora cheia a partir do relógio compartilhado da fixture, que outros testes deixam em qualquer minuto; sozinho passava (3 avisos) e na suíte inteira dava 2 quando o início caía em minuto em que 23h59 depois e 24h01 depois ficavam na mesma hora. Agora o teste fixa o início numa hora cheia e devolve o relógio no `finally`. Os testes do desenvolvedor não têm esse problema (ou ficam no mesmo instante, ou andam 61 minutos).
2. **Provável origem do intermitente, fora do F15n:** `AvisosDeErroTests.Erro500_DiscordLento_RespostaNaoEsperaMaisQueOPrazo` (F13-09, arquivo que o PR não tocou) falhou na segunda rodada com "cronometro.Elapsed < 4,5 s, veio 4,606 s": mede tempo real contra o prazo de 4 s do aviso, com folga de 0,5 s, e quebra com a máquina carregada (a suíte inteira roda em paralelo com o Docker). Não é defeito de produção do F15n; sugiro tarefa à parte (folga maior ou relógio injetado). Não alterei.

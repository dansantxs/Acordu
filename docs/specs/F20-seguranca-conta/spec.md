# Spec — F20: segurança da conta (senha, e-mail, sessões e segundo fator)

O **quê** o marco entrega. O **como** fica em [design.md](design.md). Processo: skill `fabrica:processo` §3.2 (plugin `fabrica`) e `docs/processo.md`.

| | |
|---|---|
| **Status** | Aprovada |
| **Data** | 23/12/2026 |
| **Requisitos** | RF-AUT-12 a RF-AUT-15 (novos, 23/12); RF-AUT-02, RF-AUT-04, RF-AUT-06, RF-AUT-07, RF-AUT-10, RF-AUT-11, RF-USR-01, RF-CLI-03, RF-EMP-02, RF-EMP-03, RF-NEB-01, RF-NOT-04, RNF-SEG-01, RNF-SEG-02, RNF-SEG-04, RNF-SEG-05, RNF-SEG-08, RNF-AUD-01, RNF-PRIV-03, RNF-OPS-01 (já existentes, tocados) |
| **ADRs** | 0001, 0002, 0007, 0008, 0010, 0014, 0015, 0017 |
| **Issue** | #317 |
| **Design** | [design.md](design.md) |

## 1. Objetivo

A pessoa passa a controlar a própria conta: troca a senha informando a atual, troca o e-mail com confirmação pelo endereço novo e aviso ao antigo, vê as sessões abertas e encerra uma ou todas as outras, e pode ligar um segundo fator por aplicativo (TOTP), com códigos de recuperação. Hoje "Minha conta" só tem as notificações do navegador, os e-mails e o link da agenda; a senha só muda pelo "esqueci minha senha", e não há segundo fator.

## 2. Cenários de aceite

Termos usados nos cenários:

- **Conta**: o usuário global (e-mail e senha, ADR 0001), o mesmo em todas as empresas em que a pessoa está e no portal. Tudo deste marco é da conta, não de uma empresa.
- **Minha conta**: a tela `/conta` do app da equipe; no portal, a tela equivalente do menu do contato (pergunta 6).
- **Sessão**: o que se abre ao entrar (login, cadastro, aceite de convite) e dura até a pessoa sair, a sessão ser encerrada ou revogada, ou vencer (refresh de 30 dias, ADR 0007). Renovar e trocar de empresa continuam a mesma sessão, não abrem outra. **Esta sessão**: a do navegador em uso. A sessão por link (RF-POR-08), a de operação (ADR 0014) e o link da agenda não são sessões da conta e não aparecem na lista.
- **Cair na requisição seguinte**: o navegador da sessão encerrada recebe `401` no próximo pedido à API e volta à tela de entrar, sem esperar o access token de 60 min vencer (pergunta 2).
- **Confirmar com a senha**: a ação pede a senha atual da conta, conferida como no login; com o segundo fator ligado, também o código (pergunta 10).
- **Bloqueio**: o do Identity, como no login: 5 falhas seguidas, 15 min (RF-AUT-04). Durante o bloqueio, a sessão já aberta continua, mas as ações que pedem a senha são recusadas sem conferi-la.
- **Segundo fator**: código de 6 dígitos de um aplicativo autenticador (TOTP), que muda a cada 30 s. **Códigos de recuperação**: códigos de uso único, mostrados uma vez, que substituem o do aplicativo (pergunta 10).
- **E-mails da conta**: os avisos deste marco à própria pessoa; obrigatórios (não aparecem nas preferências, RF-NOT-04), saem também com a empresa só leitura (RF-EMP-02: o que é da pessoa segue) e nunca escrevem o nome do fornecedor fixo (marcadores do ADR 0017).
- **Só leitura**: empresa VENCIDA ou CANCELADA (RF-EMP-02). Nada deste marco é recusado por ela: é da conta.
- Nenhuma ação deste marco edita um recurso com versão; o `If-Match` (409) não se aplica, e o design confirma. "Pergunta N" aponta para a seção 4; o Daniel escolheu a recomendação de todas no chat em 23/12/2026 ("Aceitar as 11"), e os cenários a seguem. Rotas, nomes, onde cada dado fica, como a sessão cai na requisição seguinte e a divisão em PRs ficam para o design.

### Troca de senha (parte 1: conta e sessões; PR F20c)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F20-01 | pessoa da equipe com sessão aberta | em Minha conta, informa a senha atual certa e uma senha nova válida | a senha muda; a próxima entrada só aceita a nova; esta sessão continua aberta, sem pedir para entrar de novo | — |
| F20-02 | a mesma conta com sessões em outro navegador, em outra empresa e no portal | troca a senha | as outras sessões caem na requisição seguinte (pergunta 2) e saem da lista de sessões; esta continua | — |
| F20-03 | pessoa com sessão | informa a senha atual errada | `400` no campo da senha atual; nada muda; a falha conta para o bloqueio (pergunta 5) | — |
| F20-04 | conta bloqueada por falhas | tenta trocar a senha, mesmo com a senha atual certa | recusa dizendo que a conta está bloqueada por alguns minutos, sem conferir a senha; esta sessão continua aberta; o login também fica bloqueado até o fim do prazo | — |
| F20-05 | pessoa com sessão | informa uma senha nova com menos de 10 caracteres | `400` no campo da senha nova, com a mesma regra e o mesmo texto do cadastro; nada muda nem conta para o bloqueio | — |
| F20-06 | pessoa com sessão | informa como nova a mesma senha atual | `400` no campo da senha nova ("A senha nova precisa ser diferente da atual."); nada muda (pergunta 5) | — |
| F20-07 | senha trocada | — | a conta recebe um e-mail da conta: a senha foi trocada, quando e em que navegador, e, se não foi ela, o "esqueci minha senha" e o canal {{da fornecedor}} | — |
| F20-08 | muitas tentativas de troca da mesma conta ou do mesmo IP | passa do limite (pergunta 5) | `429 limite-requisicoes`, sem conferir a senha nem gravar nada | — |
| F20-09 | pessoa numa empresa só leitura | troca a senha | funciona como em F20-01 e F20-02 | — |

### Troca de e-mail (parte 1; pergunta 4; PR F20d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F20-10 | pessoa da equipe com sessão | em Minha conta, informa um e-mail novo e confirma com a senha | nada muda ainda: a conta continua entrando com o e-mail atual; o endereço novo recebe um link de confirmação válido por 48 h; a tela diz para conferir a caixa do novo e-mail e mostra a troca pendente, com "cancelar" | — |
| F20-11 | pedido de troca feito, e-mail atual confirmado | — | o e-mail atual recebe um aviso de que foi pedida a troca para o endereço novo, com um link "não fui eu" que cancela o pedido enquanto ele não for confirmado, e o canal {{da fornecedor}} | — |
| F20-12 | troca pendente | o link chega ao endereço novo e é aberto dentro do prazo | o e-mail da conta passa a ser o novo, já confirmado; a próxima entrada é só com ele; o antigo deixa de entrar | — |
| F20-13 | troca confirmada | — | o e-mail antigo recebe o aviso de que o e-mail da conta foi trocado, com o canal {{da fornecedor}}; as sessões abertas continuam (pergunta 4) | — |
| F20-14 | troca pendente | a pessoa cancela em Minha conta, ou abre o "não fui eu" do e-mail antigo | o pedido acaba; o link do endereço novo deixa de valer; o e-mail da conta continua o atual | — |
| F20-15 | troca pendente | a pessoa pede a troca de novo, para o mesmo ou outro endereço | o pedido anterior deixa de valer (o link dele para de funcionar) e só o novo fica pendente | — |
| F20-16 | link de confirmação vencido, já usado, cancelado ou substituído | é aberto | recusa sem dizer o motivo, como os outros links da conta; o e-mail da conta não muda | — |
| F20-17 | pessoa com sessão | pede a troca com a senha errada | `400` no campo da senha; nada é enviado; conta para o bloqueio, como em F20-03 e F20-04 | — |
| F20-18 | pessoa com sessão | informa um e-mail inválido, ou o próprio e-mail atual (sem diferença de maiúsculas e espaços) | `400` no campo do e-mail; nada é enviado | — |
| F20-19 | pessoa com sessão | informa um e-mail de domínio descartável | `400` no campo do e-mail, com o texto do cadastro (RF-AUT-10); nada é enviado | — |
| F20-20 | pessoa com sessão | informa um e-mail que já é de outra conta | a resposta e a tela são as mesmas de um e-mail livre (F20-10), sem revelar que ele tem conta; o endereço recebe um aviso de que alguém tentou usá-lo e de que ele já tem conta, sem link; nada muda (pergunta 4) | — |
| F20-21 | troca pendente para um endereço que, antes da confirmação, passou a ser de outra conta | o link é aberto | recusa; o e-mail da conta não muda; a outra conta não é tocada | — |
| F20-22 | quem criou a empresa, com o e-mail ainda não confirmado | troca o e-mail e confirma o novo | a conta fica com o e-mail confirmado e a empresa liberada para enviar (RF-AUT-06), como na confirmação de hoje; ela não cai mais no expurgo do cadastro abandonado (RF-AUT-07); o e-mail antigo, que nunca foi confirmado, não recebe aviso (pergunta 4) | — |
| F20-23 | pessoa da equipe que também é contato de um cliente em outra empresa | troca o e-mail da conta | entra no portal com o e-mail novo; o e-mail do contato no cadastro do prestador não muda (é dado do prestador, RNF-PRIV-01; pergunta 4) | — |
| F20-24 | pessoa numa empresa só leitura | pede e confirma a troca | funciona como em F20-10 a F20-13 | — |

### Sessões abertas (parte 1; perguntas 2 e 3; PRs F20a, F20b e F20e)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F20-25 | conta com sessões em dois navegadores e numa segunda empresa | abre Minha conta | vê uma linha por sessão aberta, a de último uso mais recente primeiro: navegador e sistema (por exemplo, "Firefox no Windows"), a empresa ou o portal em que está, quando foi aberta e o último uso; esta sessão marcada como "esta sessão" (pergunta 3) | apps/web/src/features/conta/sessoes.test.tsx › SessoesAbertas_ContaComDoisNavegadoresEOutraEmpresa_UmaLinhaPorSessaoMaisRecentePrimeiroEEstaMarcada; apps/web/src/features/conta/sessoes.test.tsx › SessoesAbertas_NavegadorNaoReconhecido_MostraSoONavegador; apps/web/src/features/conta/sessoes.test.tsx › Portal_MenuDoContato_AbreMinhaContaComAsSessoes; Acordu.Api.FunctionalTests/SessoesDaContaTests › Lista_DoisNavegadoresESegundaEmpresa_UmaLinhaPorSessaoComOsDadosMaisRecentePrimeiro; apps/web/e2e/fumaca.e2e.ts › MinhaConta_SessoesAbertasNaEquipeENoPortal_SemViolacaoDeCspNemDeAxe |
| F20-26 | sessão aberta | a pessoa recarrega a página, a sessão renova sozinha ou ela troca de empresa | a lista continua com uma linha só para essa sessão; o último uso e a empresa acompanham | Acordu.Api.FunctionalTests/SessoesDaContaTests › Lista_RenovacaoETrocaDeEmpresa_UmaLinhaSoComUltimoUsoEEmpresaAtualizados; Acordu.Api.FunctionalTests/SessoesDaContaTests › Renovacao_RefreshSemSessao_AbreUmaSessaoEListaAMostra; Acordu.Infrastructure.IntegrationTests/NavegadorDaSessaoTests › Analisar_UserAgentConhecido_NomeEVersaoPrincipalESistema; apps/web/src/shared/api/trocaDeEmpresa.test.ts › TrocaDeEmpresa_401DuranteATroca_EsperaAEmpresaNovaEMostraOMotivo |
| F20-27 | conta com outra sessão aberta | a pessoa encerra aquela sessão | a linha sai da lista; o navegador dela cai na requisição seguinte e precisa entrar de novo (pergunta 2); esta continua | Acordu.Api.FunctionalTests/SessoesDaContaTests › Encerramento_OutraSessaoDaConta_SaiDaListaECaiNaRequisicaoSeguinteEEstaContinua; Acordu.Api.FunctionalTests/SessoesDaContaTests › Encerramento_SessaoJaTerminada_404EMotivoNaoMuda; apps/web/src/features/conta/sessoes.test.tsx › Encerrar_OutraSessaoConfirmada_ChamaARotaTiraALinhaAnunciaEFocaOTitulo; apps/web/src/features/conta/sessoes.test.tsx › Portal_EncerrarOutraSessao_TiraALinhaEChamaARota; apps/web/src/features/conta/sessoes.test.tsx › Encerrar_Janela_RecebeOFocoEDevolveAoBotaoAoFecharPorEsc; apps/web/src/features/conta/sessoes.test.tsx › Encerrar_Concluido_AvisoNaRegiaoDeAvisos |
| F20-28 | conta com várias sessões | a pessoa escolhe "encerrar todas as outras" e confirma | só esta sessão fica na lista; todas as outras caem na requisição seguinte | Acordu.Api.FunctionalTests/SessoesDaContaTests › EncerramentoOutras_SessoesEmOutroNavegadorOutraEmpresaENoPortal_SoEstaFicaEAsOutrasCaem; apps/web/src/features/conta/sessoes.test.tsx › EncerrarOutras_Confirmado_SoEstaFicaNaListaESemOBotao; apps/web/src/features/conta/sessoes.test.tsx › EncerrarOutras_Voltar_NaoEncerraNada; apps/web/e2e/fumaca.e2e.ts › MinhaConta_SessoesAbertasNaEquipeENoPortal_SemViolacaoDeCspNemDeAxe |
| F20-29 | lista de sessões | — | a linha desta sessão não tem "encerrar": sair continua pelo menu, como hoje | apps/web/src/features/conta/sessoes.test.tsx › SessoesAbertas_LinhaDestaSessao_SemEncerrarESairPeloMenu |
| F20-30 | uma sessão de outra conta, da mesma empresa ou de outra | a pessoa tenta encerrá-la pelo identificador | `404`, igual a uma sessão inexistente; nada muda (isolamento) | Acordu.Api.FunctionalTests/SessoesDaContaTests › Encerramento_SessaoDeOutraContaDaMesmaEmpresaOuDeOutra_404ENadaMuda; Acordu.Api.FunctionalTests/SessoesDaContaTests › EncerramentoOutras_ColegaDaMesmaEmpresa_ContinuaComASessaoDela; Acordu.Api.FunctionalTests/SessoesDaContaTests › Requisicao_SidDeOutraContaOuTenantDiferenteDaSessao_401; Acordu.Api.FunctionalTests/SessoesDaContaTests › EncerramentoOutras_RefreshSemSessaoDeColega_ContinuaRenovando |
| F20-31 | sessão que saiu, venceu, foi encerrada ou revogada (troca ou redefinição de senha, reuso do refresh, remoção da equipe, acesso ao portal revogado) | a pessoa abre a lista | ela não aparece; os dados dela são apagados até 30 dias depois do fim (pergunta 3) | Acordu.Api.FunctionalTests/SessoesDaContaTests › Lista_SessaoQueSaiu_NaoApareceECai; Acordu.Api.FunctionalTests/SessoesDaContaTests › Lista_SessaoVencida_NaoAparece; Acordu.Api.FunctionalTests/SessoesDaContaTests › RedefinicaoDeSenha_SessoesAbertas_TodasCaemESaemDaLista; Acordu.Api.FunctionalTests/SessoesDaContaTests › Renovacao_RefreshJaUsado_SessoesDaEmpresaCaemESaemDaLista; Acordu.Api.FunctionalTests/SessoesDaContaTests › RemocaoDaEquipe_SessaoNaquelaEmpresa_CaiNaHoraEAOutraContinua; Acordu.Api.FunctionalTests/SessoesDaContaTests › RevogacaoDoAcessoAoPortal_SessaoDoContato_CaiNaHoraEEncerrada; Acordu.Api.FunctionalTests/SessoesDaContaTests › Renovacao_ContaSemVinculoNaEmpresa_401ESessaoEncerradaForaDaLista; Acordu.Api.FunctionalTests/SessoesDaContaTests › ExpurgoSessoes_TerminadaHaMaisDe30Dias_ApagaComOsRefreshEAsRecentesFicam; Acordu.Api.FunctionalTests/SessoesDaContaTests › ExpurgoSessoes_VencidaHaMaisDe30DiasERefreshSoltos_ApagaSoOsForaDoPrazo; Acordu.Api.FunctionalTests/SessoesDaContaTests › Diario_PassoExpurgoSessoes_ContaNaResposta; Acordu.Api.FunctionalTests/DemonstracaoTests › Retirar_PessoaComSessaoNaDemonstracao_SessaoCaiNaHoraESaiDaLista |
| F20-32 | pessoa numa empresa só leitura | lista e encerra sessões | funciona como em F20-25 a F20-28 | apps/web/src/features/conta/sessoes.test.tsx › SessoesAbertas_EmpresaSoLeitura_ListaEEncerraComoSempre; apps/web/src/features/conta/sessoes.test.tsx › Portal_EnvioIndisponivel_ListaEEncerraComoSempre; Acordu.Api.FunctionalTests/SessoesDaContaTests › ListaEEncerramentos_EmpresaSoLeitura_FuncionamComoSempre |
| F20-33 | conta apagada no expurgo (RF-AUT-07, RF-EMP-03) | o job diário roda | os dados das sessões e do segundo fator dela saem junto, sem sobrar nada da conta | — |
| F20-34 | os textos legais publicados (RF-AUT-11) | sai a versão nova da política de privacidade | ela diz quais dados de cada sessão o Acordu guarda (navegador e sistema, quando abriu, o último uso) e por quanto tempo, e o que guarda do segundo fator; quem tem conta recebe o "ciente" no próximo acesso | apps/web/src/features/legal/prazos.test.ts › Privacidade_Versao2_InformaDadosDaSessaoPrazoESegundoFator; Acordu.Api.FunctionalTests/TextosLegaisTests › Eu_ContaQueAceitouAPoliticaAnteriorAoF20_AvisaAVersaoNovaDaPrivacidade |

### Permissões, sessão por link e operação (parte 1; PR F20e)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F20-35 | qualquer papel interno, inclusive Leitor e papel sob medida sem permissão nenhuma | usa a troca de senha, de e-mail, as sessões e o segundo fator | funciona: não pede permissão de papel, só a sessão da própria conta | — |
| F20-36 | sessão por link do portal | chama qualquer rota deste marco | `403`, como o `/auth/eu` hoje; a tela do link não mostra Minha conta | — |
| F20-37 | sessão de operação | chama qualquer rota deste marco | `404`, como toda rota fora da área (ADR 0014) | — |
| F20-38 | sem sessão | chama uma rota deste marco que pede sessão | `401` | — |

### Portal (parte 1; pergunta 6; PRs F20b, F20c e F20g)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F20-39 | contato com conta no portal | abre o menu do contato | encontra Minha conta, com troca de senha, sessões abertas e segundo fator; sem troca de e-mail (pergunta 6) | — |
| F20-40 | contato com conta e sessão aberta também no app da equipe de outra empresa | troca a senha pelo portal | vale como em F20-01 e F20-02: as outras sessões, inclusive a da equipe, caem | — |
| F20-41 | contato do cliente A e contato do cliente B, cada um com conta | cada um abre as próprias sessões | cada um vê só as sessões da própria conta; nenhuma tela ou resposta do portal traz dado de outro contato, cliente ou empresa | apps/web/src/features/conta/sessoes.test.tsx › Portal_ContatosDeClientesDiferentes_CadaUmVeSoAsSessoesDaPropriaConta; Acordu.Api.FunctionalTests/SessoesDaContaTests › Lista_ContatosDeClientesDiferentes_CadaUmVeSoAsSuasENaoEncerraAsDoOutro |

### Segundo fator: ligar, usar e desligar (parte 2: segundo fator; PRs F20e, F20f e F20g)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F20-42 | pessoa sem segundo fator | em Minha conta, escolhe ligar e confirma com a senha | vê o QR code para o aplicativo e a mesma chave em texto, para digitar; no aplicativo, a conta aparece como "Acordu" com o e-mail da pessoa; o segundo fator ainda não está ligado | — |
| F20-43 | QR mostrado | a pessoa digita um código certo do aplicativo | o segundo fator fica ligado; a tela mostra os códigos de recuperação uma vez, com copiar e baixar, e avisa que não serão mostrados de novo | — |
| F20-44 | QR mostrado | a pessoa digita um código errado, ou fecha sem digitar | o segundo fator não liga; a próxima entrada continua só com a senha | — |
| F20-45 | segundo fator ligado | — | a conta recebe um e-mail da conta: o segundo fator foi ligado, com o canal {{da fornecedor}} se não foi ela | — |
| F20-46 | conta com segundo fator | entra com e-mail e senha certos | a sessão ainda não abre: a tela pede o código do aplicativo ou um código de recuperação | — |
| F20-47 | etapa do código | a pessoa digita o código certo | a sessão abre, como no login de hoje (no último tenant usado) | — |
| F20-48 | conta com segundo fator | entra com a senha errada | `401` igual ao de hoje, sem pedir o código nem revelar que a conta tem segundo fator | — |
| F20-49 | etapa do código | a pessoa digita um código errado | recusa no campo do código, sem abrir sessão; a falha conta para o bloqueio, junto com as de senha (pergunta 10) | — |
| F20-50 | etapa do código aberta há mais de 5 minutos | a pessoa digita o código | recusa; ela volta à tela de entrar e informa a senha de novo (pergunta 10) | — |
| F20-51 | código do aplicativo já usado para entrar | o mesmo código é digitado de novo, ainda dentro dos 30 s | recusa, como código errado | — |
| F20-52 | etapa do código | a pessoa digita um código de recuperação ainda não usado | a sessão abre; aquele código não vale mais; a conta recebe um e-mail da conta dizendo que um código de recuperação foi usado e quantos restam | — |
| F20-53 | segundo fator ligado | em Minha conta, a pessoa gera códigos novos, confirmando com a senha e o código | os códigos anteriores deixam de valer; os novos aparecem uma vez; a tela mostra quantos códigos ainda valem, sem mostrá-los | — |
| F20-54 | segundo fator ligado | a pessoa o desliga, confirmando com a senha e com o código do aplicativo ou um de recuperação | o segundo fator desliga e os códigos de recuperação deixam de valer; a próxima entrada é só com a senha; a conta recebe um e-mail da conta avisando | — |
| F20-55 | segundo fator ligado | a pessoa tenta desligar ou gerar códigos com a senha certa e o código errado | `400` no campo do código; nada muda; conta para o bloqueio | — |
| F20-56 | sessão aberta com segundo fator | a sessão renova ou a pessoa troca de empresa | o código não é pedido de novo | — |
| F20-57 | conta existente com segundo fator | aceita um convite da equipe ou do portal informando a senha dela | o aceite também pede o código; sem o código certo, nenhum vínculo nem sessão é criado e o convite continua pendente | — |
| F20-58 | conta com segundo fator | redefine a senha pelo "esqueci minha senha" | a senha muda como hoje e o segundo fator continua ligado: a próxima entrada pede o código | — |
| F20-59 | código fora do formato (vazio, letras no código do aplicativo) | é enviado | `400` no campo do código, sem contar para o bloqueio | — |
| F20-60 | pessoa numa empresa só leitura | liga, usa, gera códigos e desliga o segundo fator | funciona como nos cenários acima | — |
| F20-61 | telas do segundo fator | a pessoa usa só o teclado, ou um leitor de tela | todo o fluxo funciona: o QR tem a chave em texto como alternativa, cada campo tem nome e erro anunciado, os códigos de recuperação são lidos e copiados sem o mouse | — |

### Segundo fator na operação e recuperação (parte 2; perguntas 7 e 9; PR F20h)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F20-62 | operador com o segundo fator ligado na conta | abre a sessão de operação com a senha certa | a área pede o código antes de abrir; código certo abre a sessão de 30 min de hoje | — |
| F20-63 | operador na etapa do código da área | erra o código, ou a etapa vence | a mesma recusa `404` de hoje, sem distinguir; a falha conta para o bloqueio e vai à trilha sem tenant (`operacao.sessao.falha`, com o motivo) | — |
| F20-64 | operador da lista sem o segundo fator ligado | abre a sessão de operação com a senha certa | recusa `404`, como as outras recusas da área; a trilha registra o motivo (pergunta 7) | — |
| F20-65 | pessoa que perdeu o aplicativo e os códigos de recuperação | fala com {{a fornecedor}} pelo canal, e a operação confere fora do sistema que é ela | a área de operação desliga o segundo fator da conta pelo e-mail; a próxima entrada é só com a senha; a conta recebe um e-mail da conta avisando; a ação vai à trilha sem tenant, sem nenhum código (pergunta 9) | — |
| F20-66 | e-mail sem conta, ou conta sem segundo fator | a operação tenta desligar | recusa no campo do e-mail, sem gravar nem enviar nada | — |

### Auditoria (pergunta 11; PRs F20a, F20d e F20f)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F20-67 | pessoa com sessão na empresa A | troca a senha, pede ou confirma a troca de e-mail, encerra uma ou todas as outras sessões, liga ou desliga o segundo fator ou gera códigos novos | cada ação vai à trilha da empresa A (a da sessão de onde agiu, como o `login.sucesso`), com nome estável e a frase da auditoria; nunca a senha, o código, a chave do aplicativo, nem os endereços de e-mail antigo e novo | — |
| F20-68 | a mesma pessoa também na empresa B | faz uma das ações de F20-67 pela empresa A | nada vai à trilha da B | — |
| F20-69 | conta com segundo fator | entra com um código de recuperação | a trilha da empresa em que a sessão abre registra o `login.sucesso` e o uso do código de recuperação | — |
| F20-70 | conta com segundo fator | erra o código no login | registrado como o login com falha de hoje: sem tenant, com o motivo, visível só para a operação | — |
| F20-71 | pessoa abre a lista de sessões | — | nada vai à trilha (leitura) | Acordu.Api.FunctionalTests/SessoesDaContaTests › Lista_Leitura_NadaVaiATrilha |
| F20-72 | confirmação da troca de e-mail pelo link, sem sessão aberta | — | a ação vai à trilha do último tenant usado pela conta (o mesmo em que o login abre, de equipe ou de contato), sem os endereços (pergunta 11) | — |

### Manual e novidades (PR F20g)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F20-73 | ajuda de Minha conta e do portal | a pessoa abre | explica trocar a senha e o e-mail, as sessões e o segundo fator (aplicativos compatíveis em termos genéricos, guardar os códigos, o que fazer se perder o aparelho), sem o nome fixo do fornecedor | — |
| F20-74 | primeira visita depois do deploy | a pessoa abre o app da equipe | as novidades anunciam as trocas de senha e e-mail, as sessões e o segundo fator | — |

## 3. Fora de escopo

- O Dono exigir o segundo fator da equipe (pergunta 8, decidido: fica para uma issue nova).
- Outros fatores: SMS, código por e-mail, chave de acesso (passkey, WebAuthn), chave física; login por Google ou Microsoft.
- "Lembrar este navegador" para não pedir o código por um tempo.
- Mostrar o IP ou o local aproximado de cada sessão, e o aviso por e-mail de entrada em navegador novo (pergunta 3, decidido).
- Trocar o e-mail pelo portal (pergunta 6) e mudar o e-mail do contato no cadastro do prestador (é dado do prestador).
- Trocar o nome da pessoa, excluir a própria conta e exportar os dados da conta.
- A sessão por link do portal, o link da agenda e a sessão de operação continuam como são (a de operação ganha só o código, perguntas 7 e 9); não entram na lista de sessões.
- O app mobile e o transporte da sessão fora do navegador (ADR 0007, consequências).
- Mudar o tempo do access token (60 min) ou do refresh (30 dias) e a política de senha (mínimo de 10 caracteres).

## 4. Perguntas ao Daniel (G2)

**Decididas pelo Daniel no chat em 23/12/2026 ("Aceitar as 11"): vale a recomendação de cada uma, como está escrita abaixo**, inclusive a da pergunta 7, que muda o ADR 0014 (item 2 e riscos aceitos) e a segurança §5.5 (emenda no [ADR 0021](../../adr/0021-segundo-fator-por-aplicativo.md)). As opções ficam como registro. O como de cada uma está no [design](design.md).

1. **Um marco ou dois.** A issue sugere conta e sessões primeiro e o segundo fator depois. Recomendo **um marco só, com os cenários em duas partes** (parte 1: senha, e-mail, sessões, portal; parte 2: segundo fator, operação e recuperação): o design divide em PRs e a parte 1 vai para produção antes, mas a spec, a política de privacidade e o contrato de autenticação mudam uma vez só. Opções: (a) F20 só com a parte 1 e um marco novo para o segundo fator (dois G2, a política muda duas vezes); (b) tudo num PR (grande demais para revisar).
2. **Encerrar uma sessão: na hora ou no próximo refresh.** Hoje o access token vale 60 min e a redefinição de senha só revoga os refresh: o navegador que perdeu a sessão continua usando a API até o token vencer. Recomendo **cair na requisição seguinte** (F20-02, F20-27, F20-28) na equipe, como o portal já faz com o vínculo (segurança §5.1): quem encerra a sessão de um aparelho roubado não pode esperar uma hora. Vale também para a redefinição de senha e a remoção da equipe, que passam a cortar na hora. Custa uma conferência por requisição (o design escolhe como). Opções: (a) no próximo refresh, até 60 min (sem custo, mas o ladrão segue por até uma hora); (b) encurtar o access token para 5 a 10 min (mais renovações, a janela continua).
3. **O que guardar de cada sessão, e a privacidade.** Recomendo **navegador e sistema** (só o nome e a versão principal, tirados do User-Agent, nunca o texto inteiro), **a empresa ou o portal em que está, quando abriu e o último uso** (dia e hora, atualizado a cada renovação), **sem IP nem local**; tudo **apagado até 30 dias depois do fim da sessão** (o prazo do refresh), e a política de privacidade cita esses dados e o prazo, com versão nova e "ciente" (F20-25, F20-31, F20-34). É o bastante para a pessoa reconhecer um aparelho estranho, e o IP do login já fica na trilha por 12 meses. Opções: (a) guardar também o IP e mostrar a cidade aproximada (ajuda a reconhecer, mas é mais dado pessoal e pede uma base de geolocalização, sem SDK de terceiro, ADR 0010); (b) também avisar por e-mail a entrada em navegador novo.
4. **Troca de e-mail.** Recomendo: **a troca só vale quando o endereço novo confirma** (link de 48 h, como a confirmação de hoje) e **pede a senha** (F20-10, F20-12, F20-17); **aviso ao antigo no pedido, com "não fui eu" que cancela**, e outro na confirmação (F20-11, F20-13), só se o antigo já foi confirmado (F20-22: quem errou o e-mail no cadastro troca sem mandar nada ao endereço errado); **e-mail de outra conta não é revelado** (mesma resposta; o endereço recebe um aviso sem link, F20-20), porque com o cadastro por convite não há outro jeito de sondar se um e-mail tem conta; **e-mail descartável recusado** como no cadastro (F20-19); **as sessões continuam** (F20-13), porque a troca já pediu a senha e as duas caixas; **confirmar o novo vale como confirmar o e-mail** para o RF-AUT-06 e o RF-AUT-07 (F20-22); e **o e-mail do contato no cadastro do prestador não muda** (F20-23): os avisos do prestador seguem para o endereço que ele cadastrou, e ele o corrige se quiser. Opções: (a) trocar na hora e só avisar o antigo (quem roubou a sessão e a senha toma a conta sem o "não fui eu"); (b) recusar com `400` o e-mail que já tem conta (mais claro, mas revela quem tem conta); (c) encerrar as outras sessões também na troca de e-mail; (d) atualizar o e-mail do contato em todos os prestadores (mexe em dado de que o prestador é controlador, RNF-PRIV-01).
5. **Senha atual e limites.** Recomendo que **a senha atual errada conte para o bloqueio** (5 falhas, 15 min, como o login; F20-03, F20-04), para quem pegou uma sessão aberta não testar senhas sem limite pela tela da conta; **a senha nova diferente da atual** (F20-06); e **um limite próprio das ações da conta, 10 por minuto por conta e por IP** (F20-08), como o das rotas de `/auth`. Opções: (a) não contar para o bloqueio, só o limite por minuto (quem tem a sessão não se tranca, mas testa 10 senhas por minuto); (b) aceitar a senha nova igual à atual.
6. **Portal.** Os contatos com conta entram pelo mesmo login e têm a mesma conta. Recomendo **Minha conta no portal com troca de senha, sessões e segundo fator, sem troca de e-mail** (F20-39 a F20-41): a pessoa controla a própria conta onde ela entra, e o e-mail do contato é o que o prestador cadastrou (pergunta 4). Opções: (a) portal sem nada novo (o contato só muda a senha pelo "esqueci"; o segundo fator ligado pela equipe vale no login dele mesmo assim); (b) também a troca de e-mail no portal (o login do contato passa a divergir do e-mail que o prestador cadastrou).
7. **Área de operação.** Hoje "sem segundo fator" é risco aceito (segurança §5.5, ADR 0014). Recomendo **a área pedir o código quando a conta do operador tem o segundo fator** (F20-62, F20-63) e **exigir o segundo fator dos operadores** (F20-64), com a recusa no mesmo `404` de hoje: é a área com mais poder e a de menos gente, e o ADR 0014 já previa a volta do tema. Muda um ADR aceito (o 0014, item 2, e os riscos aceitos) e a segurança §5.5. Opções: (a) só pedir quando ligado, sem exigir; (b) deixar a área como está (aí a senha sozinha abre a área de quem ligou o segundo fator na conta, e a área vira um atalho que contorna o segundo fator).
8. **O Dono exigir o segundo fator da equipe.** Recomendo **não neste marco**: a conta é de todas as empresas da pessoa, e exigir numa empresa pede uma etapa nova no login ("ative para continuar nesta empresa"), o que fazer com o contato do portal e com quem está em duas empresas com regras diferentes. Melhor medir primeiro quantos ligam o opcional. Fica numa issue nova. Opções: (a) incluir no F20 como interruptor nas Configurações, só para a equipe (não para o portal), com quem não tem o segundo fator levado a ativá-lo ao entrar naquela empresa.
9. **Perdeu o aplicativo e os códigos.** Recomendo **desligar pela área de operação**, depois que {{a fornecedor}} confere fora do sistema que é a pessoa (F20-65, F20-66), com aviso por e-mail à conta e a ação na trilha sem tenant; amplia o RF-NEB-01 com uma ação sobre a conta (a área continua sem dado de negócio). Sem isso, um Dono único que perde o celular perde a empresa. Opções: (a) o "esqueci minha senha" também desliga o segundo fator (quem toma o e-mail toma a conta, e o segundo fator deixa de proteger contra isso); (b) o Dono da empresa desliga o de alguém da equipe (a conta é de todas as empresas da pessoa: um Dono mexeria na segurança dela em outra empresa); (c) sem recuperação: a pessoa cria outra conta e é convidada de novo.
10. **Detalhes do segundo fator.** Recomendo: **10 códigos de recuperação**, de uso único (F20-43, F20-52); **os erros de código somam com os de senha no mesmo bloqueio** (5 falhas, 15 min; F20-49), mais o limite das rotas de `/auth`; **a etapa do código vale 5 minutos** depois da senha certa (F20-50); **o código usado não entra de novo** (F20-51); **ligar pede a senha, e desligar ou gerar códigos novos pedem a senha e o código** (F20-42, F20-53, F20-54); e as **trocas de senha e de e-mail, com o segundo fator ligado, pedem também o código** (termo "confirmar com a senha"). Opções: (a) bloqueio próprio do código, separado do da senha; (b) 8 ou 16 códigos; (c) não pedir o código nas trocas de senha e e-mail (só a senha).
11. **Onde ficam as ações da conta na trilha.** A trilha é por empresa e a conta não é de uma empresa. Recomendo **na trilha da empresa da sessão de onde a pessoa agiu**, como o `login.sucesso`, sem senha, código, chave nem endereços de e-mail (F20-67 a F20-71), e a falha do código como a falha do login (sem tenant). A confirmação da troca de e-mail pelo link, que pode vir sem sessão, vai ao último tenant usado (F20-72). O Dono vê que alguém da equipe trocou a senha ou ligou o segundo fator, o que ajuda a investigar um incidente. Opções: (a) tudo sem tenant, visível só para a operação (a empresa não vê nada); (b) em todas as empresas da pessoa (repete a mesma ação em várias trilhas e mostra a uma empresa o que a pessoa fez quando estava em outra).

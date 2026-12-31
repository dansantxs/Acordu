# Spec — F23: lembrete ao cliente e troca do contato da solicitação

O **quê** o marco entrega. O **como** fica em [design.md](design.md). Processo: skill `fabrica:processo` §3.2 (plugin `fabrica`) e `docs/processo.md`.

| | |
|---|---|
| **Status** | Em implementação |
| **Data** | 31/12/2026 |
| **Requisitos** | RF-NOT-07, RF-SOL-16 (novos, 31/12); RF-NOT-01, RF-NOT-02, RF-CLI-02, RNF-AUD-01 (ajustados, 31/12); RF-SOL-03, RF-SOL-05, RF-SOL-09, RF-SOL-11, RF-SOL-13, RF-CTR-04, RF-CLI-04, RF-CLI-12, RF-POR-02, RF-POR-05, RF-POR-06, RF-POR-08, RF-POR-10, RF-NOT-04, RF-NOT-06, RF-AUT-06, RF-EMP-02, RF-EMP-05, RF-NEB-02, RF-COL-05, RNF-SEG-01, RNF-SEG-02, RNF-SEG-03, RNF-SEG-05, RNF-SEG-06, RNF-PRIV-04, RNF-OPS-01, RNF-LOC-01 (já existentes, tocados) |
| **ADRs** | 0002, 0003, 0008, 0010, 0015, 0016, 0017 |
| **Issues** | #319, #411 |
| **Design** | [design.md](design.md) |

## 1. Objetivo

O cliente que não respondeu recebe um lembrete sozinho, e a equipe só é chamada quando os lembretes acabam sem resposta. E a solicitação de quem saiu da empresa passa para outro contato do mesmo cliente, que recebe os avisos e responde no lugar dele. Hoje a cobrança é feita à mão, e o contato de uma solicitação não muda depois de aberta.

## 2. Cenários de aceite

Termos usados nos cenários:

- **Espera**: o período em AGUARDANDO_CLIENTE, da entrada no status até a saída dele. Voltar a aguardar depois começa outra espera.
- **Lembrete**: e-mail automático ao contato de uma solicitação em espera, dizendo que a equipe aguarda a resposta dele.
- **Intervalo** e **quantidade**: a configuração da empresa. Padrão: 3 dias úteis e 2 lembretes (pergunta 2).
- **Base da contagem**: o mais recente entre o começo da espera, a última mensagem EXTERNA da equipe nela, a última troca de contato, o momento em que a empresa ligou os lembretes, a volta do só leitura e a liberação do envio (RF-AUT-06). Enquanto o envio não é liberado, conta pelos outros marcos (F23-36).
- **Dia útil**: dia com expediente no calendário da empresa e que não é feriado, no fuso dela. O dia da base não conta.
- **Vencer**: o primeiro lembrete vence quando se completa um intervalo desde a base; cada um dos seguintes, um intervalo depois do dia em que saiu o anterior.
- **Aviso de sem resposta**: aviso à equipe de que o cliente não respondeu (pergunta 3). Vai ao responsável ou, sem ele, a quem tem `solicitacao.editar`, como o alerta de SLA.
- **Troca de contato**: definir o contato de uma solicitação que não tinha, ou pôr outro no lugar. **Antigo** e **novo** são os contatos antes e depois.
- **Só as próprias** e **todas do cliente**: os escopos do portal (RF-CLI-04).
- **Só leitura**: empresa VENCIDA ou CANCELADA (RF-EMP-02).
- "Pergunta N" aponta para a seção 4; os cenários seguem a recomendação de cada uma. Rotas, nomes de campo e de erro, textos exatos, lugar de cada controle na tela e divisão em PRs ficam para o design. O que o código faz hoje está em [notas/analista.md](notas/analista.md).

### Quando o lembrete sai

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-01 | lembretes ligados, 3 dias úteis; espera começada na segunda, em semana sem feriado | chega a quinta, aberto o expediente | o contato recebe um lembrete; até quarta, nenhum | — |
| F23-02 | espera começada na sexta, com feriado na terça seguinte | os dias passam | sábado, domingo e o feriado não contam: o lembrete sai na quinta | — |
| F23-03 | espera começada num dia sem expediente | os dias passam | a contagem começa no dia útil seguinte, que é o primeiro | — |
| F23-04 | empresa em outro fuso, espera começada perto da meia-noite | os dias passam | o dia da base e os dias úteis são os do fuso da empresa | — |
| F23-05 | lembrete que vence hoje | a rotina roda num dia não útil, ou num dia útil antes da hora de abertura do expediente | nada sai; sai na primeira execução de um dia útil a partir da hora de abertura, também depois da de fechamento. Empresa que abre depois da última execução do dia recebe na primeira execução do dia útil seguinte | — |
| F23-06 | primeiro lembrete enviado, sem resposta | passa mais um intervalo | sai o segundo e, com a quantidade 2, nenhum outro nessa espera | — |
| F23-07 | espera com um lembrete já enviado | a equipe manda uma mensagem ao cliente e a solicitação segue aguardando | a contagem recomeça do zero: novo intervalo inteiro e a quantidade cheia | — |
| F23-08 | espera em curso | a equipe escreve nota interna, muda título, prioridade, categoria, contrato ou responsável, ou o contato só abre o portal | a contagem não muda | — |
| F23-09 | espera em curso | o contato, ou um colega dele, responde pelo portal, pelo link ou por e-mail | a solicitação volta a EM_ANDAMENTO, e nenhum lembrete sai mais dessa espera | — |
| F23-10 | espera em curso | a equipe retoma, resolve ou cancela | nenhum lembrete sai mais dessa espera | — |
| F23-11 | solicitação que saiu da espera e voltou a aguardar | os dias passam | é outra espera: contagem e quantidade começam do zero | — |
| F23-12 | solicitação em qualquer outro status, inclusive RESOLVIDA esperando a aprovação | os dias passam | nenhum lembrete sai (pergunta 1) | — |
| F23-13 | espera em curso | chega resposta automática de ausência, ou resposta que foi para a triagem | a espera continua, e o lembrete sai no dia | — |
| F23-14 | solicitação sem contrato (sem SLA) em espera | completa o intervalo | o lembrete sai do mesmo jeito | — |
| F23-15 | solicitação com SLA pausado pela espera | o lembrete sai | o SLA, os prazos, o status e a primeira resposta não mudam | — |

### Execução sem repetição nem enxurrada

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-16 | lembrete vencido | a rotina roda duas vezes seguidas, ou duas execuções ao mesmo tempo | o contato recebe um e-mail só, e um só é registrado | — |
| F23-17 | lembrete vencido | o envio falha | não conta como enviado; a execução seguinte tenta de novo, e o que saiu para outras solicitações não se repete | — |
| F23-18 | a rotina ficou dias parada, com mais de um intervalo vencido | volta a rodar | sai um lembrete só por solicitação; o seguinte espera um intervalo inteiro | — |
| F23-19 | empresas com solicitações esperando há semanas | a função entra no ar | nenhum lembrete sai, porque ela nasce desligada (pergunta 2) | — |
| F23-20 | empresa com solicitações esperando há semanas | alguém liga os lembretes | nenhum sai na hora: a contagem de todas parte de quando ligou | — |
| F23-21 | muitos lembretes vencidos no mesmo dia | a rotina roda | saem nesta execução ou nas seguintes do mesmo dia, até o limite de envios do dia (decisão D2 do [design](design.md)); o que passar do limite sai no dia útil seguinte. Nenhuma solicitação é pulada nem recebe em dobro, e uma empresa não impede a outra | — |
| F23-22 | falha numa empresa | a rotina roda | as outras empresas recebem os seus, e a falha é avisada à operação como a dos outros jobs | — |
| F23-23 | o contato responde, a equipe muda o status ou o contato é trocado pouco antes do envio | a rotina chega a essa solicitação | vale o estado gravado naquele instante: quem já respondeu não é lembrado, e o antigo não recebe | — |

### O e-mail do lembrete

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-24 | lembrete vencido | sai | vai só ao contato da solicitação, em nome do prestador, com o número, o título, desde quando a equipe aguarda e o caminho para responder; o assunto diz que é um lembrete | — |
| F23-25 | há mensagem EXTERNA da equipe nessa espera | o lembrete sai | traz o texto da última, para o contato saber o que responder; se ela só tem anexos, diz isso | — |
| F23-26 | há notas internas, tarefas não visíveis, horas e responsável na solicitação | o lembrete sai | nada disso aparece, nem quantos lembretes faltam, nem que a equipe será avisada | — |
| F23-27 | contato com conta no portal | abre o caminho do e-mail | chega à solicitação no portal | — |
| F23-28 | contato sem conta | abre o caminho do e-mail | entra pelo link sem senha só naquela solicitação; vale o link do aviso mais recente, lembrete ou não (F23-114 a F23-118) | — |
| F23-29 | recebimento por e-mail ligado | o contato responde ao lembrete | a resposta entra na conversa certa e encerra a espera (RF-SOL-11) | — |
| F23-30 | recebimento por e-mail desligado | o lembrete sai | o texto manda responder pelo caminho do portal; quem responder o e-mail escreve ao "Responder para" da empresa, se houver, como nos outros avisos | — |
| F23-31 | solicitação aberta por e-mail | o lembrete sai | segue o canal e o fio da origem (RF-NOT-06), marcado como mensagem automática | — |
| F23-32 | lembrete enviado | o contato ou um colega abre a conversa no portal | o lembrete não aparece como mensagem, nem conta como resposta da equipe | — |

### Link sem senha e avisos automáticos

**Dependem da decisão D1 do [design](design.md)** e seguem a recomendação dela, aceita em 31/12/2026. Valem para todo aviso automático ao contato que leva link, não só o lembrete.

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-114 | contato com a sessão do link aberta, escrevendo uma resposta | sai um aviso novo ou um lembrete para ele, da mesma solicitação | a sessão segue até o fim dela (no máximo 60 minutos desde que abriu), e a resposta é aceita, com os anexos | Acordu.Api.FunctionalTests/LinkSubstituidoTests › AvisoNovo_SessaoAberta_SegueEARespostaComAnexoEntra, AvisoNovo_SessaoAbertaNoMesmoInstante_DuraOsSessentaMinutosDela, AvisoNovo_NoFimDaSessao_NaoGanhaMaisTempo; Acordu.Domain.UnitTests/AcessoPortalTests › Substituir_TokenNaoAbreEASessaoSegueAteOFimDela (com o lembrete, no F23f) |
| F23-115 | link de um aviso anterior | é aberto depois que o aviso novo saiu | não abre: a mesma recusa do link revogado; o do aviso novo abre | Acordu.Api.FunctionalTests/LinkSubstituidoTests › AvisoNovo_LinkAnterior_MesmaRecusaDoRevogadoEODoAvisoNovoAbre, AvisoNovo_LinkAnterior_CorpoDaRecusaIgualAoDoRevogadoEAoDoInexistente |
| F23-116 | sessão ainda aberta por um link já substituído por um aviso novo | a equipe revoga o acesso ou gera outro link à mão para ele, troca o contato, ou inativa ou anonimiza o contato | a sessão cai na requisição seguinte, como a do link atual, e nada mais é lido nem gravado por ela | Acordu.Api.FunctionalTests/LinkSubstituidoTests › Cortar_SessaoDeLinkSubstituido_CaiNaRequisicaoSeguinte, Revogar_PeloPar_NaoAtingeOutroContatoNemOutraSolicitacao, InativarDuranteASubstituicao_SessaoCaiEOAvisoSaiUmaVez, Revogar_SemPermissaoOuDeOutraEmpresa_SessaoDoSubstituidoSegue, AvisoNovo_NaoSubstituiOutroContatoOutraSolicitacaoNemOutraEmpresa |
| F23-117 | dois avisos da mesma solicitação ao mesmo contato, ao mesmo tempo | os dois terminam | exatamente um link abre, o do aviso mais recente | Acordu.Api.FunctionalTests/LinkSubstituidoTests › DoisAvisos_EnviosSeCruzam_SoAbreODoMaisRecente, DoisAvisos_GravacoesSeCruzam_OSegundoEsperaESoODeleAbre, SeisAvisos_AoMesmoTempo_SoAbreUm, GerarLinkDuranteOEnvioDoAviso_FicaODaEquipe, DoisAvisos_ComRecusa_SoAbreOMaisRecenteQueSaiu; Acordu.Domain.UnitTests/AcessoPortalTests › Emitir_DepoisDeOutro_FicaSempreDepoisNaPrecisaoDoBanco; Acordu.Api.FunctionalTests/LinkSubstituidoFalhaNoBancoTests › Substituicao_ErroNaPrimeiraTentativa_ASegundaSubstitui, Substituicao_ErroNasDuasTentativas_MensagemConcluiEOLinkAnteriorSegue |
| F23-118 | contato com um link que abre | o envio do aviso novo falha | o link anterior continua abrindo até um aviso sair | Acordu.Api.FunctionalTests/LinkSubstituidoTests › EnvioFalha_LinkAnteriorAbreAteUmAvisoSair, EnvioFalhaSempre_OutboxContaAteOLimiteEOLinkAnteriorAbre, GerarLink_EnvioFalha_DevolveOLinkSemEmail; Acordu.Application.UnitTests/LinksDoContatoTests › Descartar_SoORecusado; Acordu.Infrastructure.IntegrationTests/EnviadorEmailResendTests › Enviar_RespostaDeErro_DizSeOEmailCertamenteNaoSaiu; Acordu.Api.FunctionalTests/LinkSubstituidoFalhaNoBancoTests › Descarte_ErroNoBanco_AOutboxRepetePelaRecusa; Acordu.Infrastructure.IntegrationTests/AcessosDoPortalTests › Desfazer_ConexaoDerrubadaAntesDoRollback_NaoLancaEContextoSegue |

### Quem não recebe

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-33 | espera de solicitação sem contato, ou com contato inativo, anonimizado ou de cliente inativo | um lembrete vence, o primeiro ou outro | nenhum e-mail sai a ninguém do cliente, e a equipe recebe o aviso de sem resposta, com o motivo, se ainda não recebeu nenhum nessa contagem (F23-39) | — |
| F23-34 | contato com os lembretes desligados (pergunta 4) | um lembrete vence | igual ao F23-33; os outros avisos da solicitação continuam saindo para ele | — |
| F23-35 | contato que deixou de receber, com ou sem lembretes já enviados nessa contagem, e voltou (reativado, ou com os lembretes ligados de novo) depois do vencimento | a rotina roda num dia útil | sai um só e, a cada intervalo, só os que ainda faltam da quantidade: com 2 configurados e 1 já enviado, sai mais 1 e acabou; com os 2 já enviados, nenhum. Se a equipe já foi avisada de que não havia quem lembrar, o fim deles não gera outro aviso (F23-39) | — |
| F23-36 | empresa sem o envio liberado (RF-AUT-06) | um lembrete vence, contado sem a liberação | nenhum e-mail sai ao contato. A equipe recebe o aviso de sem resposta com esse motivo, uma vez por contagem: no sino, todos os destinatários; por e-mail, só quem criou a empresa, se for um deles. Liberado o envio, a contagem recomeça da liberação, sem nada retroativo | — |
| F23-37 | empresa só leitura | completa o intervalo | nada sai nem é gravado; voltando a gravar, a contagem parte da volta, sem nada retroativo | — |
| F23-38 | empresa de demonstração, ou cliente dos dados de exemplo | completa o intervalo | nada sai, nem ao contato nem à equipe | — |

### Fim dos lembretes

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-39 | todos os lembretes enviados, sem resposta | passa mais um intervalo | a equipe recebe o aviso de sem resposta, no sino e por e-mail, com o número, o título, o cliente e desde quando espera (pergunta 3). É um aviso só por contagem: se já recebeu o de não haver quem lembrar (F23-33, F23-34 ou F23-36), não recebe outro | — |
| F23-40 | o mesmo | o aviso sai | a solicitação continua em AGUARDANDO_CLIENTE, com o SLA pausado: nada é fechado, cancelado nem retomado sozinho | — |
| F23-41 | aviso de sem resposta já enviado | a rotina roda de novo | o aviso não se repete nessa espera; recomeçada a contagem (F23-07 ou troca), pode sair outra vez | — |
| F23-42 | pessoa que desligou o e-mail desse tipo de aviso em Minha conta | o aviso sai | recebe só no sino (RF-NOT-04) | — |
| F23-43 | responsável que saiu da equipe | o aviso sai | vai a quem tem `solicitacao.editar`, nunca a quem não é mais da equipe | — |

### Configuração da empresa

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-44 | qualquer empresa, nova ou antiga | alguém com `configuracao.gerenciar` abre a configuração | os lembretes estão desligados, com 3 dias úteis e 2 lembretes sugeridos (pergunta 2) | — |
| F23-45 | pessoa com `configuracao.gerenciar` | liga, desliga ou muda intervalo e quantidade | é gravado, vale para as esperas em curso a partir dali e fica na auditoria, com o antes e o depois | — |
| F23-46 | intervalo fora de 1 a 30, quantidade fora de 1 a 5, vazio ou não inteiro | salva | `400` com `errors` no campo; nada muda | — |
| F23-47 | pessoa sem `configuracao.gerenciar`, ou contato do portal (conta ou link) | tenta ler ou mudar a configuração dos lembretes | `403`, e nada muda | — |
| F23-48 | pessoa com vínculo em duas empresas | liga numa | a outra não muda, e nenhum lembrete sai nela | — |
| F23-49 | empresa só leitura | tenta mudar | `422 empresa-somente-leitura`, e nada muda | — |
| F23-50 | espera em curso com lembrete já enviado | a empresa desliga os lembretes | nenhum outro sai, nem o aviso de sem resposta | — |
| F23-51 | espera que já teve o aviso de sem resposta | a empresa aumenta a quantidade | essa espera não recomeça; as outras usam o valor novo | — |
| F23-119 | várias esperas em curso | a empresa diminui o intervalo, e ele já se completou em várias delas | na próxima hora de sair, cada solicitação recebe um lembrete só, mesmo com mais de um intervalo novo completo; o seguinte espera um intervalo novo inteiro. A que já recebeu todos gera só o aviso de sem resposta | — |
| F23-120 | lembretes ligados na empresa | a pessoa digita um intervalo menor que o gravado | antes de salvar, a tela diz que as solicitações que já esperam há mais tempo que o novo intervalo podem receber um lembrete na próxima vez; dá para salvar ou desistir | — |
| F23-52 | versão anterior da tela aberta durante o deploy, que não conhece os lembretes | salva a configuração que ela conhece | os lembretes configurados não mudam | — |

### Lembretes por contato (pergunta 4)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-53 | contato novo ou já cadastrado, criado à mão, pela triagem ou por importação | a equipe abre a ficha | os lembretes dele estão permitidos | — |
| F23-54 | pessoa com `cliente.gerenciar` | desliga ou religa os lembretes do contato | é gravado na ficha e vale para todas as solicitações dele | — |
| F23-55 | pessoa sem `cliente.gerenciar`; contato de outra empresa ou de outro cliente; versão velha no `If-Match` | tenta mudar | `403`; `404`; `409`; nada muda | — |

### O que a equipe vê na solicitação

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-56 | solicitação em espera, lembretes ligados | alguém com `solicitacao.ver` a abre | vê desde quando espera, quantos lembretes saíram e quando, e o dia previsto do próximo | — |
| F23-57 | espera em que o lembrete não pode sair | alguém a abre | vê o motivo no lugar da previsão: sem contato, contato inativo ou anonimizado, cliente inativo, lembretes desligados para o contato, envio não liberado, demonstração ou dados de exemplo | — |
| F23-58 | espera com o aviso de sem resposta já enviado, sem outro lembrete por sair | alguém a abre | vê qual foi o caso: os lembretes acabaram sem resposta, ou não havia quem lembrar, com o motivo (os do F23-57). Se depois desse segundo caso os lembretes voltaram a sair e acabaram (F23-35), vê que acabaram sem resposta | — |
| F23-59 | lembretes desligados na empresa, ou solicitação fora da espera | alguém a abre | nada sobre próximos lembretes aparece; os já enviados continuam consultáveis | — |
| F23-60 | lembretes enviados ao antigo e depois ao novo | alguém a abre | cada um mostra para quem foi; contato anonimizado aparece com o rótulo (RNF-PRIV-04) | — |
| F23-61 | solicitação não encerrada, sem contato, com contato inativo ou anonimizado, ou de cliente inativo | alguém a abre, com ou sem lembretes ligados | vê que ninguém do cliente recebe os avisos, e por quê; quem pode trocar o contato tem a ação ali, menos com o cliente inativo, em que ela não aparece (F23-69) | — |
| F23-62 | solicitação de outra empresa | alguém pede os dados dos lembretes dela | `404`, igual à inexistente | — |
| F23-63 | contato do portal, com conta ou link | abre a solicitação | nada diz que há lembretes, quantos saíram nem o que a equipe vê deles | — |
| F23-121 | contato do portal, com conta ou link | pede os dados de lembretes que a equipe vê, da própria solicitação ou de outra | `403`, como em toda rota interna, sem nenhum desses dados | — |

### Trocar o contato

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-64 | solicitação ABERTA, EM_ANDAMENTO, AGUARDANDO_CLIENTE, AGUARDANDO_TERCEIRO ou RESOLVIDA | quem tem `solicitacao.editar` escolhe outro contato ativo do mesmo cliente | o novo passa a ser o contato; número, status, origem, SLA, contrato, responsável e prazo de fechamento não mudam | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_SolicitacaoNaoEncerrada_SoOContatoMuda; Acordu.Domain.UnitTests/SolicitacaoTests.TrocarContato › EmStatusNaoFinal_MudaSoOContatoERegistraQuando; Acordu.Api.FunctionalTests/TrocaDeContatoAceiteTests › Trocar_ComResponsavelEContrato_NenhumaOutraColunaDaSolicitacaoMuda |
| F23-65 | solicitação sem contato | a mesma pessoa escolhe um | ele passa a ser o contato, com os mesmos efeitos | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_SolicitacaoSemContato_DefineOContatoComOsMesmosEfeitos |
| F23-66 | antigo ativo, inativo ou anonimizado | troca | funciona igual nos três casos | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_AntigoEmQualquerSituacao_Funciona |
| F23-67 | solicitação FECHADA ou CANCELADA | troca | recusado, e nada muda | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_FechadaOuCancelada_422ENadaMuda; Acordu.Domain.UnitTests/SolicitacaoTests.TrocarContato › EmStatusFinal_LancaSemMudar |
| F23-68 | contato que não é o atual e está inativo, anonimizado, é de outro cliente, de outra empresa ou não existe | é escolhido | `400` com `errors` no campo, igual em todos os casos, sem revelar que ele existe em outro lugar; nada muda | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_ContatoQueNaoPodeSer_400IgualEmTodosOsCasosENadaMuda; Acordu.Api.FunctionalTests/TrocaDeContatoAceiteTests › Trocar_ContatoDeFora_CorpoDaRespostaIgualAoDoInexistente |
| F23-69 | cliente inativo | troca | recusado, e nada muda | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_ClienteInativo_422ENadaMuda |
| F23-70 | troca sem dizer o contato | envia | `400` com `errors`: dá para trocar, não para deixar a solicitação sem contato | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_SemDizerOContato_400NoCampoENadaMuda |
| F23-71 | o contato escolhido já é o da solicitação, mesmo inativo ou anonimizado | confirma | não é erro, e nada muda: nem links, nem contagem, nem aviso, nem auditoria. Vale antes das recusas do F23-67 a F23-69 | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_MesmoContato_200SemGravarNada; Acordu.Domain.UnitTests/SolicitacaoTests.TrocarContato › MesmoContato_NaoMudaNadaMesmoEncerrada |
| F23-72 | Leitor (sem `solicitacao.editar`), ou contato do portal (conta ou link) | tenta trocar | `403`, e nada muda | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_LeitorOuContatoDoPortal_403ENadaMuda |
| F23-73 | solicitação de outra empresa | tenta trocar | `404`, igual à inexistente | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_SolicitacaoDeOutraEmpresa_404IgualAInexistente; Acordu.Infrastructure.IntegrationTests/TravaDaSolicitacaoTests › TravarAsync_DeOutraEmpresaOuOutroCliente_Nula; Acordu.Api.FunctionalTests/TrocaDeContatoAceiteTests › Trocar_SolicitacaoDeOutraEmpresa_CorpoIgualAoDaInexistente |
| F23-74 | empresa só leitura | tenta trocar | `422 empresa-somente-leitura`; nem o contato nem os links mudam | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Trocar_EmpresaSoLeitura_422ENemContatoNemLinksMudam |

### Troca ao mesmo tempo que outra coisa

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-75 | solicitação aberta na tela antes de outra pessoa mudá-la | troca com a versão velha (`If-Match`) | `409`, e nada muda | Acordu.Api.FunctionalTests/TrocaDeContatoSimultaneaTests › Trocar_VersaoVelha_409ENadaMuda |
| F23-76 | duas pessoas trocam para contatos diferentes a partir da mesma versão | as duas terminam | uma vale e a outra recebe `409`; links, aviso e registro são só da que valeu | Acordu.Api.FunctionalTests/TrocaDeContatoSimultaneaTests › Trocar_DuasPessoasDaMesmaVersao_UmaValeEAOutraRecebe409; Acordu.Infrastructure.IntegrationTests/TravaDaSolicitacaoTests › TravarAsync_OutraTrocaComATrava_EsperaELeOContatoNovo |
| F23-77 | o antigo manda uma resposta, com anexo ou não, no mesmo instante da troca | os dois terminam | a resposta entra uma vez e inteira, ou é recusada sem gravar nada; a troca vale ou recebe `409`. Nunca há mensagem perdida depois de confirmada ao contato | Acordu.Api.FunctionalTests/TrocaDeContatoSimultaneaTests › ResponderETrocar_RespostaGravaAntes_MensagemInteiraETrocaValeOuRecebe409, ResponderETrocar_TrocaGravaAntesEmEspera_RespostaRecusadaSemGravarNada, ResponderETrocar_TrocaEmAndamentoForaDaEspera_RespostaEntraEATrocaVale |
| F23-78 | o antigo aprova ou reprova no mesmo instante da troca | os dois terminam | vale uma ordem: aprovada antes, a troca é recusada, porque fechou; trocada antes, o antigo que perdeu o acesso recebe `404` | Acordu.Api.FunctionalTests/TrocaDeContatoSimultaneaTests › DecidirETrocar_DecisaoGravaAntes_TrocaSegueOStatusNovo, DecidirETrocar_TrocaGravaAntes_QuemPerdeuOAcessoRecebe404 |
| F23-79 | o novo é inativado ou anonimizado no mesmo instante da troca | os dois terminam | ou a troca é recusada, ou a solicitação fica com um contato inativo, como em qualquer inativação (F23-61); o contato nunca volta a ficar ativo nem recebe link que funcione | Acordu.Api.FunctionalTests/TrocaDeContatoSimultaneaTests › TrocarEInativarOuAnonimizarONovo_ContatoSegueInativoESemLinkQueFuncione, Trocar_NovoInativadoAntes_400ENadaMuda; Acordu.Api.FunctionalTests/TrocaDeContatoAceiteTests › TrocarECortarOAntigo_AoMesmoTempo_SemImpasseESemLinkQueFuncione |

### O que cada contato vê depois da troca (pergunta 5)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-80 | novo com conta e escopo "só as próprias" | abre o portal | a solicitação está na lista, com toda a conversa EXTERNA e os anexos, inclusive os de antes da troca, e ele pode responder | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Portal_SoAsProprias_NovoVeTudoEAntigoNaoVeMais |
| F23-81 | antigo com conta e escopo "só as próprias" | abre o portal, o endereço direto ou um anexo dela | ela não está na lista nem nas contagens, e o resto dá `404`, também com a tela já aberta | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Portal_SoAsProprias_NovoVeTudoEAntigoNaoVeMais; Acordu.Api.FunctionalTests/TrocaDeContatoAceiteTests › Trocar_LinkDoAntigoAbertoOuNao_NadaMaisELidoNemFicaLeitura, Trocar_EntregaNaoLida_ContaDoAntigoRecebe404ENadaEMarcado |
| F23-82 | antigo ou novo com escopo "todas do cliente" | abre o portal | continua vendo e podendo responder e aprovar, como antes | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Portal_TodasDoCliente_AntigoENovoContinuamVendoRespondendoEAprovando |
| F23-83 | antigo com link sem senha dessa solicitação, aberto ou não | a troca é gravada | o link não abre mais, e a sessão aberta por ele cai na requisição seguinte | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Links_DepoisDaTroca_CaemSoOsDoAntigoNestaSolicitacao; Acordu.Api.FunctionalTests/TrocaDeContatoSimultaneaTests › EmitirLinkETrocar_LinkGravaAntes_TrocaEsperaERevogaOLinkNovo; Acordu.Api.FunctionalTests/TrocaDeContatoAceiteTests › Trocar_LinkDoAntigoAbertoOuNao_NadaMaisELidoNemFicaLeitura, GerarLinkETrocar_TrocaGravaAntes_LinkEsperaEVale |
| F23-84 | links do antigo em outras solicitações, e links de um terceiro contato nesta | a troca é gravada | continuam valendo | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Links_DepoisDaTroca_CaemSoOsDoAntigoNestaSolicitacao |
| F23-85 | solicitação com notas internas, tarefas não visíveis e horas não visíveis | o novo a abre | nenhum item interno aparece, nem que houve troca, nem quem a fez | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Portal_NovoAbre_NadaInternoNemATroca; Acordu.Api.FunctionalTests/TrocaDeContatoAceiteTests › Trocar_NotaInternaComAnexo_NovoNaoBaixaNemVeNaLista |
| F23-86 | contato de outro cliente da mesma empresa, ou de outra empresa | tenta abrir a solicitação antes ou depois da troca | `404` | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Portal_ContatoDeOutroClienteOuEmpresa_404AntesEDepois |
| F23-87 | RESOLVIDA esperando aprovação | a troca é gravada | o novo aprova ou reprova; o antigo só se tiver escopo "todas do cliente"; o prazo do fechamento automático continua o mesmo | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Resolvida_DepoisDaTroca_ONovoDecide, Resolvida_TrocadaNoMeioDoPrazo_FechaSozinhaNoDiaDeAntes |
| F23-88 | entrega formal lida pelo antigo | a troca é gravada | continua lida, com o nome dele e a data; a leitura do novo se soma, e uma entrega não lida continua não lida até alguém abrir | Acordu.Api.FunctionalTests/TrocaDeContatoTests › EntregaFormal_DepoisDaTroca_LeituraDoAntigoFicaEADoNovoSeSoma |

### Avisos e e-mail depois da troca (pergunta 6)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-89 | novo que pode receber avisos | a troca é gravada | recebe um e-mail dizendo que passou a acompanhar a solicitação, com número, título e o caminho para abri-la (portal ou link sem senha) | — |
| F23-90 | troca em AGUARDANDO_CLIENTE | o e-mail sai | diz também que a equipe espera uma resposta | — |
| F23-91 | troca em RESOLVIDA | o e-mail sai | pede a aprovação e diz até que dia, contado de quando foi resolvida, não da troca | — |
| F23-92 | qualquer troca | é gravada | o antigo não recebe e-mail, e o do novo não diz quem era o antigo nem por que mudou | — |
| F23-93 | troca feita | a equipe responde, aguarda ou resolve | só o novo recebe os avisos; aviso ainda na fila na hora da troca nunca sai para o antigo depois dela | — |
| F23-94 | empresa sem envio liberado, de demonstração, ou cliente de exemplo | troca | a troca vale, e nenhum e-mail sai | — |
| F23-95 | antigo ainda contato ativo do cliente | responde por e-mail a um aviso antigo dessa solicitação | a resposta entra na conversa como a de um colega (RNF-SEG-02), com os efeitos de sempre, e ele não volta a ser o contato | — |
| F23-96 | antigo inativo ou anonimizado | responde por e-mail a um aviso antigo | não entra na conversa: vai à triagem | — |
| F23-97 | solicitação aberta por e-mail pelo antigo | o novo responde por e-mail a um aviso dela | a resposta entra na mesma solicitação | — |

### Lembretes depois da troca

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-98 | espera com lembretes já enviados ao antigo | troca o contato | a contagem recomeça para o novo, com intervalo e quantidade cheios; o antigo não recebe mais nenhum | — |
| F23-99 | espera sem ninguém para lembrar (F23-33), já avisada à equipe | troca para um contato que recebe | os lembretes passam a sair, contados da troca | — |

### Histórico e registro

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-100 | mensagens, anexos e leituras do antigo | a equipe ou o novo abre a conversa | continuam com o nome de quem escreveu, com data e canal de antes | Acordu.Api.FunctionalTests/TrocaDeContatoTests › Conversa_DepoisDaTroca_IgualParaAEquipeEComONomeDeQuemEscreveuParaONovo |
| F23-101 | troca feita | alguém abre a auditoria e o feed de atividade | há um registro com quem trocou, quando e a solicitação; a auditoria guarda o contato antes e depois só por identificador | — |
| F23-102 | antigo ou novo anonimizado depois da troca | alguém abre a conversa, a auditoria ou o feed, ou exporta a auditoria | nenhum mostra o nome dele: onde aparece, é o rótulo (RNF-PRIV-04) | — |
| F23-103 | antigo a ser anonimizado depois da troca | a equipe abre a prévia da anonimização (F22-56) | a solicitação trocada não conta mais como dele | Acordu.Api.FunctionalTests/TrocaDeContatoTests › PreviaDaAnonimizacao_SolicitacaoTrocada_ContaParaONovoENaoParaOAntigo |
| F23-104 | lembretes enviados, com falha ou não enviados, e trocas | olha o log da API | há contagens e identificadores, sem nome, e-mail, título nem texto (RNF-OPS-01) | — |

### Duas versões no ar (atualização e volta à versão anterior)

"Versão anterior" é a que ainda não conhece o que este marco grava, no ar durante a atualização ou depois de voltar a ela. O F23-52 é o caso da tela velha.

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-122 | solicitação que já esperava quando o marco entrou no ar, ou posta em espera pela versão anterior | a equipe a abre na versão nova, e os dias passam | a espera começa no dia em que entrou no status; sem registro desse dia, no da atualização. Nenhum lembrete sai antes de um intervalo inteiro desde a base | — |
| F23-123 | solicitação cuja espera acabou e recomeçou pela versão anterior | a versão nova volta ao ar | vale o começo da espera atual, nunca o da antiga; nenhum lembrete sai por conta da antiga, nem de uma espera que já acabou | — |
| F23-124 | aviso de sem resposta ou registro de troca já gravado, e a API volta para uma versão deste marco que não conhece esse tipo | alguém abre o sino, as preferências de aviso ou o feed | as três telas abrem com o que conhecem, sem erro; o tipo desconhecido fica de fora e reaparece quando a versão nova volta | Acordu.Api.FunctionalTests/ValorDeVersaoMaisNovaTests › Sino_CategoriaDesconhecida_AbreSemElaNaoAMarcaComoLidaEEstaVoltaDepois, Preferencias_CategoriaDesconhecidaGravada_AbremComAsOutrasEAvisosSaem, Feed_TipoDesconhecido_AbreSemEleEEsteVoltaDepois |
| F23-125 | pessoa que desligou o e-mail do aviso de sem resposta | salva as preferências por uma tela ou versão que não conhece esse aviso | a escolha dela não muda | — |

### Tela, acessibilidade e textos

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F23-105 | pessoa com `solicitacao.editar` e `cliente.ver`, solicitação não encerrada | abre "Trocar contato" | vê os contatos ativos do cliente, com cargo para distinguir homônimos, e o atual; sem nenhum outro ativo, a janela diz isso e leva à ficha do cliente | — |
| F23-106 | janela aberta, contato escolhido | antes de confirmar | diz que o novo verá toda a conversa com o cliente, que recebe um e-mail (ou por que não), e o que o antigo perde | — |
| F23-107 | sem `solicitacao.editar` ou sem `cliente.ver`, solicitação encerrada ou cliente inativo; empresa só leitura | abre a solicitação | a ação não aparece; na só leitura, aparece desabilitada como as outras gravações | — |
| F23-108 | `409` ou falha de rede | confirma a troca | a janela mostra o erro, atualiza o que mudou e dá para tentar de novo; nada diz que trocou | — |
| F23-109 | configuração, opção do contato, situação dos lembretes e janela da troca | a pessoa usa só o teclado ou leitor de tela | faz tudo sem mouse, com foco visível, erros ligados ao campo e resultado anunciado; a situação está em texto, não só em cor | — |
| F23-110 | as mesmas telas, nos temas claro e escuro e em 375 px | a verificação automática de acessibilidade roda | nenhuma violação séria ou crítica, e a página não rola de lado | — |
| F23-111 | ajuda da equipe (Solicitações, Configurações, Clientes) e Novidades | a equipe abre | explicam como ligar, quando sai e quando para o lembrete, o que acontece no fim, como desligar para um contato, e como trocar o contato e o que cada um passa a ver | — |
| F23-112 | ajuda do portal | o contato abre | diz que pode receber lembretes por e-mail quando a solicitação espera por ele, e que responder os encerra | — |
| F23-113 | telas, e-mails, ajuda e novidades do marco | são lidos | nenhum traz o nome do fornecedor escrito fixo (ADR 0017) | — |

## 3. Fora de escopo

- Lembrete para aprovar a entrega (pergunta 1) e para abrir uma entrega formal não lida.
- Fechar, cancelar ou retomar a solicitação sozinho por falta de resposta (pergunta 3).
- Intervalo diferente por cliente, contrato, prioridade ou solicitação; texto do lembrete editável; botão "lembrar agora" (a equipe manda uma mensagem).
- Adiar os lembretes de uma solicitação até uma data combinada com o cliente.
- Juntar num e-mail só os lembretes de várias solicitações do mesmo contato.
- Lembrete por WhatsApp (#184) ou SMS, e lembrar mais de um contato.
- Opção para o contato desligar os outros avisos (recebida, mensagem, aguardando, resolvida).
- Trocar o contato de várias solicitações de uma vez, inclusive ao inativar ou anonimizar; filtrar a fila por contato.
- Deixar uma solicitação sem contato, passá-la para outro cliente, ou trocar o contato de uma encerrada.
- Trocar o autor de mensagens antigas, ou esconder do novo a conversa anterior.
- Pesquisa de satisfação: não existe no produto; o que fica pendente na troca é só a aprovação da entrega.

## 4. Perguntas ao Daniel (G2)

**Decididas pelo Daniel no chat em 31/12/2026 ("Aceitar as 8", com a D1 e a D2 do design): vale a recomendação de cada uma, como está escrita abaixo.** As opções ficam como registro.

1. **O que lembrar.** Recomendo **só a solicitação em "Aguardando cliente"** (F23-12). A resolvida que espera aprovação já fecha sozinha no prazo da empresa, e o e-mail de resolvida diz isso. Opção: (a) mandar também um lembrete antes de a resolvida fechar.
2. **Ligado ou desligado, e com que números.** Recomendo **nascer desligado, com 3 dias úteis e 2 lembretes sugeridos**, e a empresa ajusta de 1 a 30 dias e de 1 a 5 lembretes (F23-19, F23-44). São e-mails em nome do prestador aos clientes dele, então ele escolhe. A consequência é que só usa quem ligar; a Novidade explica como. Opções: (a) nascer ligado para todas, contando do dia em que entrar no ar; (b) ligado só nas empresas novas.
3. **Quando os lembretes acabam sem resposta.** Recomendo **avisar a equipe e deixar a solicitação como está** (F23-39, F23-40): quem decide encerrar é uma pessoa. Também vale quando não há quem lembrar (F23-33). Opções: (a) cancelar sozinha depois de um prazo; (b) não avisar, só mostrar na solicitação.
4. **Contato que não quer lembretes.** Hoje o contato não consegue desligar nenhum aviso. Recomendo **uma opção na ficha do contato, que a equipe desliga quando ele pedir** (F23-34, F23-54). Opções: (a) um link no próprio e-mail, para ele mesmo parar; custa mais, porque abre uma página pública nova; (b) desligar por solicitação, útil para prazo combinado; (c) nenhuma opção: só ligar ou desligar na empresa inteira.
5. **O que cada contato vê depois da troca.** Recomendo **seguir a regra de hoje do portal** (F23-80 a F23-83): o novo vê toda a conversa com o cliente, inclusive o que o antigo escreveu; o antigo deixa de vê-la, a não ser que tenha acesso a "todas do cliente", e os links dele para ela param. A consequência é que o antigo perde também as próprias mensagens. Opções: (a) o antigo continua vendo, sem responder; (b) o novo vê só o que vier depois da troca, o que esconde dele o contexto.
6. **Quem é avisado da troca.** Recomendo **um e-mail só ao novo, sempre** (F23-89 a F23-92): sem ele, a pessoa não sabe que tem algo a responder. O antigo não é avisado, porque muitas vezes já saiu da empresa. Opções: (a) quem troca escolhe na janela se avisa; (b) avisar também o antigo, se estiver ativo; (c) não avisar ninguém.

## 5. Premissas

Assumidas sem pergunta e aprovadas com o G2 (PR #417).

- **Quem troca:** `solicitacao.editar`, sem permissão nova (hoje Dono e Membro), como a troca de contrato. Trocar dá ao novo acesso àquela conversa, embora convidar ao portal e gerar link à mão peçam `portal.gerenciar_acessos`: os avisos de hoje já levam o link ao contato da solicitação.
- **RESOLVIDA pode ser trocada**, para o novo aprovar; o prazo do fechamento não estica.
- **Mensagem da equipe recomeça a contagem e a quantidade** (F23-07): é um pedido novo.
- **Um e-mail por solicitação:** quem tem três esperando recebe três.
- **Resposta parada na triagem não segura o lembrete** (F23-13), porque o remetente não foi confirmado.
- **O registro dos lembretes** (quando e para qual contato, por identificador) fica enquanto a solicitação existir. Lembrete não entra na auditoria nem no feed: aparece na própria solicitação.
- **Política de privacidade sem versão nova:** o lembrete é um aviso de atendimento, já descrito nela, e não coleta dado novo.

# Spec — F22: anonimizar contato a pedido do titular (LGPD)

O **quê** o marco entrega. O **como** fica em [design.md](design.md). Processo: skill `fabrica:processo` §3.2 (plugin `fabrica`) e `docs/processo.md`.

| | |
|---|---|
| **Status** | Em implementação |
| **Data** | 29/12/2026 |
| **Requisitos** | RF-CLI-12, RNF-PRIV-04 (novos, 29/12); RNF-AUD-01 (ajustado, 29/12); RF-CLI-02, RF-CLI-03, RF-CLI-05, RF-CLI-10, RF-AUT-11, RF-AUT-14, RF-EMP-02, RF-EMP-05, RF-POR-08, RF-POR-10, RF-NOT-01, RF-SOL-11, RNF-SEG-01, RNF-SEG-02, RNF-SEG-05, RNF-PRIV-01, RNF-PRIV-03, RNF-OPS-01 (já existentes, tocados) |
| **ADRs** | 0002, 0008, 0015, 0016, 0017, 0020, 0021 |
| **Issue** | #316 |
| **Design** | [design.md](design.md) |

## 1. Objetivo

Quando um contato pede a exclusão dos dados dele, o prestador atende na ficha do cliente: os dados de identificação saem do Acordu, o acesso ao portal acaba e o histórico do trabalho continua, com um nome neutro. Hoje só dá para inativar o contato, e tudo dele fica guardado.

## 2. Cenários de aceite

Termos usados nos cenários:

- **Anonimizar**: apagar nome, e-mail, telefone e cargo do contato, sem volta. O contato continua existindo, inativo, só com o rótulo e a data da anonimização.
- **Rótulo**: "Contato removido N", com N na ordem das anonimizações daquele cliente (pergunta 3).
- **O que ele fez como contato**: o que entrou no nome dele por e-mail ou por link, e também o que entrou pela conta do portal **enquanto a conta era deste contato**, mesmo que o acesso já tenha sido revogado. A distinção importa porque o que entra pela conta mostra hoje o nome **da conta**, não o do cadastro: trocar só o cadastro não o alcança.
- **Conta sem outro uso**: conta do portal que nunca serviu a outra coisa: nem equipe nem contato em outra empresa, nem equipe desta, nem outro contato desta, nem criadora de empresa (pergunta 4). Contato já anonimizado não conta como outra coisa (F22-83), salvo na empresa de demonstração.
- **Só leitura**: empresa VENCIDA ou CANCELADA (RF-EMP-02).
- "Pergunta N" aponta para a seção 4; os cenários seguem a recomendação de cada uma. Rotas, nomes de campo e de erro, textos exatos e a divisão em PRs ficam para o design. O levantamento de cada lugar que guarda dado do contato, com arquivo e coluna, está em [notas/analista.md](notas/analista.md).

### O que é alcançado e o que permanece

| Onde está o dado | O que acontece |
|---|---|
| Cadastro do contato: nome, e-mail, telefone, cargo | apagado na hora |
| Nome em conversas, solicitações, arquivos, movimentos, leituras de entrega, links e portal | vira o rótulo na hora, também no que entrou pela conta |
| Convites, links, vínculo e sessões nesta empresa | deixam de valer na hora; ficam só identificadores, sem nome nem e-mail |
| Conta do portal | sem outro uso, apagada (nome, e-mail, senha, sessões, segundo fator); com outro uso, fica, sem ligação com o contato (pergunta 4) |
| Aviso no sino "Entrega lida… por {nome}" | o nome vira o rótulo na hora (pergunta 7) |
| Itens da triagem mandados pelo e-mail dele | ficam até a equipe tratar ou por 30 dias, com aviso na tela (pergunta 7) |
| Registro de entrada de e-mail (hash do remetente, nomes de anexos recusados) | sai em 7 dias |
| Trilha de auditoria: IP, e e-mail digitado em login recusado | sai em 12 meses, sem o nome do contato na tela (pergunta 7) |
| Texto livre: título, descrição, mensagens, notas, comentários, observações, solução, motivos, e nome e conteúdo de anexos | permanece, com aviso na tela: é o histórico do trabalho, e o Acordu não sabe o que nele é dado pessoal (pergunta 6) |
| Dados do próprio cliente (nome, documento, e-mail, telefone, endereço), mesmo quando o cliente é a pessoa | permanecem, com aviso na tela: editam-se na ficha |
| Outro cadastro da mesma pessoa, na empresa ou fora dela | permanece; os da empresa são avisados na tela (pergunta 5) |
| E-mails já enviados e arquivos já baixados | fora do alcance do Acordu |
| Backups | saem em até 14 dias (pergunta 10) |

### Anonimizar (PR F22b)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F22-01 | contato ativo | a pessoa confirma a anonimização | nome, e-mail, telefone e cargo são apagados do banco; o contato fica inativo, com o rótulo e a data | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_ContatoComDados_ApagadosDoBancoEInativoComRotuloEData |
| F22-02 | contato já inativo | anonimiza | vale como em F22-01, sem reativar antes | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_ContatoComDados_ApagadosDoBancoEInativoComRotuloEData |
| F22-03 | contato de cliente inativo | anonimiza | vale como em F22-01, e o cliente continua inativo | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_ContatoComDados_ApagadosDoBancoEInativoComRotuloEData |
| F22-04 | contato de cliente de exemplo (RF-EMP-05) | anonimiza | funciona como nos outros; apagar os exemplos depois leva o contato junto | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_ContatoDeClienteDeExemplo_FuncionaEApagarOsExemplosOLeva |
| F22-05 | cliente com um contato já anonimizado | anonimiza outro | cada um tem o seu número, que não muda nem é reaproveitado; dá para distinguir os dois na mesma conversa (pergunta 3) | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_UmDepoisDoOutro_CadaUmOSeuNumeroEOColegaNaoMuda |
| F22-06 | cliente com vários contatos | anonimiza um | os outros contatos, os acessos deles e os dados do cliente não mudam | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_UmDepoisDoOutro_CadaUmOSeuNumeroEOColegaNaoMuda |
| F22-07 | contato já anonimizado | anonimiza de novo | nada muda: mesmo rótulo e data, e nenhum registro novo na trilha | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_JaAnonimizado_200ComOMesmoESemGravar; Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_JaAnonimizadoEmEmpresaSoLeitura_200SemGravar |
| F22-08 | contato já anonimizado | alguém tenta editar, reativar, convidar ao portal, emitir link ou escolhê-lo numa solicitação | recusado, e nada é gravado | Acordu.Api.FunctionalTests/AnonimizarContatoTests › UsarOContato_JaAnonimizado_RecusadoSemGravar; Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › Triagem_EscolherOContatoAnonimizado_400SemGravar |
| F22-09 | falha no meio da anonimização | — | nada é gravado: os dados, o acesso e a conta ficam como estavam | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_FalhaNoMeioDaGravacao_NadaGravadoNemNoLog |

### Histórico com o nome neutro (PR F22a)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F22-10 | solicitação em que ele é o contato | a equipe abre o detalhe | o contato aparece com o rótulo; número, datas, status, SLA, horas e contrato não mudam | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Detalhe_ContatoAnonimizado_SoOContatoMudaParaORotulo |
| F22-11 | mensagens dele por e-mail e por link | a equipe abre a conversa | aparecem com o rótulo, com o texto, os anexos, o canal e a data de antes | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Conversa_PorContaLinkEEmail_RotuloNoAutorEORestoIgual |
| F22-12 | mensagens dele pela conta do portal, com o nome da conta diferente do nome do cadastro | a equipe abre a conversa | aparecem com o rótulo; nenhum dos dois nomes aparece | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Conversa_PorContaLinkEEmail_RotuloNoAutorEORestoIgual; Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Conversa_MesmaContaEmOutraEmpresa_LaContinuaComONome; Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › TodasAsLeituras_ContatoAnonimizado_NenhumaTemONomeNemOIdDaConta; Acordu.Infrastructure.IntegrationTests/AnonimizacaoDeContatoTests › DeAutoresAsync_FronteirasDoPeriodo_ContatoOuContaConformeOUltimoAceite |
| F22-13 | contato com o acesso ao portal revogado antes da anonimização | a equipe abre a conversa antiga | as mensagens que ele mandou pela conta também aparecem com o rótulo | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Conversa_AcessoRevogadoAntes_RotuloTambemNasMensagensDaConta |
| F22-14 | conta que foi de dois contatos do mesmo cliente, um depois do outro | anonimiza o primeiro | só as mensagens do período do primeiro mostram o rótulo; as do segundo continuam com o nome | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Conversa_ContaDeDoisContatosUmDepoisDoOutro_SoOPeriodoDoPrimeiroTemORotulo; Acordu.Infrastructure.IntegrationTests/AnonimizacaoDeContatoTests › DeAutoresAsync_FronteirasDoPeriodo_ContatoOuContaConformeOUltimoAceite |
| F22-15 | arquivos e movimentos da ficha, e o feed de atividade | a equipe abre | o que ele fez como contato aparece com o rótulo | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › ArquivosEFeed_ContatoAnonimizado_RotuloNoQueEleFez |
| F22-16 | entrega formal lida por ele e por um colega | a equipe abre a conversa e as leituras | a leitura dele aparece com o rótulo; datas, via e situação "lida" não mudam, nem as leituras do colega (F17-50) | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Entrega_LidaPorEleEPorUmColega_SoONomeDeleMuda |
| F22-17 | aviso "Entrega lida… por {nome}" já no sino | quem o recebeu abre o sino | o nome no aviso é o rótulo; lido ou não lido, data e link não mudam (pergunta 7) | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Sino_EntregaLidaPorEle_RotuloNoTituloEORestoIgual |
| F22-18 | colega do mesmo cliente com acesso ao portal | abre uma conversa com mensagens dele | vê o rótulo no lugar do nome, e nada diz quando, por quem nem por que foi anonimizado; nenhum item interno aparece | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Portal_ColegaAbreAConversa_RotuloSemQuandoNemPorQuemENadaInterno |
| F22-19 | texto de mensagem ou nome de anexo que cita o nome dele | anonimiza | o texto e o arquivo não mudam (pergunta 6) | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Conversa_PorContaLinkEEmail_RotuloNoAutorEORestoIgual |
| F22-79 | aviso "Entrega lida…" criado antes deste marco, ou pela versão anterior durante o deploy, com o nome já gravado no título | o contato é anonimizado e quem o recebeu abre o sino | o aviso mostra só o rótulo, uma vez, sem o nome antigo | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Sino_ArquivoComPorNoNome_ArquivoInteiroEQuemLeuUmaVez; Acordu.Infrastructure.IntegrationTests/AnonimizacaoDeContatoTests › Migration_BancoComAvisosAntigos_TituloSemONomeEBancoServeAVersaoAnterior; Acordu.Infrastructure.IntegrationTests/AnonimizacaoDeContatoTests › ListarAsync_AvisoDeEntregaQueSumiu_SoEntregaLida |
| F22-80 | aviso, antigo ou novo, de um arquivo cujo nome contém ", por " | quem o recebeu abre o sino, com o contato anonimizado ou não | o nome do arquivo aparece inteiro, e quem leu (nome ou rótulo) aparece uma vez só | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Sino_ArquivoComPorNoNome_ArquivoInteiroEQuemLeuUmaVez; Acordu.Infrastructure.IntegrationTests/AnonimizacaoDeContatoTests › Migration_BancoComAvisosAntigos_TituloSemONomeEBancoServeAVersaoAnterior |

### Portal, links e conta (PRs F22b e F22c)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F22-20 | contato com a sessão do portal aberta | é anonimizado | a requisição seguinte dele é recusada, e a sessão não se renova | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_ComSessaoNoPortal_RecusadaNaRequisicaoSeguinteESemRenovar; Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_ContaComAcessoEmOutraEmpresa_ConviteAceitoNaoReabreELaNadaMuda |
| F22-21 | contato com links de solicitação válidos, um deles aberto | é anonimizado | nenhum link abre mais, e a sessão de link aberta é recusada na requisição seguinte | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_ComLinks_NenhumAbreEASessaoDeLinkCai |
| F22-22 | contato com convite do portal pendente | alguém abre o convite | recebe a mesma recusa do convite vencido | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_ComConvitePendente_MesmaRecusaDoVencido; Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_ContaComAcessoEmOutraEmpresa_ConviteAceitoNaoReabreELaNadaMuda |
| F22-23 | conta sem outro uso | o contato é anonimizado | a conta é apagada com senha, sessões e segundo fator; entrar com aquele e-mail dá a mesma recusa de e-mail sem conta (pergunta 4) | Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ContaSemOutroUso_ApagadaComTudoEOLoginRespondeComoEmailSemConta; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ContatoQueUsouDuasContas_AsDuasApagadas; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › UsarAConta_ComAAnonimizacaoAGravar_EsperaENaoDeixaNadaDela; Acordu.Infrastructure.IntegrationTests/TabelasDaContaTests › ColunasDeIdentificador_TodasClassificadas_NumaListaSo |
| F22-24 | conta sem outro uso, com o acesso já revogado antes | o contato é anonimizado | a conta também é apagada (pergunta 4) | Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ContaSemOutroUso_ApagadaComTudoEOLoginRespondeComoEmailSemConta |
| F22-25 | conta com vínculo de equipe ou de contato em outra empresa | o contato é anonimizado | a conta, o nome, o e-mail e as sessões na outra empresa não mudam; só o acesso a esta acaba | Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ContaComVinculoEmOutraEmpresa_SoOAcessoAEstaAcaba; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ContaComOutroUso_Fica; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › IndicarParaADemonstracao_ComAAnonimizacaoAEsperar_AContaFica |
| F22-26 | conta que já foi da equipe desta empresa, ou de contato ainda não anonimizado de outro cliente dela | o contato é anonimizado | a conta fica, e o que ela fez nesses outros papéis (horas, tarefas, comentários, mensagens no outro cliente) continua com o nome | Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ContaQueJaTeveOutrosPapeisNaEmpresa_OQueFezNelesContinuaComONome; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ContaComOutroUso_Fica |
| F22-27 | contato que nunca teve acesso, com o e-mail igual ao de uma conta existente | é anonimizado | a conta não é tocada | Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_SemAcessoComOEmailDeUmaConta_AContaNaoETocada |
| F22-28 | conta que fica porque tem uso em outra empresa | a pessoa anonimiza | a tela, a resposta e a trilha são iguais às da conta apagada: nada revela que há vínculo em outra empresa (RNF-SEG-01) | Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ContaApagadaOuNao_RespostaTrilhaELogIguais; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ContaApagada_NenhumaLinhaDoConsoleFalaDaTabelaDeContas; Acordu.Api.FunctionalTests/ComposicaoLogsTests › AddLogsAcordu_ComJson_ConsoleSemOsComandosDoEfEComALinhaDaAnonimizacao |
| F22-29 | conta sem outro uso que aceita um convite de outra empresa no mesmo instante | os dois terminam | ou a conta fica, com o vínculo novo, ou o aceite é recusado; nunca há vínculo sem conta | Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ConviteDeOutraEmpresaNoMesmoInstante_ContaComVinculoOuAceiteRecusado; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_ConviteDeEquipeDeOutraEmpresaNoMesmoInstante_ContaComVinculoOuAceiteRecusado; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_JuntoDeLoginERedefinicaoEAceite_Nunca500NemNadaOrfao |
| F22-83 | conta usada só por contatos, desta empresa ou de outra, todos já anonimizados menos este | o contato é anonimizado | a conta é apagada, também se o acesso ao outro acabou há pouco; o histórico de cada um continua com o seu rótulo, e nada diz a esta empresa que havia o outro (pergunta 4; decidido no chat em 30/12). Exceção: se o outro foi contato na empresa de demonstração, a conta fica | Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_OOutroContatoDaContaJaAnonimizado_ContaApagadaECadaUmComOSeuRotulo; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_OOutroContatoInativoOuComMaisUmUso_AContaFica; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_OsDoisContatosDaContaAoMesmoTempo_AsDuasValemEAContaSai; Acordu.Api.FunctionalTests/ContaDoContatoAnonimizadoTests › Anonimizar_FoiIndicadaNaDemonstracaoOndeTambemFoiContatoAnonimizado_AContaFica; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_DoisContatosDaMesmaContaEmEmpresasDiferentes_ContaApagadaNaUltimaLinha |

### Avisos, e-mail e solicitações em aberto (PR F22b)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F22-30 | solicitação aberta em que ele é o contato | é anonimizado | a solicitação continua no mesmo status e segue pela equipe (pergunta 8) | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › Solicitacao_ContatoAnonimizado_SeguePelaEquipeSemAvisarNinguem; Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › Solicitacao_ContatoAnonimizado_ColegaRespondeEAResolvidaFechaSozinha |
| F22-31 | a mesma solicitação | a equipe responde, aguarda o cliente ou resolve | nenhum e-mail sai para ele, e a ação da equipe funciona | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › Solicitacao_ContatoAnonimizado_SeguePelaEquipeSemAvisarNinguem |
| F22-32 | aviso a ele ainda na fila de envio | é anonimizado antes do envio | o aviso não sai, e nenhum link novo é emitido | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › Aviso_NaFilaQuandoOContatoEAnonimizado_NaoSaiENenhumLinkNovo |
| F22-33 | contato anonimizado | manda um e-mail novo ao endereço de entrada | vai à triagem como remetente desconhecido, sem ligação com o histórico | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › Email_DoContatoAnonimizado_VaiATriagemENaoEntraNaConversa |
| F22-34 | contato anonimizado | responde a um aviso antigo de uma solicitação | não entra na conversa: vai à triagem como resposta de quem não é contato | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › Email_DoContatoAnonimizado_VaiATriagemENaoEntraNaConversa |
| F22-35 | itens da triagem mandados pelo e-mail dele antes | é anonimizado | continuam na triagem até serem tratados ou por 30 dias do recebimento (pergunta 7) | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › Triagem_ItensDeAntesDaAnonimizacao_FicamAteTratarOuTrintaDias |

### Mesmo e-mail depois (PR F22b)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F22-36 | contato anonimizado | alguém cadastra um contato com o mesmo e-mail no mesmo cliente, à mão, pela triagem ou pela importação | é aceito como contato novo; o anonimizado e o histórico dele não mudam | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › CadastrarOMesmoEmail_DepoisDeAnonimizar_ContatoNovoEOAntigoNaoMuda |
| F22-37 | o contato novo ganha acesso ao portal, com conta nova ou com a conta que ficou (F22-25) | a equipe ou o portal abre as conversas antigas | elas continuam com o rótulo | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › ContatoNovo_ComAcessoAoPortal_ConversaAntigaComORotuloEForaDoAlcanceDele |
| F22-38 | o contato novo, com escopo "só as próprias" | abre o portal | não vê as solicitações do anonimizado | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › ContatoNovo_ComAcessoAoPortal_ConversaAntigaComORotuloEForaDoAlcanceDele |
| F22-39 | a mesma pessoa é contato de outro cliente da empresa | anonimiza num deles | o outro cadastro e o acesso dele não mudam (pergunta 5) | Acordu.Api.FunctionalTests/AnonimizarContatoEmailsTests › Anonimizar_MesmaPessoaEmOutroCliente_OOutroCadastroEOAcessoDeleNaoMudam |

### Permissão, isolamento e concorrência (PRs F22b e F22d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F22-40 | Leitor (sem `cliente.gerenciar`) | anonimiza | `403`, e nada muda (pergunta 1) | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_LeitorOuContatoDoPortal_403SemMudarNada |
| F22-41 | contato do portal (conta ou link) | chama a rota | `403`, como em toda rota interna | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_LeitorOuContatoDoPortal_403SemMudarNada |
| F22-42 | cliente ou contato de outra empresa, ou contato de outro cliente | anonimiza | `404`, igual ao inexistente, e nada muda | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_DeOutraEmpresaOuDeOutroCliente_404IgualAoInexistente |
| F22-43 | empresa só leitura | anonimiza | `422 empresa-somente-leitura`, e nada muda, nem o acesso nem a conta (pergunta 9) | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_EmpresaSoLeitura_422SemMudarNemOAcesso |
| F22-44 | ficha aberta antes de outra pessoa mudar o cliente | anonimiza com a versão velha (`If-Match`) | `409`, e nada muda | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_VersaoVelhaOuMalformada_RecusadoSemMudarNadaEAAtualPassa; Acordu.Infrastructure.IntegrationTests/PersistenciaTests › ControleVersao_SoAFilhaMudou_VersaoVelhaDisputaEAAtualGravaMudandoARaiz |
| F22-45 | versão malformada no `If-Match` | anonimiza | `400` com `errors`, e nada muda | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_VersaoVelhaOuMalformada_RecusadoSemMudarNadaEAAtualPassa |
| F22-46 | duas pessoas anonimizam o mesmo contato ao mesmo tempo | as duas terminam | o contato fica anonimizado uma vez, com um rótulo e um registro na trilha | Acordu.Api.FunctionalTests/AnonimizarContatoSimultaneoTests › Anonimizar_OMesmoContatoNoMeio_409EUmRotuloUmaTrilhaEUmaLinhaDeLog; Acordu.Api.FunctionalTests/AnonimizarContatoSimultaneoTests › Anonimizar_OMesmoContatoComContaVariasVezesJuntas_UmaSoVale |
| F22-47 | dois contatos do mesmo cliente anonimizados ao mesmo tempo | os dois terminam | os rótulos são diferentes; se um for recusado com `409`, dá para tentar de novo | Acordu.Api.FunctionalTests/AnonimizarContatoSimultaneoTests › Anonimizar_OutroContatoDoClienteNoMeio_409EDeNovoGanhaOProximoNumero; Acordu.Api.FunctionalTests/AnonimizarContatoSimultaneoTests › Anonimizar_VariosContatosDoClienteJuntos_Nunca500ENumerosDiferentes |
| F22-48 | edição, reativação ou aceite de convite do contato começado antes e gravado depois da anonimização | termina | é recusado: os dados apagados e o acesso nunca voltam | Acordu.Api.FunctionalTests/AnonimizarContatoSimultaneoTests › GravarContato_AnonimizadoNoMeio_409ENemOsDadosNemOAcessoVoltam; Acordu.Api.FunctionalTests/AnonimizarContatoSimultaneoTests › Anonimizar_ConviteAceitoNoMeio_409EDeNovoCortaOAcessoNovo; Acordu.Api.FunctionalTests/AnonimizarContatoSimultaneoTests › Anonimizar_JuntoDeRevogarInativarERenovar_Nunca500EOAcessoNaoVolta |
| F22-49 | mensagem dele, pelo portal ou por e-mail, ou conversão da triagem no nome dele, em andamento no mesmo instante | termina | ou não entra, ou entra com o rótulo; nunca com o nome, nem reabre o acesso | Acordu.Api.FunctionalTests/AnonimizarContatoSimultaneoTests › EnviarMensagem_AnonimizadoNoMeio_EntraComORotuloESemReabrirOAcesso |
| F22-75 | pessoa sem `cliente.gerenciar` | pede a prévia da confirmação (contagens e outros cadastros, F22-56 a F22-58) | `403`, sem nenhum desses dados | — |
| F22-76 | contato do portal (conta ou link) | pede a prévia | `403` | — |
| F22-77 | cliente ou contato de outra empresa, contato de outro cliente, ou inexistente | pede a prévia | `404`, igual nos três casos | — |
| F22-78 | pessoa com a permissão, também em empresa só leitura | pede a prévia e não confirma | recebe os dados, e nada é gravado: nem no contato, nem no acesso, nem na trilha | — |

### Trilha e registros (PRs F22a e F22b)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F22-50 | contato anonimizado | o Dono abre a auditoria | há um registro com quem, quando e o cliente, e só identificadores do contato: nem nome, nem e-mail, nem telefone, nem cargo, nem o que aconteceu com a conta | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Auditoria_ContatoAnonimizado_UmRegistroSoComIdentificadores |
| F22-51 | registros antigos da trilha com ações que ele fez como contato (ex.: login no portal) | o Dono abre ou exporta a auditoria | o nome dele não aparece; IP e data ficam até os 12 meses (pergunta 7) | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Auditoria_ListaECsv_SemNomeNemIdDaContaNoPeriodoDoContato; Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › TodasAsLeituras_ContatoAnonimizado_NenhumaTemONomeNemOIdDaConta |
| F22-52 | anonimização feita, recusada ou com falha | olha o log da API | não há nome, e-mail, telefone nem cargo (RNF-OPS-01) | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Log_FeitaRepetidaERecusada_UmaLinhaComOsSeisCamposESemDadoPessoal; Acordu.Api.FunctionalTests/AnonimizarContatoTests › Anonimizar_FalhaNoMeioDaGravacao_NadaGravadoNemNoLog |
| F22-81 | registro antigo cujo alvo é a própria conta (ex.: código de recuperação usado no portal) | o Dono abre ou exporta a auditoria | nem quem agiu nem o item trazem o Id da conta, e nada ali o liga ao rótulo; a ação e a data continuam | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Auditoria_ListaECsv_SemNomeNemIdDaContaNoPeriodoDoContato; Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › TodasAsLeituras_ContatoAnonimizado_NenhumaTemONomeNemOIdDaConta |
| F22-82 | conta que ficou, com registros do período do contato e de outro papel nesta empresa | alguém filtra a auditoria (por quem agiu ou pelo item) ou o feed de atividade (por pessoa) pelo Id da conta | nenhum registro do período do contato aparece; os do outro papel aparecem, com o nome | Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Filtros_PeloIdDaConta_SoOPeriodoDaEquipeComONome; Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Filtros_ContaQueFoiDaEquipeAntesDoContato_OPeriodoDaEquipeContinuaComONome; Acordu.Api.FunctionalTests/HistoricoDoContatoAnonimizadoTests › Filtros_DoisContatosComOMesmoRotuloEOutraEmpresa_CadaUmSoOSeuPeriodo |

### Tela (PR F22d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F22-53 | pessoa com `cliente.gerenciar` | abre os contatos, ativos e inativos, também de cliente inativo | vê "Anonimizar" em cada contato ainda não anonimizado; sem a permissão, não vê | — |
| F22-54 | a pessoa escolhe "Anonimizar" | a confirmação abre | diz que não tem volta, o que é apagado, que o acesso ao portal acaba (e que a conta dele sai se não tiver outro uso, sem dizer se tem) e o que permanece: texto livre, anexos, dados do cliente, o registro de auditoria, com o IP, por até 12 meses, e backups por até 14 dias | — |
| F22-55 | confirmação aberta | a pessoa ainda não digitou o nome do contato | não dá para confirmar; digitado, sem diferenciar maiúsculas, acentos e espaços nas pontas, dá (pergunta 2) | — |
| F22-56 | contato com solicitações em aberto | a confirmação abre | diz quantas são e que ele deixa de receber avisos delas (pergunta 8) | — |
| F22-57 | há itens na triagem mandados pelo e-mail dele | a confirmação abre | diz quantos são, e leva à triagem quem pode vê-la (pergunta 7) | — |
| F22-58 | a mesma empresa tem outro contato, ativo ou inativo, com o mesmo e-mail | a confirmação abre | diz em que clientes ele está e que cada um se anonimiza à parte; cadastro em outra empresa nunca aparece (pergunta 5) | — |
| F22-59 | anonimização concluída | a ficha atualiza | o contato está entre os inativos, com o rótulo e "Anonimizado em DD/MM/AAAA", sem e-mail, telefone nem ação; o aviso de sucesso não repete o nome | — |
| F22-60 | `409` ou falha de rede | a pessoa confirma | a janela mostra o erro e dá para tentar de novo; nada diz que foi anonimizado | — |
| F22-61 | empresa só leitura | abre a ficha | "Anonimizar" está desabilitado como as outras gravações (pergunta 9) | — |
| F22-62 | pessoa só com o teclado ou com leitor de tela | abre, preenche e confirma | faz tudo sem mouse; o que é apagado, o que permanece e o resultado são anunciados | — |
| F22-63 | confirmação e ficha, nos temas claro e escuro e em 375 px | a verificação automática de acessibilidade roda | nenhuma violação séria ou crítica, e a página não rola de lado | — |

### Textos e restauração (PRs F22b, F22c e F22d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F22-64 | política de privacidade | sai a versão nova | diz o que a anonimização apaga, o que acontece com a conta do portal e o que permanece e por quanto tempo, sem confundir com inativar (pergunta 11) | — |
| F22-65 | ajuda de Clientes e novidades | a equipe abre | explicam a diferença entre inativar e anonimizar, o que permanece e que não tem volta, sem o nome do fornecedor (ADR 0017) | — |
| F22-66 | banco restaurado de um backup anterior a uma anonimização | quem opera segue o guia de restauração | o guia manda refazer as anonimizações posteriores à cópia antes de reabrir o acesso, e diz onde achar os identificadores delas (pergunta 10) | Manual (30/12/2026): conferência do texto do guia ("Restore em produção", setup-infra) contra o comando, o formatador do log e a imagem; ensaio de ponta a ponta à mão pelo desenvolvedor num Postgres 17 local (notas/desenvolvedor-F22c.md). Neon, R2 e `gcloud logging read` contra o log real não foram ensaiados |
| F22-67 | anonimização concluída | — | fica, fora do banco, um registro só com identificadores (empresa, cliente, contato e quem fez), o número do rótulo e o instante, sem dado pessoal; ele sobrevive à restauração do banco e dura mais que o backup mais antigo | Acordu.Api.FunctionalTests/AnonimizarContatoTests › Log_FeitaRepetidaERecusada_UmaLinhaComOsSeisCamposESemDadoPessoal (a retenção do log maior que a do backup é aceite manual: conferida no console em 30/12/2026, `_Default` com 30 dias, contra 14 do backup) |
| F22-68 | cópia restaurada em que o contato ainda não estava anonimizado | quem opera refaz com esse registro | os dados são apagados de novo, com o mesmo rótulo e a mesma data; a trilha tem um registro, com o autor e o instante originais | Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_CopiaRestauradaDeAntesDaAnonimizacao_IgualAPrimeiraVez; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_MuitasLinhasRepetidasEForaDeOrdem_CadaUmaRefeitaUmaVezComOSeuNumero; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_ContatoComAcesso_NadaNaOutboxNemNoFeed; Acordu.Infrastructure.IntegrationTests/LinhaDeAnonimizacaoTests › Ler_OQueORegistroEscreve_VoltaIgual |
| F22-69 | a mesma cópia, com o acesso, os links e a conta do contato de volta | quem opera refaz | acesso, convites, links e sessões deixam de valer, e a conta sem outro uso é apagada, como na primeira vez (F22-20 a F22-26) | Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_CopiaRestauradaDeAntesDaAnonimizacao_IgualAPrimeiraVez; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_ContaComUsoEmOutraEmpresa_FicaECortaSoOAcessoDaqui; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_ContaDeOperador_SoFicaPelaLista |
| F22-70 | anonimizações já refeitas, ou que já estavam na cópia | quem opera refaz de novo | nada muda, nem na trilha | Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_CopiaRestauradaDeAntesDaAnonimizacao_IgualAPrimeiraVez; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_JaEstavaNaCopia_NadaMudaNemNaTrilha; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_MuitasLinhasRepetidasEForaDeOrdem_CadaUmaRefeitaUmaVezComOSeuNumero |
| F22-71 | registro de empresa, cliente ou contato que não existe na cópia, junto de outros que existem | quem opera refaz | os que existem são refeitos; o que falta é informado pelo identificador; a saída e o log não têm dado pessoal | Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_InexistentesEMalformadasNoMeio_AsOutrasSaoRefeitasEASaidaNaoTemDadoPessoal; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_FalhaNoBancoNumaLinha_AsOutrasSaoRefeitasECodigoUm; Acordu.Infrastructure.IntegrationTests/LinhaDeAnonimizacaoTests › Ler_ForaDoFormato_Nulo |
| F22-72 | a API no ar | qualquer pessoa, com ou sem sessão (Dono, contato do portal, operador) ou com o token dos jobs, procura uma rota ou tela para refazer | não existe: a lista de rotas da API não tem nenhuma, e um caminho com esse nome responde `404`; refazer só roda pelo comando de manutenção, que sem a connection string do banco termina com erro e não muda nada | Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Rotas_QualquerPessoaOuOTokenDosJobs_NenhumaRefaz; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_UsoOuConfiguracaoErrados_CodigoDoisSemMudarNada; Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_PeloBinarioSoComAsDuasVariaveis_RefazETermina; Acordu.ArchitectureTests/ReposicaoDeAnonimizacoesTests › RefazerAnonimizacoes_SoOComandoUsa |
| F22-73 | empresa só leitura na cópia restaurada | quem opera refaz | é refeito também nela: é ação do sistema, não da empresa (pergunta 10); a empresa continua só leitura, e F22-43 continua valendo para a equipe | Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_EmpresaSoLeitura_RefeitaEAEmpresaContinuaSoLeituraParaAEquipe; Acordu.Infrastructure.IntegrationTests/GuardaSomenteLeituraTests › SaveChanges_ContatoAnonimizadoNoEscopoDaReposicao_GravaNaEmpresaSoLeitura; Acordu.Infrastructure.IntegrationTests/GuardaSomenteLeituraTests › SaveChanges_ForaDaReposicaoDeAnonimizacoes_RecusaTudo; Acordu.ArchitectureTests/ReposicaoDeAnonimizacoesTests › PermitirReposicaoDeAnonimizacoes_SoAReposicaoChama |
| F22-74 | dois contatos do mesmo cliente anonimizados depois da cópia, o primeiro também cadastrado depois dela | quem opera refaz | o segundo volta com o número dele, mesmo sem o primeiro existir | Acordu.Api.FunctionalTests/RefazerAnonimizacoesTests › Refazer_OPrimeiroNaoExisteNaCopia_OSegundoVoltaComONumeroDele |

## 3. Fora de escopo

- Trocar o contato de uma solicitação existente: não existe hoje nem para o contato inativado; é função própria (pergunta 8).
- Procurar, trocar ou apagar dado pessoal em texto livre e em anexos, e editar ou apagar mensagem (pergunta 6).
- Anonimizar o cliente inteiro, inclusive a pessoa física que é o próprio cliente: envolve contratos e documento, com regras de guarda próprias. Os dados dele se editam na ficha.
- Anonimizar pessoa da equipe, e apagar a conta a pedido de quem a usa: aí o fornecedor é o controlador.
- Pedido feito pelo próprio contato no portal, controle de prazo do pedido e resposta automática a ele: quem responde ao titular é o prestador.
- Exportar os dados de um contato (acesso e portabilidade).
- Anonimizar vários contatos de uma vez, ou sozinho depois de um tempo inativo.
- Impedir que o mesmo e-mail seja cadastrado de novo: exigiria guardar o e-mail.
- Unir contatos: a função não existe.
- Mudar os prazos de expurgo de hoje, e apagar e-mails já enviados.

## 4. Perguntas ao Daniel (G2)

**Decididas pelo Daniel no chat em 29/12/2026 ("Aceitar as 13", com a D1 e a D2 do design): vale a recomendação de cada uma, como está escrita abaixo.** As opções ficam como registro.

1. **Quem pode.** Recomendo **`cliente.gerenciar`, sem permissão nova** (F22-40; hoje Dono e Membro): é a de inativar o contato, que já corta o acesso ao portal, e a trilha diz quem fez. A consequência é que quem a tem, hoje também o Membro, passa a poder apagar de vez a conta do portal do contato (pergunta 4), o que inativar não faz: inativar corta o acesso e a conta fica. Opções: (a) só o Dono, com permissão nova; (b) exigir também `portal.gerenciar_acessos`.
2. **Confirmação.** Recomendo **digitar o nome do contato** (F22-55): os contatos ficam lado a lado na lista, e anonimizar o errado não tem volta. Opção: (a) só o botão vermelho, como nas outras ações sem volta.
3. **Rótulo.** Recomendo **"Contato removido N", numerado por cliente, igual na equipe e no portal** (F22-05, F22-18): distingue dois na mesma conversa e não conta aos colegas que houve um pedido de LGPD. Opções: (a) "Contato anonimizado N"; (b) sem número, e dois anonimizados se confundem.
4. **Conta do portal sem outro uso.** Recomendo **apagar** (F22-23, F22-24): sem o acesso ela não serve para nada, e guardaria o nome e o e-mail de quem pediu a exclusão. A issue já define que a conta com vínculo em outra empresa fica. Opção: (a) a conta sempre fica, e o titular pede a exclusão ao fornecedor. **Complemento de 30/12** ("Apagar a conta"): contato já anonimizado não conta como outro uso (F22-83).
5. **A mesma pessoa em outro cliente da empresa.** Recomendo **um cadastro por vez, com aviso de onde estão os outros** (F22-39, F22-58): o mesmo e-mail pode ser uma caixa compartilhada. Opção: (a) oferecer anonimizar todos os de mesmo e-mail juntos.
6. **Texto livre e anexos.** Recomendo **não mexer e avisar na confirmação** (F22-19, F22-54): trocar nomes sozinho erra (homônimos, apelidos, assinaturas) e mudaria o registro do trabalho. A consequência é que o prestador responde pelo que ficar escrito, e hoje não há como editar uma mensagem. Opções: (a) trocar automaticamente o nome e o e-mail exatos nos textos; (b) apagar também as mensagens e os anexos que ele enviou, o que perde histórico.
7. **Cópias com prazo.** Recomendo **trocar o nome nos avisos do sino na hora** (F22-17), **só avisar dos itens da triagem** (F22-35, F22-57), que podem ser um pedido ainda não atendido, e **deixar IP e e-mail da trilha saírem nos 12 meses** (F22-51; ADR 0008), que servem à segurança. Opções: (a) deixar o sino sair em 90 dias; (b) apagar os itens da triagem junto; (c) apagar também o IP dele da trilha, o que pede emenda ao ADR 0008.
8. **Solicitações em aberto.** Recomendo **permitir e avisar quantas são** (F22-30, F22-56): o pedido do titular não deve esperar o fim do trabalho. A consequência é que ninguém do cliente recebe os avisos delas. Só um colega com acesso a "todas do cliente", ou a quem a equipe mande um link da solicitação, ainda pode responder, aprovar ou reprovar. Sem ele, a que está aguardando o cliente fica com o prazo de resolução pausado até a equipe retomar, resolver ou cancelar, e a resolvida fecha sozinha no prazo da empresa, sem contestação (só a equipe pode reabri-la antes disso). Trocar o contato de uma solicitação ficou na #411. Opções: (a) recusar enquanto houver solicitação aberta; (b) incluir a troca de contato neste marco, com cerca de um PR a mais.
9. **Empresa só leitura.** Recomendo **recusar, como toda gravação** (F22-43): a empresa inteira é apagada em 30 dias (RF-EMP-03) ou volta a gravar. Isso vale para o pedido da equipe; refazer depois de uma restauração está na pergunta 10. Opção: (a) permitir como exceção, porque é direito do titular; pede emenda ao ADR 0015.
10. **Backups.** Recomendo **avisar dos 14 dias na confirmação e pôr no guia de restauração o passo de refazer as anonimizações** (F22-54, F22-66): sem ele, uma restauração traria os dados de volta. Para isso, cada anonimização deixa fora do banco um registro sem dado pessoal (F22-67), e **refazer vale também na empresa só leitura** (F22-73): é o sistema repondo o que já foi feito, não uma gravação da empresa, e recusar deixaria os dados de volta. Opções: (a) só avisar; (b) refazer, menos nas empresas só leitura, onde os dados ficariam até o expurgo ou a reativação.
11. **Política de privacidade.** Hoje ela diz que o contato "excluído" tem o nome e o e-mail retirados das conversas, o que ainda não acontece. Recomendo **corrigir neste marco, com versão nova** (F22-64): os textos ainda não estão publicados, então ninguém recebe o "ciente" por isso. Opção: (a) deixar para a revisão da #194.

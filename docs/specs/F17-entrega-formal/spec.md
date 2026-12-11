# Spec — F17: entrega formal de documento com confirmação de leitura

O **quê** o marco entrega. O **como** fica em [design.md](design.md). Processo: skill `fabrica:processo` §3.2 (plugin `fabrica`) e `docs/processo.md`.

| | |
|---|---|
| **Status** | Aprovada |
| **Data** | 10/12/2026 |
| **Requisitos** | RF-POR-10 (novo, 10/12); RF-SOL-06, RF-SOL-13, RF-POR-04, RF-POR-06, RF-POR-08, RF-NOT-03, RF-NOT-04, RF-USR-03, RF-EMP-02, RF-EMP-03, RF-EMP-05, RF-NEB-02, RF-COL-03, RNF-SEG-01, RNF-SEG-02, RNF-SEG-03, RNF-SEG-05, RNF-SEG-06, RNF-SEG-07, RNF-AUD-01, RNF-PRIV-01, RNF-DES-01, RNF-LOC-01, RNF-OPS-01 (já existentes, tocados) |
| **ADRs** | 0002, 0007, 0008, 0015, 0017 |
| **Issue** | #207 |
| **Design** | [design.md](design.md) |

## 1. Objetivo

A equipe do prestador marca, na conversa da solicitação, um arquivo enviado ao cliente como **entrega formal** e passa a saber se e quando cada contato do cliente abriu esse arquivo, pelo portal ou pelo link da solicitação: vê a situação de cada entrega, é avisada na primeira leitura e encontra de uma vez as solicitações com entrega ainda não lida.

## 2. Cenários de aceite

Termos usados nos cenários:

- **Anexo da equipe enviado ao cliente**: anexo de uma interação EXTERNA cujo autor é da equipe (RF-SOL-06). Anexo de nota INTERNA, anexo enviado pelo contato (portal ou e-mail) e anexo de comentário de tarefa não são enviados ao cliente pela equipe e nunca viram entrega.
- **Entrega** (entrega formal): um anexo da equipe enviado ao cliente que alguém da equipe marcou como entrega. A marca é por anexo: numa mesma mensagem, um arquivo pode ser entrega e outro não.
- **Marcar** e **desmarcar**: ações da equipe sobre o anexo, com a mesma permissão de responder ao cliente (`solicitacao.comentar`). Marcar pode ser ao enviar a resposta ou depois (pergunta 1).
- **Conversa aberta**: solicitação que não está FECHADA nem CANCELADA (RF-SOL-13); a RESOLVIDA continua aberta.
- **Leitura**: o pedido do arquivo de uma entrega por um contato do cliente pelo portal, com conta ou pela sessão do link da solicitação (RF-POR-08), que o portal atende (hoje, a liberação da URL de download, RNF-SEG-07). Abrir e baixar são o mesmo pedido: o portal sempre entrega o arquivo para baixar. O Acordu não tem como saber se a pessoa leu o conteúdo; "lida" quer dizer que o arquivo foi pedido e liberado (pergunta 2). Pedido negado não é leitura. A equipe baixando o arquivo nunca é leitura.
- **Quem leu**: na conta do portal, o contato ligado a ela; na sessão de link, o contato do link (pergunta 3).
- **Situação** da entrega: **não lida** (nenhuma leitura) ou **lida** (ao menos uma), com a data e a hora da primeira leitura e quem a fez.
- **Só leitura**: empresa VENCIDA ou CANCELADA (RF-EMP-02).
- "Pergunta N" aponta para a seção 4; enquanto o G2 não decide, os cenários seguem a recomendação. Rotas, nomes de campo, nomes dos erros novos, tabelas e textos exatos das telas ficam para o design.

### Marcar e desmarcar (F17b; F17-01, F17-08 e F17-09 no F17c; F17-14 no F17d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F17-01 | pessoa com `solicitacao.comentar` e solicitação com a conversa aberta | envia uma resposta EXTERNA com dois anexos, marcando só um como entrega | a interação é registrada como hoje; só o anexo marcado vira entrega, não lida, com "enviada em" igual ao momento da mensagem e quem marcou e quando | `Api.FunctionalTests/EntregasNaConversaTests.Enviar_RespostaExternaComDoisAnexosMarcandoUm_SoOMarcadoViraEntregaNaoLidaComMarcadaEmDaMensagem`; `Api.FunctionalTests/EntregasNaConversaTests.Enviar_DuasEntregas_DuasEntregasEDuasLinhasNaTrilha`; `Application.UnitTests/EntregasNoEnvioTests.Validar_RespostaExternaComPosicoesDosArquivos_Aceita` |
| F17-02 | anexo da equipe já enviado ao cliente, sem marca, com a conversa aberta | a pessoa o marca como entrega | vira entrega não lida; "enviada em" continua o momento da mensagem, e "marcada em" é o momento da marcação; pedidos do arquivo anteriores à marcação não contam como leitura (pergunta 1) | `Api.FunctionalTests/EntregasFormaisTests.Marcar_AnexoJaEnviado_EntregaNaoLidaComEnviadaEmDaMensagemEMarcadaEmDaMarcacao`; `Application.UnitTests/ComandosEntregaTests.MarcarAsync_AnexoJaEnviado_EntregaNaoLidaComEnviadaEmDaMensagemEMarcadaEmAgora` |
| F17-03 | entrega sem nenhuma leitura | a pessoa a desmarca | volta a ser um anexo comum, sem situação; o arquivo e a mensagem não mudam | `Api.FunctionalTests/EntregasFormaisTests.Desmarcar_EntregaSemLeitura_204VoltaAAnexoComumComArquivoEMensagemIntactos`; `Application.UnitTests/ComandosEntregaTests.DesmarcarAsync_SemLeitura_RemoveComTrilhaEMensagemIntacta`; `IntegrationTests/TravaEntregaTests.TravarAsync_DesmarcacaoComATravaAntes_LeituraEsperaENaoGrava` |
| F17-04 | entrega com ao menos uma leitura | a pessoa tenta desmarcar | recusado com erro de conflito próprio; a entrega e as leituras continuam (pergunta 1) | `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_VariasConferenciasJuntas_RespeitamAOrdemDoD6`; `Api.FunctionalTests/EntregasFormaisTests.Desmarcar_EntregaComLeitura_409EntregaLidaEEntregaELeituraContinuam`; `Application.UnitTests/ComandosEntregaTests.DesmarcarAsync_ComLeitura_EntregaLidaSemRemoverNemGravar`; `IntegrationTests/TravaEntregaTests.DesmarcarAsync_LeituraComATravaAntes_EsperaERecusaComEntregaLida` |
| F17-05 | entrega já marcada (ou anexo sem marca) | a pessoa pede de novo o mesmo estado (marcar a marcada, desmarcar a desmarcada) | responde com sucesso sem mudar nada e sem nova linha na trilha | `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_MesmoEstado_SucessoSemMudarNadaNemTrilha`; `IntegrationTests/TravaEntregaTests.MarcarAsync_OutraMarcacaoGravandoAoMesmoTempo_SucessoComUmaEntregaSoESemTrilha`; `IntegrationTests/TravaEntregaTests.DesmarcarAsync_OutraDesmarcacaoComATrava_EsperaESaiSemGravarNemTrilha`; `Application.UnitTests/ComandosEntregaTests.MarcarAsync_JaMarcada_SucessoSemGravarNemTrilha` |
| F17-06 | anexo de nota INTERNA | a pessoa tenta marcá-lo como entrega | recusado (`422`, erro próprio) e nada muda | `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_VariasConferenciasJuntas_RespeitamAOrdemDoD6`; `Api.FunctionalTests/EntregasFormaisTests.Marcar_AnexoDeNotaInterna_422EntregaNaoPermitidaENadaMuda`; `Application.UnitTests/ComandosEntregaTests.MarcarOuDesmarcar_NotaInternaOuAnexoDoContato_EntregaNaoPermitida` |
| F17-07 | anexo enviado pelo contato (portal ou e-mail) | a pessoa tenta marcá-lo | recusado (`422`, erro próprio) e nada muda | `Api.FunctionalTests/EntregasFormaisTests.Marcar_AnexoEnviadoPeloContato_422EntregaNaoPermitidaENadaMuda`; `Application.UnitTests/ComandosEntregaTests.MarcarOuDesmarcar_NotaInternaOuAnexoDoContato_EntregaNaoPermitida` |
| F17-08 | nota INTERNA com anexo | a pessoa envia pedindo que o anexo seja entrega | `400 validacao` com o erro no campo da marca; nada é gravado e o arquivo não fica no armazenamento | `Api.FunctionalTests/EntregasNaConversaTests.Enviar_NotaInternaComEntrega_400NoCampoENadaGravadoNemArmazenado`; `Application.UnitTests/EntregasNoEnvioTests.Validar_NotaInterna_ErroNoCampoEntregas` |
| F17-09 | resposta EXTERNA | a pessoa envia a marca de entrega com valor inválido ou apontando um anexo que não está na mensagem | `400 validacao` com o erro no campo; nada é gravado e o arquivo não fica no armazenamento | `Api.FunctionalTests/EntregasNaConversaTests.Enviar_EntregaInvalidaOuForaDaMensagem_400NoCampoENadaGravadoNemArmazenado`; `Api.FunctionalTests/EntregasNaConversaTests.Enviar_EntregaSemArquivo_400NoCampoENadaGravado`; `Api.FunctionalTests/EntregasNaConversaTests.Enviar_EntregaInvalidaNaSolicitacaoCancelada_400AntesDo409`; `Application.UnitTests/EntregasNoEnvioTests.Ler_ValorQueNaoEInteiro_ErroNoCampoEntregas`; `Application.UnitTests/EntregasNoEnvioTests.Validar_RepetidaOuForaDasPosicoes_ErroNoCampoEntregas` |
| F17-10 | solicitação FECHADA ou CANCELADA | a pessoa tenta marcar ou desmarcar um anexo dela | `409 solicitacao-encerrada`, como a resposta ao cliente (RF-SOL-13), e nada muda; na RESOLVIDA, marcar e desmarcar funcionam (pergunta 1) | `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_VariasConferenciasJuntas_RespeitamAOrdemDoD6`; `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_SolicitacaoCancelada_409SolicitacaoEncerradaENadaMuda`; `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_SolicitacaoResolvida_Funcionam`; `Application.UnitTests/ComandosEntregaTests.MarcarAsync_SolicitacaoFechada_SolicitacaoEncerrada` |
| F17-11 | Leitor (papel padrão, com `solicitacao.ver` e sem `solicitacao.comentar`) | tenta marcar ou desmarcar | `403` antes de qualquer outra conferência e nada muda; continua vendo a situação (F17-29) | `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_ContatoDoPortal_NegadoSemMudarNada`; `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_Leitor_403SemMudarNada`; `Application.UnitTests/ComandosEntregaTests.MarcarOuDesmarcar_SemComentar_AcessoNegadoAntesDoAnexo` |
| F17-12 | anexo de solicitação de outra empresa, anexo de comentário de tarefa ou id que não existe | a pessoa tenta marcá-lo ou desmarcá-lo | `404` e nada muda em nenhuma empresa | `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_AnexoDeOutraEmpresaDeTarefaOuInexistente_404SemMudarNada`; `IntegrationTests/TravaEntregaTests.TravarAsync_EntregaDeOutraEmpresa_Nula` |
| F17-13 | qualquer marcação ou desmarcação que muda o estado | é gravada | a trilha de auditoria registra a ação (nome estável, quem, quando, o anexo e a solicitação), na mesma transação; as leituras não vão à trilha (segurança §8: a trilha não audita leituras) | `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_MudaOEstado_TrilhaComQuemQuandoAnexoESolicitacao`; `Application.UnitTests/ComandosEntregaTests.MarcarAsync_MudaOEstado_TrilhaComAlvoSolicitacaoEAnexoEInteracao` |
| F17-14 | entrega sem leitura | a pessoa a desmarca no mesmo instante em que um contato pede o arquivo | nunca fica uma entrega desmarcada com leitura registrada: ou a leitura entra e a desmarcação é recusada (F17-04), ou a desmarcação vence e o pedido não é leitura | — |
| F17-15 | empresa só leitura | a pessoa tenta marcar ou desmarcar | `422 empresa-somente-leitura`, depois da permissão e do `404`, e nada muda (RF-EMP-02) | `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_VariasConferenciasJuntas_RespeitamAOrdemDoD6`; `Api.FunctionalTests/EntregasFormaisTests.MarcarEDesmarcar_EmpresaSomenteLeitura_422DepoisDaPermissaoEDo404ENadaMuda` |

### Leitura pelo portal e pelo link (F17d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F17-16 | contato com conta que vê a solicitação (escopo e cliente) | pede o arquivo de uma entrega no portal | recebe o arquivo como hoje; fica registrada a leitura dele com o momento; a entrega passa a lida, com a data e a hora e o nome dele | — |
| F17-17 | contato que já leu a entrega | pede o arquivo de novo | recebe; a primeira leitura dele não muda e a última passa a ser agora (pergunta 4); não sai aviso (F17-35) | — |
| F17-18 | contato sem conta, com sessão aberta pelo link da solicitação | pede o arquivo de uma entrega | recebe; a leitura fica em nome do contato do link, marcada como "pelo link", mesmo que quem abriu o link seja outra pessoa a quem ele o repassou (pergunta 3) | — |
| F17-19 | entrega lida por um contato e colega dele, do mesmo cliente, com escopo "todas as do cliente" | o colega pede o arquivo | a leitura do colega também fica registrada; a entrega mostra os dois contatos, cada um com as suas datas | — |
| F17-20 | anexo da equipe enviado ao cliente sem marca de entrega | o contato pede o arquivo | recebe como hoje e nada é registrado | — |
| F17-21 | pessoa da equipe | baixa o arquivo de uma entrega pelo app | recebe como hoje; nenhuma leitura é registrada e a situação não muda | — |
| F17-22 | sessão de link expirada, revogada ou de outra solicitação | pede o arquivo de uma entrega | negado como hoje (RNF-SEG-06) e nenhuma leitura é registrada | — |
| F17-23 | contato do cliente B, na mesma empresa da entrega do cliente A | pede o arquivo da entrega de A | `404` e nenhuma leitura é registrada (RNF-SEG-02) | — |
| F17-24 | contato com escopo "só as próprias", no mesmo cliente | pede o arquivo de uma entrega de solicitação de um colega | `404` e nenhuma leitura é registrada | — |
| F17-25 | contato ou sessão de link de outra empresa | pede o arquivo da entrega pelo id | `404` e nenhuma leitura é registrada em nenhuma empresa (RNF-SEG-01) | — |
| F17-26 | entrega numa solicitação FECHADA ou CANCELADA | o contato pede o arquivo | recebe e a leitura é registrada: ler não é responder (RF-SOL-13) | — |
| F17-27 | contato que leu a entrega e depois foi inativado ou perdeu o acesso ao portal | a equipe abre a entrega | as leituras dele continuam, com o nome | — |
| F17-28 | empresa só leitura | o contato pede o arquivo de uma entrega | recebe (o portal continua lendo) e a leitura é registrada, e a entrega passa a lida (pergunta 9; o aviso fica em F17-53) | — |

### Situação para a equipe (F17c; F17-29, F17-30 e F17-33 no F17g)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F17-29 | pessoa com `solicitacao.ver` (inclusive o Leitor) | abre a conversa da solicitação | cada entrega aparece marcada, com "enviada em", quem marcou e a situação: "não lida" ou "lida em <data e hora> por <contato>" (a primeira leitura); datas no fuso da empresa (RNF-LOC-01) | — |
| F17-30 | entrega lida por mais de um contato, pelo portal e pelo link | a pessoa abre o detalhe da entrega | vê cada contato que leu, com a primeira e a última leitura e se foi pelo portal ou pelo link, da primeira leitura para a última | — |
| F17-31 | pessoa sem `solicitacao.ver` | pede a conversa ou as leituras de uma entrega | `403`, como hoje | `Api.FunctionalTests/EntregasNaConversaTests.ConversaEDetalhe_SemSolicitacaoVer_403` |
| F17-32 | pessoa de outra empresa | pede as leituras de uma entrega pelo id | `404` | `Api.FunctionalTests/EntregasNaConversaTests.Detalhar_EntregaDeOutraEmpresa_404` |
| F17-33 | entrega desmarcada sem leitura (F17-03) | a pessoa abre a conversa | o anexo aparece como comum, sem situação | — |
| F17-52 | anexo da equipe enviado ao cliente, da própria empresa, que nunca foi entrega ou foi desmarcado (F17-03) | a pessoa pede o detalhe ou as leituras dele como entrega | `404`, sem revelar leitura nem marca | `Api.FunctionalTests/EntregasNaConversaTests.Detalhar_AnexoQueNaoEEntrega_404` |

### Aviso na primeira leitura (F17e)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F17-34 | entrega não lida | um contato a lê pela primeira vez | quem marcou a entrega e o responsável da solicitação (uma vez só, se forem a mesma pessoa) recebem aviso no sino e por e-mail, com o número da solicitação, o nome do arquivo e o nome do contato; o contato não recebe nada (pergunta 5) | — |
| F17-35 | entrega já lida | o mesmo contato ou outro a lê | nenhum aviso | — |
| F17-36 | entrega não lida | dois contatos a leem ao mesmo tempo | sai um aviso só, para a primeira leitura gravada | — |
| F17-37 | quem marcou saiu da equipe ou perdeu `solicitacao.ver`, ou desligou o e-mail desse aviso (RF-NOT-04) | a primeira leitura acontece | quem saiu ou perdeu a permissão não recebe nada; quem desligou o e-mail recebe só no sino; os demais destinatários recebem normalmente | — |
| F17-38 | empresa de demonstração | a primeira leitura acontece | nenhum e-mail sai, como nos demais avisos automáticos (RF-NEB-02); na empresa só leitura não sai aviso nenhum (F17-53) | — |
| F17-39 | qualquer aviso deste marco | é montado | o texto não escreve o nome do fornecedor fixo (marcadores, ADR 0017) | — |
| F17-53 | empresa só leitura (F17-28) | a primeira leitura de uma entrega acontece | nenhum aviso sai: nem no sino nem por e-mail, para ninguém (RF-EMP-02; pergunta 9) | — |

### Filtro das entregas não lidas (F17f)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F17-40 | solicitações com entrega não lida, com todas as entregas lidas, com entrega desmarcada e sem entrega | a pessoa filtra a lista por "entrega não lida" | entram só as que têm ao menos uma entrega sem nenhuma leitura (pergunta 7) | — |
| F17-41 | filtro "entrega não lida" com outros filtros da lista (status, responsável, cliente) | a pessoa combina os filtros | entram só as que passam em todos | — |
| F17-42 | solicitações com entrega não lida em duas empresas | a pessoa de uma delas filtra | vê só as da sua empresa | — |
| F17-43 | volume do RNF-DES-01 (~50.000 solicitações por empresa) | a pessoa filtra por "entrega não lida" | p95 abaixo de 800 ms (RNF-DES-01) | — |
| F17-51 | lista de solicitações | a pessoa pede o filtro "entrega não lida" com valor inválido | `400 validacao` com o erro no campo do filtro; nada é listado | — |

### O que o contato vê (F17h; F17-45 no F17d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F17-44 | entrega numa solicitação que o contato vê | ele abre a conversa no portal (conta ou link) | o arquivo aparece marcado como entrega, com o aviso de que a abertura dele fica registrada para o prestador (nome do portal ou da empresa), sem o nome do fornecedor (ADR 0017; pergunta 6) | — |
| F17-45 | entregas lidas pelo contato e por colegas | o contato pede a conversa, o detalhe ou o arquivo pelo portal | nenhuma resposta do portal traz leituras (nem as dele), quem marcou ou quando; anexos de nota INTERNA continuam sem aparecer (RNF-SEG-03) | — |
| F17-46 | solicitação RESOLVIDA com entregas não lidas | o contato aprova a entrega sem abrir os arquivos | a aprovação vale como hoje (RF-POR-06) e as entregas continuam não lidas; a tela de aprovação lista as entregas da solicitação para ele abrir (pergunta 8) | — |

### Retenção e dados guardados (F17a; F17-47 e F17-50 no F17d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F17-47 | leitura de entrega | é registrada | guarda só a entrega, o contato, a primeira e a última leitura e a via (portal ou link); nem IP, nem navegador, nem token (pergunta 4); o log da API não leva nome nem e-mail do contato (RNF-OPS-01) | — |
| F17-48 | leituras de mais de 12 meses numa solicitação FECHADA | o expurgo diário da trilha roda | as leituras ficam: duram enquanto a solicitação existir, não seguem a retenção da trilha (ADR 0008) | `EntregasFormaisTests.ExpurgosDoDiario_LeiturasDeMaisDeDozeMesesEmSolicitacaoFechada_Ficam` |
| F17-49 | entregas e leituras de clientes de exemplo, ou de uma empresa expurgada | os dados de exemplo são removidos (RF-EMP-05) ou a empresa é expurgada (RF-EMP-03) | as leituras e as marcas saem junto com o resto, e nada de outra empresa ou de outro cliente é tocado | `DadosDeExemploTests.RemoverAsync_EntregasELeiturasDosExemplos_SaemEAsDeOutroClienteEEmpresaFicam`; `EntregasFormaisTests.ApagarDados_EmpresaExpurgada_EntregasELeiturasSaem_OutraEmpresaFica` |
| F17-50 | entrega lida por um contato e também por um colega dele | o nome do contato que leu muda no cadastro do cliente (hoje pela edição do contato; quando existir, pela anonimização da exclusão a pedido do titular, segurança §6) | a conversa e o detalhe da entrega mostram o nome atual do cadastro, como nas interações, porque a leitura guarda só o contato (F17-47); a primeira e a última leitura dele, a via e a situação "lida" não mudam, a entrega não volta ao filtro "entrega não lida" (F17-40), e as leituras do colega não mudam | — |

## 3. Fora de escopo

- Saber se o contato leu o conteúdo do arquivo (tempo na página, rolagem, pixel de rastreio no e-mail): a leitura é o pedido do arquivo (pergunta 2).
- Assinatura eletrônica, aceite com valor jurídico, carimbo de tempo ou hash do arquivo como prova.
- Leitura por arquivo anexado ao e-mail: os avisos ao contato não levam arquivos hoje (só o link), e o marco não muda isso. Entrega pelo WhatsApp fica com o #184.
- Entrega formal em comentário de tarefa, em nota INTERNA ou no anexo enviado pelo contato.
- Prazo de leitura, lembrete automático ao contato que não abriu e cobrança de leitura.
- Mudar a mensagem já enviada: a interação e os arquivos continuam imutáveis; só a marca muda.
- Aviso por e-mail ao contato quando um anexo antigo é marcado como entrega, e a marca no e-mail do aviso de resposta, a menos que o G2 escolha essa opção na pergunta 6.
- Situação das entregas na aba de arquivos do cliente (RF-COL-05), no Panorama e no relatório de horas.
- Exclusão do contato a pedido do titular com anonimização do nome e do e-mail (segurança §6, LGPD): não existe hoje (o `DELETE` do contato só inativa) e vale também para as interações; fica para um marco próprio. O F17 só garante que as leituras mostram o nome do cadastro atual, para a anonimização chegar a elas sem mudança (F17-50; design D10). O título do aviso já gravado no sino e o e-mail já enviado guardam o nome, como os demais avisos.
- Exigir a leitura antes da aprovação, ou contar a aprovação como leitura, a menos que o G2 escolha essa opção na pergunta 8.

## 4. Perguntas ao Daniel (G2)

1. **Quando marcar e desmarcar.** Recomendo **marcar ao enviar a resposta e também depois**, enquanto a conversa estiver aberta (F17-01, F17-02, F17-10), e **desmarcar só enquanto ninguém leu** (F17-03, F17-04): depois da primeira leitura a marca é prova e não some. Leitura só conta **a partir da marcação**: o Acordu não registra quem baixou anexos comuns (F17-20), o que guarda menos dado de pessoa (LGPD). Opções: (a) marcar só ao enviar, nunca depois; (b) desmarcar a qualquer momento, apagando as leituras (com a ação na trilha); (c) registrar o pedido de todo anexo da equipe enviado ao cliente, para a marcação posterior já mostrar as leituras anteriores; (d) permitir marcar também na solicitação FECHADA ou CANCELADA.
2. **O que a tela chama de "lida".** O Acordu só sabe que o arquivo foi pedido e liberado; o portal sempre entrega para baixar, então abrir e baixar são o mesmo pedido. Recomendo manter a palavra **"lida"** da issue nas telas, com uma explicação curta no detalhe ("o contato abriu ou baixou o arquivo pelo portal"). Opções: (a) "aberta" ou "baixada" no lugar de "lida", para não prometer mais do que se sabe; (b) "recebida".
3. **Leitura pelo link sem conta.** O link vale para um contato e uma solicitação (RNF-SEG-06), mas pode ser repassado. Recomendo **registrar em nome do contato do link, com a marca "pelo link"** (F17-18): é a mesma regra das mensagens escritas pelo link, que já saem em nome dele (segurança §5.3). Opções: (a) a leitura pelo link conta, mas a tela a mostra como "alguém com o link de <contato>"; (b) só a leitura com conta do portal conta como leitura de entrega, e a do link fica fora (o contato sem conta nunca confirmaria).
4. **O que guardar de cada leitura, e por quanto tempo.** Recomendo, por entrega e contato, **a primeira e a última leitura e a via** (portal ou link), **sem IP nem navegador**, guardadas **enquanto a solicitação existir** (F17-17, F17-47 a F17-49): a primeira é a prova, a última mostra que voltou a ela; IP e navegador são dado pessoal que a trilha só guarda por 12 meses (ADR 0008), e guardá-los aqui pelo tempo da solicitação contrariaria esse limite. Opções: (a) toda leitura, uma linha por pedido; (b) guardar também o IP (e o navegador) de cada leitura, como prova mais forte, com prazo próprio de retenção; (c) leituras com o prazo da trilha (12 meses).
5. **Quem recebe o aviso da primeira leitura.** Recomendo **quem marcou a entrega e o responsável da solicitação**, no sino e por e-mail, numa **categoria nova de aviso ("Entregas")**, com o e-mail ligado por padrão e desligável pela pessoa (F17-34, F17-37; RF-NOT-03, RF-NOT-04). Opções: (a) quem segue a solicitação (RF-COL-03), na categoria "Seguidas", que tem o e-mail desligado por padrão; (b) só no sino; (c) só quem marcou.
6. **O que o contato vê.** Recomendo que o portal mostre o arquivo **marcado como entrega, com a frase de que a abertura fica registrada para o prestador** (F17-44), e nunca quem leu (F17-45): é transparência com quem tem o dado registrado (LGPD) e combina com o portal transparente. Opções: (a) o portal não mostra nada diferente (o contato não sabe que é entrega nem que a abertura fica registrada); (b) além do portal, o e-mail do aviso da resposta diz quais arquivos são entrega; (c) o contato vê também a própria leitura ("você abriu em…").
7. **Onde a equipe encontra as não lidas.** Recomendo **um filtro "entrega não lida" na lista de solicitações** (F17-40 a F17-43), que é onde a equipe já filtra o trabalho do dia, e a situação na conversa (F17-29). Opções: (a) também um contador no Panorama; (b) uma tela própria "Entregas", com todas as entregas da empresa e a situação; (c) a situação também na aba de arquivos do cliente (RF-COL-05).
8. **Como combina com a aprovação da entrega (RF-POR-06).** Recomendo **não condicionar a aprovação à leitura** e só **listar as entregas da solicitação na tela de aprovação do portal** (F17-46): o cliente pode ter recebido o arquivo por outro meio, e travar a aprovação travaria o fechamento. Opções: (a) aprovar só depois de abrir todas as entregas; (b) a aprovação conta como leitura de todas as entregas ("ciente" do contato que aprovou); (c) nenhuma ligação entre as duas no marco.
9. **Leitura na empresa só leitura.** Em VENCIDA ou CANCELADA, o portal continua lendo (RF-EMP-02), mas registrar a leitura é uma gravação. Recomendo **registrar a leitura**, como rastro (a mesma classe da trilha e do sino na guarda de só leitura, ADR 0015), **sem aviso** (F17-28, F17-53): a prova da entrega não pode ter buraco justamente quando a relação está acabando. Opções: (a) o portal entrega o arquivo e não registra nada; (b) o portal recusa o arquivo de entrega na empresa só leitura.

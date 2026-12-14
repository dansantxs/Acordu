# Spec — F18: recorrência aplicada a todos os clientes com uma etiqueta

O **quê** o marco entrega. O **como** fica em [design.md](design.md). Processo: skill `fabrica:processo` §3.2 (plugin `fabrica`) e `docs/processo.md`.

| | |
|---|---|
| **Status** | Aprovada |
| **Data** | 12/12/2026 |
| **Requisitos** | RF-REC-06 (novo, 12/12); RF-REC-01, RF-REC-02, RF-REC-03 (ajustado, 12/12), RF-REC-04, RF-REC-05, RF-CLI-06, RF-CLI-07, RF-CTR-02, RF-APT-03, RF-APT-04, RF-PLN-03, RF-DAS-05, RF-COL-04, RF-EMP-02, RF-EMP-05, RF-NEB-02, RNF-SEG-01, RNF-SEG-02, RNF-SEG-03, RNF-DES-03 (já existentes, tocados) |
| **ADRs** | 0002, 0004, 0005, 0009, 0010, 0015, 0017 |
| **Issue** | #210 |
| **Design** | [design.md](design.md) |

## 1. Objetivo

A equipe cadastra uma tarefa recorrente uma vez só para todos os clientes que têm uma etiqueta (ex.: "Fechamento mensal" para os clientes com a etiqueta "condomínio") e o agendador gera, em cada data, uma tarefa para cada cliente ativo com a etiqueta naquele momento: cliente que ganha a etiqueta passa a receber, cliente que a perde deixa de receber, sem ninguém mexer na recorrência.

## 2. Cenários de aceite

Termos usados nos cenários:

- **Alvo** da recorrência: um **cliente** (como hoje, RF-REC-01) ou uma **etiqueta** (RF-CLI-07, novo neste marco). "Recorrência por cliente" e "recorrência por etiqueta" dizem qual é o alvo.
- **Clientes no alvo** de uma recorrência por etiqueta, num momento: os clientes **ativos** da mesma empresa que têm a etiqueta naquele momento, comparada pela grafia exata depois de aparada, como o filtro da lista de clientes (`GET /clientes?etiqueta=`; pergunta 3). Cliente inativo nunca está no alvo.
- **Ocorrência**: uma data de referência da regra (RF-REC-02). Na recorrência por etiqueta, cada ocorrência gera uma tarefa para cada cliente no alvo **no momento em que a ocorrência é gerada** (data de referência − antecedência, como hoje).
- **Tipo de contrato** da recorrência por etiqueta: MENSAL_FIXO, BANCO_HORAS, AVULSO ou nenhum ("sem contrato"). Como cada cliente tem no máximo um contrato ATIVO de cada tipo no mesmo período (RF-CTR-02), o tipo aponta, em cada cliente, um contrato só (pergunta 1).
- **Responsável** da tarefa gerada: o responsável interno do cliente (RF-CLI-06) e, sem ele, o responsável da recorrência (pergunta 2).
- **Só leitura**: empresa VENCIDA ou CANCELADA (RF-EMP-02).
- "Pergunta N" aponta para a seção 4; enquanto o G2 não decide, os cenários seguem a recomendação. Rotas, nomes de campo, nomes dos erros novos, tabelas, índices e textos exatos das telas ficam para o design.

### Criar e editar com alvo etiqueta (F18e; F18-05 no F18f, F18-17 no F18a)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F18-01 | pessoa com `recorrencia.gerenciar` | cria uma recorrência com alvo etiqueta "condomínio", modelo, regra e tipo de contrato MENSAL_FIXO | `201`; a recorrência nasce ATIVA, sem cliente, com a etiqueta, o tipo de contrato e a próxima data calculada como hoje (RF-REC-02); nenhuma tarefa é criada na hora | — |
| F18-02 | criação | o corpo traz cliente e etiqueta juntos, ou nenhum dos dois | `400 validacao` com o erro no campo do alvo; nada é gravado | — |
| F18-03 | criação ou edição com alvo etiqueta | a etiqueta vem vazia, só com espaços ou com mais de 30 caracteres | `400 validacao` com o erro no campo da etiqueta (os limites da etiqueta do cliente, RF-CLI-07); nada é gravado | — |
| F18-04 | criação ou edição com alvo etiqueta | a etiqueta vem com espaços nas pontas ou repetidos no meio | é gravada aparada e com espaços internos simples, como na etiqueta do cliente | — |
| F18-05 | nenhum cliente ativo da empresa tem a etiqueta "academia" | a pessoa cria uma recorrência para "academia" | `201`: a recorrência é aceita, e o detalhe mostra zero clientes no alvo (pergunta 3) | — |
| F18-06 | criação com alvo etiqueta | o corpo traz um contrato específico (id), em vez do tipo | `400 validacao` no campo do contrato: na recorrência por etiqueta o contrato é escolhido pelo tipo, em cada cliente (pergunta 1) | — |
| F18-07 | criação com alvo etiqueta | o tipo de contrato é um valor que não existe | `400 validacao` no campo do tipo; nada é gravado | — |
| F18-08 | criação ou edição com alvo etiqueta | o responsável da recorrência não é da equipe | `400 validacao` em `modelo.responsavelId`, como hoje (checado só quando muda) | — |
| F18-09 | recorrência por etiqueta ATIVA ou PAUSADA | a pessoa edita a etiqueta, o modelo, a regra ou o tipo de contrato | `200`; vale a partir da próxima ocorrência; as tarefas já geradas não mudam; regra igual não recalcula a próxima data, regra diferente recalcula a partir de hoje (como hoje) | — |
| F18-10 | recorrência por cliente, ou por etiqueta | a pessoa tenta trocar o tipo do alvo (de cliente para etiqueta ou o contrário) | recusado (`400 validacao` no campo do alvo) e nada muda: o tipo do alvo fica fixo depois de criada, como o cliente hoje (pergunta 5) | — |
| F18-11 | recorrência por etiqueta ENCERRADA | a pessoa tenta editá-la | recusado como hoje na recorrência encerrada (`422 transicao-invalida`) e nada muda | — |
| F18-12 | recorrência por etiqueta | a pessoa edita, pausa, retoma ou encerra com um `If-Match` velho | `409 conflito-versao` e nada muda | — |
| F18-13 | Leitor (papel padrão, com `recorrencia.ver` e sem `recorrencia.gerenciar`) | tenta criar, editar, pausar, retomar ou encerrar uma recorrência por etiqueta | `403` antes de qualquer outra conferência e nada muda | — |
| F18-14 | contato do portal (conta ou link) | chama qualquer rota de recorrência | `403`, como em toda rota interna | — |
| F18-15 | recorrência por etiqueta de outra empresa, ou id que não existe | a pessoa a detalha, edita, pausa, retoma, encerra ou pede a prévia | `404`, a mesma resposta nos dois casos (RNF-SEG-01), e nada muda em nenhuma empresa | — |
| F18-16 | empresa só leitura | a pessoa cria, edita, pausa, retoma ou encerra uma recorrência por etiqueta | `422 empresa-somente-leitura`, depois da permissão, do `404` e da validação do corpo, e nada muda (RF-EMP-02) | — |
| F18-17 | recorrência por cliente, já existente ou nova | é criada, editada, pausada, retomada, encerrada ou gerada | tudo funciona como antes do marco, com o contrato escolhido pelo id e a idempotência por recorrência e data (regressão) | `Api.FunctionalTests/RecorrenciasTests` e `Api.FunctionalTests/GeracaoRecorrenciasTests` (sem mudança, regressão); `IntegrationTests/RecorrenciaPorEtiquetaTests.Indice_PorClienteSegundaTarefaDaMesmaData_Recusa`; `IntegrationTests/RecorrenciaPorEtiquetaTests.Gravar_PorCliente_SemEtiquetaNemTipo`; `Domain.UnitTests/RecorrenciaTarefaTests.Criar_PorCliente_SemEtiquetaNemTipo`; `Domain.UnitTests/RecorrenciaTarefaTests.CriarDeRecorrencia_PorClienteComOutroCliente_LancaNoCampo` |

### Clientes no alvo hoje e prévia do alvo (F18f)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F18-18 | recorrência por etiqueta "condomínio"; três clientes ativos com a etiqueta | pessoa com `recorrencia.ver` pede os clientes no alvo | recebe os três, por nome, com, para cada um, o contrato que as horas consumiriam hoje (só para quem tem `contrato.ver`; sem ela, F18-75) e o responsável que a tarefa teria hoje; e a quantidade | — |
| F18-19 | cliente inativo com a etiqueta | os clientes no alvo são pedidos | ele não aparece nem conta na quantidade | — |
| F18-20 | cliente ativo com "Condomínio" e a recorrência com "condomínio" | os clientes no alvo são pedidos | ele não aparece: a comparação é pela grafia exata, como o filtro da lista de clientes (pergunta 3) | — |
| F18-21 | cliente no alvo sem contrato ATIVO vigente do tipo da recorrência | os clientes no alvo são pedidos | ele aparece, marcado como "horas avulsas" (sem contrato), com ou sem `contrato.ver`, e continua recebendo as tarefas (F18-36) | — |
| F18-22 | cliente de outra empresa com a mesma etiqueta "condomínio" | os clientes no alvo são pedidos | ele nunca aparece nem conta (RNF-SEG-01) | — |
| F18-23 | pessoa com `recorrencia.ver` e sem `cliente.ver` | pede os clientes no alvo | recebe os nomes, como hoje o nome do cliente no detalhe da recorrência, e a tela não os liga à ficha do cliente | — |
| F18-24 | pessoa sem `recorrencia.ver` | pede os clientes no alvo | `403` | — |
| F18-70 | recorrência de outra empresa, ou id que não existe | pessoa com `recorrencia.ver` (e `tarefa.ver`, no histórico) pede os clientes no alvo ou o histórico das ocorrências (F18-52) | `404`, a mesma resposta nos dois casos (RNF-SEG-01), sem nada da outra empresa | — |
| F18-71 | pessoa com `recorrencia.ver`, no formulário com a etiqueta "condomínio" ainda não salva | pede a prévia do alvo | recebe os clientes no alvo hoje como no F18-18 a F18-21 (nome, contrato conforme F18-75, responsável e quantidade); nada é gravado | — |
| F18-72 | prévia do alvo | a etiqueta vem vazia, só com espaços ou com mais de 30 caracteres | `400 validacao` com o erro no campo da etiqueta, como no F18-03 | — |
| F18-73 | cliente de outra empresa com a etiqueta "condomínio" | a prévia do alvo de "condomínio" é pedida | ele nunca aparece nem conta na quantidade (RNF-SEG-01) | — |
| F18-74 | pessoa sem `recorrencia.ver` | pede a prévia do alvo | `403` | — |
| F18-75 | pessoa com `recorrencia.ver` e sem `contrato.ver` (papel customizado) | pede os clientes no alvo ou a prévia, ou abre o detalhe | vê, para cada cliente, só se ele tem contrato do tipo da recorrência ou "horas avulsas", sem o contrato (id, datas), como a comparação de contrato do F16 (F16-28) | — |

### Geração (F18b; F18-37, F18-39, F18-40, F18-42, F18-43 e F18-46 no F18c; F18-44 e F18-45 no F18a)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F18-25 | recorrência por etiqueta ATIVA, ocorrência devida, três clientes no alvo | o agendador roda (job `tick`) | cria uma tarefa para cada um dos três, cada uma com o cliente dele, o modelo (título, descrição, checklist nova, estimativa em minutos inteiros, visível ao cliente) e prazo igual à data de referência; a próxima data avança uma vez só | — |
| F18-26 | ocorrência já gerada para os três clientes | o agendador roda de novo, ou duas execuções correm juntas | nenhuma tarefa nova: no máximo uma tarefa por recorrência, cliente e data de referência (RF-REC-03) | — |
| F18-27 | geração de uma ocorrência interrompida depois de criar as tarefas de parte dos clientes | o agendador roda de novo | cria as tarefas dos clientes que faltavam, sem duplicar as que já existem; nenhum cliente no alvo fica sem a tarefa daquela data | — |
| F18-28 | cliente que ganhou a etiqueta antes de a ocorrência ser gerada | o agendador gera a ocorrência | ele recebe a tarefa dessa ocorrência e das seguintes | — |
| F18-29 | ocorrência de 31/12 já gerada (antecedência de 3 dias) para os clientes no alvo em 28/12; um cliente ganha a etiqueta em 29/12 | o agendador roda em 30/12 e nas datas seguintes | ele não recebe a tarefa de 31/12 (sem retroativa); recebe a partir da próxima ocorrência | — |
| F18-30 | cliente que perdeu a etiqueta | o agendador gera as ocorrências seguintes | ele não recebe mais tarefas; as tarefas dele já geradas continuam como estão (nem canceladas, nem apagadas) | — |
| F18-31 | cliente com a etiqueta inativado antes da ocorrência | o agendador gera a ocorrência | ele não recebe a tarefa e os outros recebem; reativado, volta a receber a partir da próxima ocorrência gerada depois da reativação, sem as que passaram (como o cliente inativo hoje) | — |
| F18-32 | nenhum cliente no alvo no momento da geração | o agendador roda | nenhuma tarefa é criada; a data passa sem acumular, e a recorrência continua ATIVA | — |
| F18-33 | todos os clientes trocaram a etiqueta "condominio" por "condomínio" e a recorrência continua com "condominio" | o agendador roda | nenhum deles recebe tarefa (F18-32), e a tela avisa que não há clientes no alvo (F18-56) até alguém editar a etiqueta da recorrência (F18-09) | — |
| F18-34 | cliente no alvo com responsável interno da equipe | a tarefa dele é gerada | o responsável da tarefa é o responsável interno do cliente (pergunta 2) | — |
| F18-35 | cliente no alvo sem responsável interno, ou com um responsável interno que saiu da equipe | a tarefa dele é gerada | o responsável é o da recorrência; se a recorrência não tem responsável ou ele saiu da equipe, a tarefa nasce sem responsável (pergunta 2) | — |
| F18-36 | cliente no alvo sem contrato ATIVO do tipo da recorrência | a tarefa dele é gerada | a tarefa é gerada assim mesmo (pergunta 1) | — |
| F18-37 | recorrências por etiqueta com ocorrências devidas que somam mais tarefas do que o teto de tarefas por execução (muitos clientes no alvo, ou agendador parado por dias) | o agendador roda | gera até o teto de tarefas por execução, na ordem das datas de referência; o resto sai nas execuções seguintes, sem duplicar nem pular cliente nem data, até pôr em dia | — |
| F18-38 | regra MENSAL dia 31, ocorrência em fevereiro | a ocorrência é gerada | todas as tarefas da ocorrência têm prazo no último dia de fevereiro (RF-REC-04) | — |
| F18-39 | recorrência por etiqueta PAUSADA | o agendador roda | nenhum cliente recebe tarefa; retomada, a próxima ocorrência é a primeira ≥ hoje, para todos, sem retroativas (RF-REC-05; pergunta 4) | — |
| F18-40 | recorrência por etiqueta ENCERRADA, ou cuja regra chegou ao fim | o agendador roda | nenhum cliente recebe tarefa; a regra que termina encerra a recorrência sozinha; as tarefas já geradas continuam | — |
| F18-41 | empresa A com recorrência por etiqueta "condomínio" e empresa B com clientes ativos com a mesma etiqueta | o agendador gera a ocorrência da A | nenhuma tarefa é criada na B nem para cliente da B (RNF-SEG-01, ADR 0002) | — |
| F18-42 | empresa só leitura | o agendador roda | nenhuma tarefa é gerada nela; quando volta a gravar, as ocorrências com data anterior ao dia da volta passam sem gerar para nenhum cliente (RF-EMP-02, F14-24) | — |
| F18-43 | empresa de demonstração com uma recorrência por etiqueta | o agendador roda | gera as tarefas como numa empresa ativa, e nada sai dela (RF-NEB-02) | — |
| F18-44 | empresa com os dados de exemplo e uma recorrência por etiqueta que alcançou um cliente de exemplo | a pessoa apaga os dados de exemplo | as tarefas geradas para o cliente de exemplo saem com ele; a recorrência e as tarefas dos outros clientes ficam (RF-EMP-05, F14-94) | `Api.FunctionalTests/ExemplosTests.Apagar_RecorrenciaPorEtiquetaQueAlcancouExemplo_TarefasDoExemploSaemEORestoFica`; `IntegrationTests/DadosDeExemploTests.RemoverAsync_RecorrenciaPorEtiquetaQueAlcancouExemplo_TarefasDoExemploSaemEORestoFica` |
| F18-45 | empresa em teste só com os dados de exemplo e uma recorrência por etiqueta criada pela equipe | a empresa confere se tem dado próprio (carga dos exemplos, expurgo do cadastro) | a recorrência por etiqueta conta como dado próprio, como a recorrência de cliente que não é de exemplo | `Api.FunctionalTests/ExemplosTests.Carregar_EmpresaComRecorrenciaPorEtiqueta_NaoOfereceERecusa422SemCarregar`; `Api.FunctionalTests/ExpurgoCadastrosTests.Diario_CadastroAbandonadoComRecorrenciaPorEtiqueta_Fica`; `IntegrationTests/DadosDeExemploTests.SituacaoAsync_RecorrenciaPorEtiqueta_EhDadoProprio` |
| F18-46 | empresa no volume do RNF-DES-01 com recorrências por etiqueta cujo alvo soma o volume da pergunta 8, (a) com uma ocorrência devida e (b) atrasada, com o agendador parado por dias | o agendador roda em todas as empresas | cada execução termina em menos de 1 min (RNF-DES-03; pergunta 8); no caso atrasado, as execuções seguintes põem em dia sem duplicar nem pular (F18-37) | — |

### Horas das tarefas geradas (F18d)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F18-47 | tarefa gerada para o cliente A por recorrência com tipo MENSAL_FIXO; A tem um MENSAL_FIXO ATIVO vigente | alguém aponta horas faturáveis nela | o apontamento consome o MENSAL_FIXO de A, nunca o contrato de outro cliente (RF-APT-03; pergunta 1) | — |
| F18-48 | tarefa gerada para um cliente sem contrato vigente do tipo, ou com ele SUSPENSO na data do apontamento | alguém aponta horas nela | o apontamento entra como avulso, sem contrato (RF-APT-03, vigência do marco 12) | — |
| F18-49 | recorrência por etiqueta "sem contrato" | alguém aponta horas numa tarefa gerada | o apontamento entra como avulso, para todo cliente | — |
| F18-50 | tarefa gerada em novembro; o MENSAL_FIXO do cliente terminou em 30/11 e outro MENSAL_FIXO dele começou em 01/12 | alguém aponta horas com data de dezembro | o apontamento consome o contrato novo, vigente na data do apontamento (pergunta 1) | — |
| F18-51 | apontamento feito numa tarefa gerada | a recorrência muda de tipo de contrato ou o contrato do cliente muda depois | o apontamento já feito mantém o contrato que consumiu (congelado, ADR 0004) | — |

### Histórico, portal e onde a recorrência aparece (F18-52, F18-55, F18-68 e F18-69 no F18f; F18-53 e F18-54 no F18d; F18-56 no F18i; F18-57 a F18-59 no F18g)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F18-52 | recorrência por etiqueta com ocorrências já geradas | pessoa com `recorrencia.ver` e `tarefa.ver` abre o detalhe | vê as ocorrências geradas, da mais recente, cada uma com a data de referência e, para cada cliente, a tarefa (com ligação) e a situação dela; pode filtrar por cliente para ver o histórico de um cliente só (pergunta 6) | — |
| F18-68 | pessoa sem `tarefa.ver` (com ou sem `recorrencia.ver`) | pede o histórico das ocorrências | `403` | — |
| F18-69 | pessoa com `recorrencia.ver` e `tarefa.ver` | pede o histórico filtrado por um cliente de outra empresa ou que não existe | `404`, a mesma resposta nos dois casos (RNF-SEG-01), sem nada da outra empresa | — |
| F18-53 | tarefa gerada por recorrência por etiqueta, com o modelo visível ao cliente | o contato do cliente A abre o portal (conta ou link) | vê a tarefa dele como vê hoje uma tarefa de recorrência, e as horas dela no extrato conforme RF-APT-04; nunca a tarefa de outro cliente, a etiqueta, a recorrência nem os outros clientes do alvo (RNF-SEG-02) | — |
| F18-54 | tarefa gerada com o modelo não visível ao cliente | o contato do cliente abre o portal | não a vê (RNF-SEG-03) | — |
| F18-55 | lista de recorrências | pessoa com `recorrencia.ver` a abre, ou a filtra por um cliente | cada recorrência por etiqueta aparece com a etiqueta e a quantidade de clientes no alvo no lugar do cliente; o filtro por cliente traz as recorrências dele e as por etiqueta que o alcançam hoje (pergunta 7) | — |
| F18-56 | recorrência por etiqueta sem clientes no alvo | a pessoa abre o detalhe ou a lista | vê o aviso de que nenhum cliente ativo tem a etiqueta e de que nenhuma tarefa será gerada assim | — |
| F18-57 | recorrência por etiqueta ATIVA entre as próximas | pessoa com `tarefa.ver` e `recorrencia.ver` abre o Panorama | o item das próximas recorrentes mostra a etiqueta no lugar do cliente (RF-DAS-05) | — |
| F18-58 | recorrência por etiqueta ATIVA com ocorrência no período | pessoa abre a agenda (RF-PLN-03) | vê um item previsto por data, com a etiqueta e a quantidade de clientes no alvo; o filtro por cliente o traz se o cliente está no alvo hoje; o filtro por responsável o traz se a pessoa seria responsável por ao menos uma das tarefas (pergunta 7) | — |
| F18-59 | pessoa que seria responsável por ao menos uma tarefa de uma ocorrência | o calendário assinado (RF-COL-04) é lido | traz um evento "(prevista)" por data, com a etiqueta no lugar do cliente; no modo discreto, "Tarefa recorrente", como hoje (pergunta 7) | — |

### Tela (F18h: F18-60 a F18-63; F18i: F18-64 a F18-67)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F18-60 | pessoa com `recorrencia.gerenciar` | abre "Nova recorrência" | escolhe o alvo, "Um cliente" (o formulário de hoje) ou "Clientes com uma etiqueta"; com etiqueta, o campo sugere as etiquetas em uso, pede o tipo de contrato no lugar do contrato e explica que o responsável de cada tarefa é o responsável do cliente e, sem ele, o escolhido ali | — |
| F18-61 | formulário com alvo etiqueta preenchido | a pessoa escolhe ou digita a etiqueta, antes de salvar | vê quantos clientes ativos estão no alvo hoje e pode abrir a lista deles (prévia do alvo, F18-71) | — |
| F18-62 | pessoa com `recorrencia.gerenciar` e sem `cliente.ver` | abre o formulário com alvo etiqueta | digita a etiqueta sem sugestões; o resto do formulário funciona | — |
| F18-63 | recorrência por etiqueta | a pessoa abre "Editar" | o tipo do alvo aparece como texto, sem troca (pergunta 5); a etiqueta, o modelo, a regra e o tipo de contrato podem ser editados | — |
| F18-64 | recorrência por etiqueta | a pessoa abre o detalhe | vê o alvo (a etiqueta), o tipo de contrato, as próximas datas como hoje e os clientes no alvo hoje (F18-18), cada um com o contrato (sem `contrato.ver`, só "tem contrato do tipo" ou "horas avulsas", F18-75) e o responsável, com a ligação para a ficha do cliente quando tem `cliente.ver` | — |
| F18-65 | pessoa com `recorrencia.ver` e sem `recorrencia.gerenciar` | abre o detalhe | vê tudo, sem os botões de editar, pausar, retomar e encerrar (como hoje) | — |
| F18-66 | encerrar uma recorrência por etiqueta | a pessoa pede para encerrar | a confirmação diz que nenhum cliente da etiqueta recebe mais tarefas dela e que as tarefas já criadas continuam | — |
| F18-67 | qualquer texto novo deste marco (tela, erro, aviso) | é mostrado | não escreve o nome do fornecedor fixo (marcadores, ADR 0017) | — |

## 3. Fora de escopo

- Mais de uma etiqueta por recorrência ("qualquer uma" ou "todas"), etiqueta combinada com filtro por responsável ou por tipo de contrato, e alvo por lista de clientes escolhidos à mão.
- Exceção por cliente dentro da etiqueta (tirar um cliente do alvo sem tirar a etiqueta dele), pausar ou encerrar só para um cliente, e regra, responsável ou modelo diferente por cliente, a menos que o G2 escolha essa opção na pergunta 4.
- Trocar o tipo do alvo de uma recorrência existente, a menos que o G2 escolha essa opção na pergunta 5.
- Gerar retroativamente para o cliente que ganha a etiqueta ou é reativado; cancelar ou apagar as tarefas abertas do cliente que perde a etiqueta ou é inativado.
- Renomear uma etiqueta em todos os clientes de uma vez (cadastro de etiquetas): as etiquetas continuam texto livre em cada cliente (RF-CLI-07).
- Aviso por e-mail ou no sino a cada tarefa gerada: a recorrência continua sem aviso, como hoje.
- Agrupar o volume na outbox e no feed (limitação aceita): uma ocorrência de 500 clientes gera 500 eventos de tarefa criada; como o tick processa até 1.000 mensagens da outbox por execução, o seguimento automático do responsável pode levar mais de um tick, e o feed de atividade recebe uma linha por tarefa, sem agrupar.
- Converter recorrências por cliente que já existem numa recorrência por etiqueta.
- Recorrência por etiqueta nos dados fictícios da demonstração, dos exemplos e das capturas do manual.
- Mudança na recorrência por cliente (contrato pelo id, responsável fixo), além do necessário para a idempotência por cliente.

## 4. Perguntas ao Daniel (G2)

1. **Contrato das tarefas geradas.** Hoje o apontamento numa tarefa de recorrência consome o contrato escolhido na recorrência, que é de um cliente só; na recorrência por etiqueta cada cliente tem os seus. Recomendo **escolher na recorrência o tipo de contrato** (MENSAL_FIXO, BANCO_HORAS, AVULSO ou "sem contrato") e, a cada apontamento, consumir **o contrato daquele tipo do cliente da tarefa vigente na data do apontamento e não SUSPENSO**; sem ele, avulso (F18-47 a F18-50). Como RF-CTR-02 garante no máximo um ATIVO de cada tipo no mesmo período, não há escolha ambígua, e a renovação do contrato (um termina, outro começa) não exige editar a recorrência. A tarefa é gerada mesmo para o cliente sem o contrato, que a tela marca (F18-21, F18-36). Opções: (a) congelar o contrato na geração da tarefa (o vigente na data de referência), e não na data do apontamento; (b) não gerar a tarefa para o cliente sem contrato do tipo; (c) sem escolha de tipo: o único contrato vigente do cliente, e avulso quando ele tem mais de um; (d) sempre avulso na recorrência por etiqueta.
2. **Responsável das tarefas.** Recomendo **o responsável interno do cliente** (RF-CLI-06) e, sem ele ou com ele fora da equipe, **o responsável da recorrência** (opcional); sem os dois, a tarefa nasce sem responsável (F18-34, F18-35). É o caso típico de escritório em que cada cliente tem o seu contador. Opções: (a) sempre o responsável fixo da recorrência, como hoje; (b) a recorrência escolhe o modo, "fixo" ou "do cliente"; (c) sempre o do cliente, e sem ele a tarefa nasce sem responsável.
3. **Como a etiqueta é comparada e etiqueta sem clientes.** Recomendo **a grafia exata, depois de aparada**, como o filtro da lista de clientes, o relatório de horas e as sugestões de `GET /clientes/etiquetas` (F18-20), para a lista "clientes no alvo" bater com a lista de clientes filtrada; e **aceitar etiqueta que nenhum cliente tem hoje**, com o aviso na tela (F18-05, F18-56), para quem cadastra a recorrência antes de etiquetar os clientes. Opções: (a) ignorar maiúsculas e acentos ("Condomínio" = "condominio"), diferente do filtro da lista; (b) recusar com `400` a etiqueta que nenhum cliente ativo tem.
4. **Pausar e encerrar valem para o grupo todo.** Recomendo **sim**: pausar, retomar, encerrar e editar valem para todos os clientes do alvo, e quem não deve receber sai do alvo tirando a etiqueta (F18-39, F18-40). Opções: (a) exceções por cliente na recorrência (lista de clientes excluídos, mesmo com a etiqueta); (b) pausar por cliente.
5. **Trocar o alvo de cliente para etiqueta (ou o contrário) numa recorrência existente.** Recomendo **não**: o tipo do alvo fica fixo, como o cliente hoje (F18-10, F18-63); para mudar, encerra-se uma e cria-se outra. Trocar de um cliente para uma etiqueta muda o contrato (id → tipo), o responsável e o histórico de quem recebeu o quê. A etiqueta de uma recorrência por etiqueta pode ser editada (F18-09). Opções: (a) permitir a troca, valendo a partir da próxima ocorrência, com o contrato e o responsável pedidos de novo; (b) etiqueta também fixa depois de criada.
6. **Histórico das ocorrências.** Recomendo **no detalhe da recorrência**, as ocorrências geradas por data, com cada cliente, a tarefa e a situação, e filtro por cliente (F18-52). Opções: (a) também na ficha do cliente, uma seção "Tarefas recorrentes" com as recorrências que o alcançam e as tarefas geradas para ele; (b) sem histórico novo: as tarefas geradas já aparecem na lista de tarefas, filtrada pelo cliente, com a marca "recorrente".
7. **Lista, agenda, Panorama e calendário.** Recomendo **um item por recorrência e por data**, com a etiqueta e a quantidade de clientes no lugar do cliente, entrando no filtro por cliente se ele está no alvo hoje e no filtro por responsável se a pessoa seria responsável por ao menos uma tarefa (F18-55, F18-57 a F18-59). Opções: (a) um item por cliente do alvo em cada data (a agenda e o calendário mostram cada tarefa prevista, mas uma etiqueta com 40 clientes enche o dia); (b) a recorrência por etiqueta fica fora da agenda e do calendário, que mostram só as tarefas já geradas.
8. **Volume.** O RNF-DES-03 pede o agendador em menos de 1 min por execução, sem falar em quantos clientes uma etiqueta alcança. Recomendo **sem limite de clientes por etiqueta** e o RNF-DES-03 medido com **500 clientes ativos no alvo, somando as recorrências por etiqueta de uma empresa, com uma ocorrência devida para todas e também com o agendador parado por dias** (F18-46), além do volume de hoje; cada execução gera até **um teto de tarefas** (o número fica para o design) e o resto sai nas seguintes, na ordem das datas, sem duplicar nem pular (F18-37). Opções: (a) limite de clientes por recorrência (ex.: 200), com `400` ao criar e aviso quando a etiqueta passa dele; (b) outro número de referência para a medida.

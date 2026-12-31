# Especificação de Requisitos de Software (ERS)
## Acordu — Gestão de Atendimento, Execução e Contratos para Prestadores de Serviço — v1

| | |
|---|---|
| **Versão** | 0.1 (rascunho para revisão) |
| **Data** | 25/11/2026 |
| **Produto** | Acordu |
| **Norma de referência** | ABNT NBR ISO/IEC/IEEE 29148:2018 (estrutura de SRS), forma condensada |
| **Documento de origem** | `estrategia-produto-acordu.md` (visão, público, posicionamento) |
| **Status** | Em elaboração |

---

## 1. Introdução

### 1.1 Propósito
Especificar os requisitos do release **v1** do Acordu: um sistema para pequenos prestadores de serviço registrarem as solicitações dos seus clientes, executarem o trabalho em tarefas e projetos, apontarem as horas gastas contra o contrato de cada cliente e **darem transparência ao cliente** por meio de um portal. O documento serve de base para a implementação e para a verificação do produto.

### 1.2 Escopo
Aplicação web (SPA) apoiada por uma API REST, **multi-tenant** desde o início (SaaS).

- **Faz no v1:** cadastro/autenticação e multiusuário (RBAC); clientes e contatos; contratos (mensal fixo, banco de horas, avulso) com SLA; solicitações com protocolo, status e SLA; tarefas, projetos e apontamento de horas; tarefas recorrentes; portal do cliente (status externo, SLA, extrato de horas, aprovação de entrega); registro de solução e sugestão de solicitações semelhantes já resolvidas; notificações por e-mail; entrada de solicitação por e-mail, com a resposta aos avisos na conversa (F15); dashboard interno; relatório interno de horas com exportação CSV (F16).
- **Não faz no v1:** entrada de solicitação por WhatsApp (#184), base de conhecimento com artigos publicados, projeção do contrato, relatório mensal em PDF (todos **v2**); faturamento/cobrança, NFS-e, IA (rascunho de artigos, triagem, resumo) (**v3+**); app mobile nativo.

### 1.3 Visão geral do produto

**1.3.1 Perspectiva.** Sistema novo, escrito do zero, sem reaproveitar código, schema, telas ou documentação de nenhum sistema anterior (ver `estrategia-produto-acordu.md` §1). Arquitetura API-first; base técnica no ADR 0001.

**1.3.2 Funções.** Ver Seção 3.2 e o diagrama de casos de uso (Seção 2).

**1.3.3 Usuários.**

| Perfil | Quem é | Acessa |
|---|---|---|
| **Gestor** (papel Dono) | Sócio/gerente do prestador | Tudo, incluindo usuários, papéis, contratos e configuração. |
| **Atendente/Executor** (papel Membro) | Equipe do prestador | Solicitações, tarefas, projetos, apontamentos, clientes. |
| **Leitor** | Estagiário, sócio passivo | Somente leitura interna. |
| **Contato do cliente** (papel Cliente) | Pessoa da empresa atendida | Apenas o portal, restrito ao **seu** cliente. |
| **Operação** (F14) | Quem opera o Acordu no fornecedor | Apenas a área de operação (RF-NEB-01): situação das empresas, convites e lista de espera; nunca os dados de negócio dos prestadores. |

**1.3.4 Limitações.** Planos gratuitos de serviços gerenciados (Cloud Run, Neon, Cloudflare; ADR 0010, com plano de escala). Cold start depois de ociosidade, atualização da agenda e do quadro por consulta a cada 30 s no nível 0 e alertas de SLA com até 15 min de atraso. Disponibilidade *best-effort* no v1.

### 1.4 Definições
Ver Apêndice B.

---

## 2. Casos de uso (visão geral)

```plantuml
@startuml
left to right direction
skinparam packageStyle rectangle
actor "Atendente/Executor" as A
actor "Gestor (Dono)" as G
actor "Contato do cliente" as C
actor "Agendador\n(sistema)" as S
rectangle "Acordu (v1)" {
  usecase "Autenticar" as UC1
  usecase "Gerenciar clientes e contatos" as UC2
  usecase "Gerenciar contratos e SLA" as UC3
  usecase "Registrar/triar solicitação" as UC4
  usecase "Executar tarefas e projetos" as UC5
  usecase "Apontar horas" as UC6
  usecase "Concluir solicitação com solução" as UC7
  usecase "Configurar tarefas recorrentes" as UC8
  usecase "Gerar tarefas recorrentes" as UC9
  usecase "Visualizar dashboard interno" as UC10
  usecase "Gerenciar usuários e papéis" as UC11
  usecase "Abrir e acompanhar solicitação (portal)" as UC12
  usecase "Consultar extrato do contrato (portal)" as UC13
  usecase "Aprovar/reprovar entrega (portal)" as UC14
}
G --|> A
A --> UC1
A --> UC2
A --> UC4
A --> UC5
A --> UC6
A --> UC7
A --> UC8
A --> UC10
G --> UC3
G --> UC11
C --> UC1
C --> UC12
C --> UC13
C --> UC14
S --> UC9
UC4 ..> UC5 : <<extend>>
UC6 ..> UC13 : alimenta
@enduml
```

---

## 3. Requisitos específicos

Convenções: **RF** = requisito funcional, **RNF** = não funcional. Verificação: **I** = Inspeção, **D** = Demonstração, **T** = Teste, **A** = Análise. Requisitos marcados **(v2)** estão aqui para rastreabilidade, fora do escopo do v1.

### 3.1 Interfaces externas
- **Usuário:** SPA responsiva; o **portal do cliente** é uma área da mesma SPA com layout e rotas próprias (`/portal`), otimizada para celular.
- **Software:** API REST autenticada (JSON); e-mail transacional (Resend); recebimento de e-mail para a entrada de solicitações (F15; provedor e forma de entrega no design do F15, sem SDK, ADR 0010); armazenamento de anexos em objeto (S3-compatível — Cloudflare R2).
- **Dados:** PostgreSQL 17 gerenciado (Neon), banco próprio do Acordu.
- **Localização:** pt-BR, fuso configurável por tenant (padrão `America/Sao_Paulo`), formatos brasileiros.

### 3.2 Requisitos funcionais

**Autenticação, tenant e multiusuário** — desenho do ADR 0001, transporte da sessão no ADR 0007
| ID | Requisito | Verif. |
|---|---|---|
| RF-AUT-01 | Cadastro por e-mail e senha, criando o Tenant (prestador) e o vínculo como Dono. | T |
| RF-AUT-02 | Login por e-mail/senha com access token (JWT) curto + refresh token revogável. | T |
| RF-AUT-03 | Toda requisição resolve o `TenantId` **ativo** do token e restringe o acesso aos dados desse tenant. | T |
| RF-AUT-04 | Confirmação de e-mail, política de senha e lockout. | T |
| RF-AUT-05 | Usuário com vínculos em vários tenants troca o tenant ativo, com reemissão do token. | T |
| RF-AUT-06 | **Envio a terceiros exige e-mail confirmado** (04/11): enquanto quem criou a empresa não confirmar o e-mail, a empresa não envia e-mail a ninguém além dele. Convites da equipe e do portal e link do portal são recusados com erro próprio; avisos automáticos por e-mail a contatos e à equipe não saem, exceto os do próprio criador (decisão 8 da spec do F9, 04/11); o sino interno não muda. O login e o uso do sistema continuam liberados (decisão de 09/10). Quem cria a empresa por convite do fornecedor (RF-AUT-08) já entra com o e-mail confirmado e a empresa liberada para enviar, porque o convite chegou por esse e-mail, como nos convites da equipe e do portal; por isso essa empresa não cai no expurgo do RF-AUT-07 (F14n, 23/11). | T |
| RF-AUT-07 | **Expurgo de cadastro abandonado** (04/11): empresa cujo criador não confirmou o e-mail em 7 dias e que não tem nenhum dado cadastrado além do que o registro cria é apagada, com o usuário, se ele não tiver vínculo com outra empresa. Roda no job diário. | T |
| RF-AUT-08 | **Cadastro controlado** (F14, 13/11): o cadastro funciona em um de dois modos, escolhido pelo fornecedor. **Por convite:** só cria empresa quem tem um convite de empresa válido emitido pelo fornecedor (uso único, com validade, revogável); sem convite, a tela de cadastro oferece a **lista de espera**, que o fornecedor transforma em convite. **Aberto:** como no RF-AUT-01. Nos dois valem o Turnstile e o limite por IP (RNF-SEG-10). O convite vale 7 dias e o cadastro usa o e-mail dele; 90 dias depois de usado, revogado ou vencido, o convite (e o e-mail nele) é apagado (#213, 25/11); a lista de espera pede nome, e-mail, nome da empresa e mensagem opcional, e o fornecedor escolhe quem convidar. O lançamento começa por convite; o modo aberto é o futuro (G2 do F14, 13/11). | T |
| RF-AUT-09 | **Um teste por CPF/CNPJ** (F14, 13/11): o cadastro pede o CPF ou o CNPJ da empresa (dígitos validados, CNPJ alfanumérico aceito); um documento que já teve teste, em qualquer empresa e mesmo depois do expurgo, não abre outro, salvo liberação do fornecedor. Exceção: a empresa apagada como cadastro abandonado (RF-AUT-07) libera o documento, porque o teste não foi usado. Depois do expurgo fica só um hash do documento, fora dos tenants (G2 do F14, 13/11). | T |
| RF-AUT-10 | **E-mail descartável bloqueado** (F14, 13/11): o cadastro e a lista de espera recusam e-mail de domínio descartável, por uma lista de domínios mantida no Acordu; o convite de empresa da área de operação também não sai para ele (#224). | T |
| RF-AUT-11 | **Termos de uso e política de privacidade** (F14, 13/11): páginas públicas, com versão e data de vigência, com link no cadastro, no aceite de convite, no login, no portal e na lista de espera. O cadastro e o aceite de convite da equipe exigem o aceite, registrado por pessoa com a versão de cada texto, o nome do fornecedor que ele trazia e a data. Nova versão pede "ciente" no próximo acesso, sem bloquear o uso (G2 do F14, 13/11); trocar o nome do fornecedor também (ADR 0017, 02/12). Enquanto os textos não estão publicados (configuração do lançamento, a mesma no front e na API), as páginas e os links ficam escondidos, o cadastro e o aceite de convite não pedem aceite e nenhum aceite é registrado; publicados, quem não tem aceite recebe o "ciente" no próximo acesso, sem bloquear o uso (F14, 18/11). | T |
| RF-AUT-12 | **Troca de senha pela conta** (#317; F20, 23/12; perguntas 2 e 5 da spec do F20, decididas pelo Daniel em 23/12): com a sessão aberta, a pessoa (equipe ou contato com conta) troca a senha informando a atual e uma nova com a política do cadastro, diferente da atual. As outras sessões da conta, em todas as empresas e no portal, caem na requisição seguinte; a atual continua. A senha atual errada conta para o bloqueio do login; as tentativas têm limite próprio por conta e por IP. A conta recebe um e-mail avisando, com o canal do fornecedor. Vale com a empresa só leitura (é da pessoa, RF-EMP-02). | T |
| RF-AUT-13 | **Troca de e-mail pela conta** (#317; F20, 23/12; pergunta 4 da spec do F20, decidida pelo Daniel em 23/12): a pessoa da equipe pede a troca informando o e-mail novo e a senha; a troca só vale quando o endereço novo confirma por link (48 h); até lá a conta entra com o e-mail atual, e um novo pedido ou o cancelamento invalida o link. O e-mail atual, se confirmado, recebe aviso no pedido (com um link que cancela a troca) e na confirmação. E-mail inválido, igual ao atual ou descartável (RF-AUT-10) é recusado no campo; o que já é de outra conta não é revelado (mesma resposta; o endereço recebe aviso sem link). Confirmar o novo confirma o e-mail da conta (RF-AUT-06, RF-AUT-07). O e-mail do contato no cadastro do prestador não muda. | T |
| RF-AUT-14 | **Sessões abertas** (#317; F20, 23/12; perguntas 2 e 3 da spec do F20, decididas pelo Daniel em 23/12): a pessoa vê as sessões abertas da própria conta (navegador e sistema, a empresa ou o portal em que estão, quando abriu, o último uso, qual é a atual) e encerra uma ou todas as outras; a encerrada cai na requisição seguinte. Renovar e trocar de empresa não abrem sessão nova. Nunca se vê nem se encerra sessão de outra conta (404). Os dados da sessão são apagados até 30 dias depois do fim e saem com a conta no expurgo; a política de privacidade (RF-AUT-11) diz o que se guarda e por quanto tempo. | T |
| RF-AUT-15 | **Segundo fator por aplicativo** (#317; F20, 23/12; perguntas 6, 7, 9 e 10 da spec do F20, decididas pelo Daniel em 23/12): opcional por conta, ligado com a senha e um código do aplicativo autenticador (TOTP), com 10 códigos de recuperação de uso único mostrados uma vez. Com ele ligado, o login, o aceite de convite com conta existente e a abertura da sessão de operação pedem o código depois da senha certa (renovar e trocar de empresa não); os erros de código somam no bloqueio do login; código já usado não entra de novo. Desligar e gerar códigos novos pedem a senha e o código; ligar, desligar e usar um código de recuperação geram e-mail à conta. A redefinição de senha não desliga o segundo fator; quem perdeu o aplicativo e os códigos pede ao fornecedor, que desliga pela área de operação. Os operadores precisam dele ligado. | T |
| RF-USR-01 | Convidar usuário interno por e-mail com um papel; aceitar cria conta ou adiciona vínculo. | T |
| RF-USR-02 | Remover usuário e alterar papel; garantir **≥ 1 Dono** por tenant. | T |
| RF-USR-03 | Autorizar cada ação por permissão (RBAC granular); sem permissão → 403. | T |
| RF-USR-04 | Semear os papéis padrão Dono, Membro, Leitor e **Cliente**. | D |

**Situação da empresa** (F14, 13/11)
| ID | Requisito | Verif. |
|---|---|---|
| RF-EMP-01 | Toda empresa tem uma **situação**: TESTE (nasce assim no cadastro, com data de fim do teste), ATIVA, VENCIDA ou CANCELADA. TESTE vira VENCIDA sozinha no job diário quando o fim do teste passa; ativar, prorrogar o teste, cancelar e reativar só pelo fornecedor (RF-NEB-01), sem cobrança no v1. Sem limite de pessoas na equipe durante o teste (10/11). Teste de 30 dias corridos (G2 do F14, 13/11). | T |
| RF-EMP-02 | **Só leitura** em VENCIDA e CANCELADA: a equipe e o portal continuam lendo o que já podiam, mas nada da empresa é gravado (erro próprio, depois da checagem de permissão), nenhum e-mail sai (exceto os avisos da situação aos Donos, RF-EMP-04) e os jobs (recorrências, alertas, fechamento automático) não agem nela. O que é só da pessoa segue (conta, sino, preferências de aviso, link da agenda, seguir itens); aceitar convite da equipe ou do portal não. Voltar a ATIVA restaura tudo, sem gerar retroativamente. A situação de uma empresa nunca afeta outra, mesmo para quem tem vínculo nas duas. | T |
| RF-EMP-03 | **Expurgo da empresa vencida ou cancelada:** passado o prazo desde o vencimento ou o cancelamento, o job diário apaga a empresa inteira (dados, anexos, vínculos, sessões), com as contas que não tiverem vínculo com outra empresa, como no RF-AUT-07. Prazo de 30 dias (G2 do F14, 13/11). | T |
| RF-EMP-04 | **Avisos da situação:** a equipe vê na tela quanto falta para o fim do teste e, na empresa só leitura, desde quando e até quando os dados ficam; os Donos recebem e-mail antes do vencimento, no vencimento e antes do expurgo. Faixa nos últimos 7 dias do teste; e-mail 7 e 1 dia antes do fim do teste, no vencimento e 7 dias antes do expurgo (G2 do F14, 13/11). Canal do fornecedor nos avisos e nos textos: `contato@acordu.app.br`. | T |
| RF-EMP-05 | **Dados de exemplo:** uma empresa em teste ainda sem dados pode carregar um conjunto fictício (clientes, contratos, solicitações, tarefas, horas) e apagá-lo depois, sem e-mail a ninguém. | T |

**Área de operação** (F14, 13/11)
| ID | Requisito | Verif. |
|---|---|---|
| RF-NEB-01 | Área restrita à operação, inalcançável por usuários de empresas e contatos (404): lista as empresas com a situação e as datas; ativa, prorroga o teste, cancela e reativa; emite, reenvia e revoga convites de empresa; trata a lista de espera; libera um CPF/CNPJ para novo teste; desliga o segundo fator de uma conta pelo e-mail, depois de conferir fora do sistema que é a pessoa (F20, 23/12; RF-AUT-15, ADR 0021). Mostra só dados da relação com o fornecedor (nome, documento, situação, datas, criador, tamanho da equipe), nunca dados de negócio dos prestadores (RNF-PRIV-01). Toda ação fica registrada com quem e quando. | T |
| RF-NEB-02 | **Empresa de demonstração**, criada e restaurada pela área de operação com dados fictícios, para mostrar o produto: nunca vence nem é expurgada e não envia e-mail para fora. Entra quem o fornecedor indicar, com conta existente, como Dono (G2 do F14, 13/11). | T |

**Clientes e contatos**
| ID | Requisito | Verif. |
|---|---|---|
| RF-CLI-01 | Criar, editar, inativar e reativar clientes (reativação decidida em 16/10; o acesso ao portal não volta sozinho): nome (como a equipe chama o cliente), razão social, CPF/CNPJ (CNPJ numérico ou alfanumérico, IN RFB 2.229/2024; ampliado em 04/11), inscrição estadual (número ou ISENTO), e-mail e telefone gerais, endereço (CEP, logradouro, número, complemento, bairro, cidade, UF) e observações; só o nome é obrigatório. Ampliado em 16/10. | T |
| RF-CLI-02 | Criar, editar, inativar e reativar contatos de um cliente (nome, e-mail, telefone, cargo). Ajustado (#319, F23, 31/12; pergunta 4 da spec do F23 até o G2): a equipe pode desligar, por contato, os lembretes do RF-NOT-07; nascem permitidos. | T |
| RF-CLI-03 | Conceder acesso ao portal a um contato (convite por e-mail), criando `Usuario` + `Vinculo` com papel Cliente e escopo no `ClienteId`. | T |
| RF-CLI-04 | Definir, por contato, se ele vê **só as próprias solicitações** ou **todas as do seu cliente**. | T |
| RF-CLI-05 | Revogar o acesso de um contato ao portal sem apagar seu histórico. | T |
| RF-CLI-06 | Definir o **responsável interno** do cliente (alguém da equipe), sugerido como responsável das solicitações novas dele, e filtrar a lista por responsável. Decidido em 16/10. | T |
| RF-CLI-07 | Marcar clientes com até 10 **etiquetas** livres (ex.: "condomínio", "varejo") e filtrar a lista por etiqueta, com as etiquetas em uso sugeridas. Decidido em 16/10. | T |
| RF-CLI-08 | **Preenchimento pelo CNPJ** (04/11): ao completar um CNPJ válido no cadastro do cliente, o formulário consulta uma API pública de dados abertos da Receita e preenche razão social, nome (nome fantasia, se houver), endereço e, se vazios, e-mail e telefone gerais, **sem sobrescrever o que já foi digitado**. Situação cadastral diferente de ativa gera aviso, sem bloquear. Falha ou indisponibilidade da consulta não impede o cadastro. Inscrição estadual continua manual. **CPF não é consultado** (dado pessoal, sem API pública; só a validação dos dígitos). | T |
| RF-CLI-09 | **Importar clientes por CSV** (#318, F21, 28/12; perguntas 1 a 10 da spec do F21): quem tem `cliente.gerenciar` baixa um modelo e envia um arquivo com os campos do RF-CLI-01, o responsável interno e as etiquetas, com a validação do cadastro. Cliente que já existe na empresa (mesmo documento ou, sem documento num dos lados, mesmo nome) é pulado, nunca alterado. O CSV exportado da lista de clientes (RF-LIS-04) é aceito, dentro dos limites do RF-CLI-11 e sem as linhas de clientes de exemplo. | T |
| RF-CLI-10 | **Importar contatos por CSV** (#318, F21, 28/12; perguntas 3 e 11 da spec do F21): um segundo arquivo, com cada contato ligado a um cliente ativo já cadastrado pelo documento ou pelo nome dele, com a validação do RF-CLI-02; contato ativo com o mesmo e-mail no cliente é pulado. Não envia convite nem dá acesso ao portal. | T |
| RF-CLI-11 | **Prévia e linhas recusadas da importação** (#318, F21, 28/12; perguntas 2 e 4 a 6 da spec do F21): nada é gravado antes de a pessoa ver, por linha, o que é novo, o que já existe e o que tem erro, e confirmar. A confirmação confere de novo e grava as linhas válidas juntas (todas ou nenhuma), sem duplicar se repetida; as recusadas voltam num CSV com os erros, que pode ser corrigido e reenviado. Até 1.000 linhas e 2 MB por arquivo; UTF-8 ou Windows-1252, com `;` ou vírgula. | T |
| RF-CLI-12 | **Anonimizar contato a pedido do titular** (#316, F22, 29/12; valores das perguntas 1 a 5 e 8 da spec do F22): quem tem `cliente.gerenciar` apaga, com confirmação e sem volta, o nome, o e-mail, o telefone e o cargo de um contato, ativo ou inativo, que passa a aparecer com um rótulo neutro e numerado e não pode mais ser editado, reativado nem convidado. O acesso ao portal, os convites pendentes e os links deixam de valer na hora; a conta do portal sem outro uso é apagada, e a que tem outro uso fica, sem revelar isso ao prestador. O histórico (solicitações, mensagens, anexos, leituras de entrega) continua, com o rótulo, na equipe e no portal. O mesmo e-mail cadastrado depois é um contato novo, sem ligação com o histórico. | T |

**Contratos e SLA**
| ID | Requisito | Verif. |
|---|---|---|
| RF-CTR-01 | Criar contrato para um cliente, de um dos tipos: **MENSAL_FIXO** (com franquia de horas opcional), **BANCO_HORAS** (saldo de horas contratado) ou **AVULSO** (sem franquia). | T |
| RF-CTR-02 | Contrato tem vigência (início, fim opcional) e status (ATIVO, SUSPENSO, ENCERRADO); um cliente pode ter vários contratos, mas no máximo **um ATIVO de cada tipo** no mesmo período. | T |
| RF-CTR-03 | Contrato define **política de SLA**: prazo de primeira resposta e de resolução **por prioridade** (baixa, média, alta, urgente), em horas úteis. | T |
| RF-CTR-04 | Tenant define **horário comercial** e feriados; o relógio do SLA conta apenas horas úteis. | T |
| RF-CTR-05 | Consumo do contrato por **período de apuração mensal** (MENSAL_FIXO) ou **saldo corrente** (BANCO_HORAS), calculado a partir dos apontamentos faturáveis. | T |
| RF-CTR-06 | Registrar **ajuste de saldo** manual em banco de horas (recarga, estorno), com motivo e autor. | T |
| RF-CTR-07 | Alertar internamente quando o consumo atingir limiares configuráveis (padrão 80% e 100%). | T |
| RF-CTR-08 | **Evolução do consumo do contrato** (#185; F19, 17/12; pergunta 5 da spec do F19 até o G2): a página do contrato mostra, além do mês aberto, um gráfico dos últimos 12 meses da vigência até ele, cada mês com os números do consumo daquele mês (RF-CTR-05: consumido × franquia + ajustes no MENSAL_FIXO; consumido e saldo acumulado no fim do mês no BANCO_HORAS; só o consumido no AVULSO e no MENSAL_FIXO sem franquia), com o mês que passou destacado também em texto; escolher um mês abre aquele mês. Gráfico com alternativa em texto (RNF-ACE-01). | T |

**Solicitações**
| ID | Requisito | Verif. |
|---|---|---|
| RF-SOL-01 | Registrar solicitação (título, descrição, cliente, contato solicitante, prioridade, categoria, contrato), pela equipe ou pelo portal. | T |
| RF-SOL-02 | Gerar **número de protocolo sequencial por tenant** (ex.: #1042), imutável. | T |
| RF-SOL-03 | Ciclo de status interno: ABERTA → EM_ANDAMENTO ↔ AGUARDANDO_CLIENTE / AGUARDANDO_TERCEIRO → RESOLVIDA → FECHADA; CANCELADA a partir de qualquer estado não final; transições inválidas são rejeitadas. A primeira resposta ao cliente, uma tarefa criada nela ou uma tarefa dela que passa a FAZENDO (inclusive pelo cronômetro) tiram a solicitação de ABERTA para EM_ANDAMENTO; resolver e cancelar podem concluir ou cancelar junto as tarefas abertas (F11). | T |
| RF-SOL-04 | Atribuir responsável (usuário interno) e categorias configuráveis pelo tenant. | T |
| RF-SOL-05 | Calcular o SLA: prazos de primeira resposta e resolução a partir da política do contrato; **pausar** o relógio em AGUARDANDO_CLIENTE; marcar em risco (≥ 75% do prazo) e violado. | T |
| RF-SOL-06 | Linha do tempo com comentários e anexos; cada item tem visibilidade **INTERNA** ou **EXTERNA**. Na tela, a resposta ao cliente (EXTERNA) vem marcada (F11, 06/11); na API, sem visibilidade, vale INTERNA. A resposta pode já pôr a solicitação em AGUARDANDO_CLIENTE ("Enviar e aguardar"). | T |
| RF-SOL-07 | Primeira resposta = primeiro comentário EXTERNO da equipe; registra o momento para o SLA. | T |
| RF-SOL-08 | Uma solicitação pode originar **uma ou mais tarefas**; seu tempo total é a soma dos apontamentos dessas tarefas. | T |
| RF-SOL-09 | Resolução automática para FECHADA após N dias em RESOLVIDA sem manifestação do cliente (padrão 5 dias). | T |
| RF-SOL-10 | Reabrir solicitação RESOLVIDA (equipe ou cliente) dentro do prazo do RF-SOL-09. | T |
| RF-SOL-11 | **Solicitação por e-mail** (F15, 25/11; era v2): cada empresa tem um endereço de entrada próprio, com uma parte aleatória que não sai do nome (a empresa de demonstração não tem), que a equipe vê nas configurações e quem tem `configuracao.gerenciar` liga ou desliga (desligado por padrão; ligar e desligar vão à trilha). Ligado, o e-mail de um contato conhecido (e-mail de exatamente um contato ativo, de cliente ativo, com o remetente autenticado) abre solicitação com protocolo e origem EMAIL: assunto → título, corpo em texto → descrição, anexos dentro da política (RNF-SEG-07) como primeira mensagem do contato, contrato como no portal. A resposta do contato a um aviso (RF-NOT-06) entra como mensagem EXTERNA na conversa da solicitação certa (*threading* pelo endereço da conversa, o destinatário; nunca pelo "#N" do assunto nem pelos cabeçalhos `In-Reply-To`/`References`; design do F15, D3), sem a citação do e-mail anterior, com os efeitos de uma resposta pelo portal (RF-POR-05); em FECHADA ou CANCELADA não entra (RF-SOL-13) e abre uma solicitação nova do mesmo cliente, para quem respondeu, com o título "Continuação: <título da anterior>" e que cita a anterior. Também vale resposta de outro contato ativo do mesmo cliente. Empresa só leitura não grava nem responde nada (RF-EMP-02). Valores e escolhas do G2 do F15 (PR #234: recomendações das perguntas 1 a 11 da spec). | T |
| RF-SOL-12 **(v2)** | Criar solicitação a partir de WhatsApp (API oficial via provedor). | T |
| RF-SOL-13 | Solicitação FECHADA ou CANCELADA não recebe resposta ao cliente nem anexo, da equipe ou do portal; nota interna da equipe sem anexo continua (registro posterior). RESOLVIDA segue aberta à conversa enquanto pode ser reaberta. (F11, 06/11) | T |
| RF-SOL-14 | **Canal de cada mensagem** (F15, 25/11): toda mensagem da conversa guarda por onde entrou (Acordu, pela equipe no app; Portal; E-mail; WhatsApp no #184), mostrado à equipe e, nas mensagens EXTERNAS, ao contato. As mensagens anteriores ao F15 ficam Portal (do contato) ou Acordu (da equipe). | T |
| RF-SOL-15 | **Triagem dos e-mails não identificados** (F15, 25/11): o e-mail ao endereço de entrada que não dá para atribuir a um contato (remetente desconhecido, contato ou cliente inativo, contato em mais de um cliente, remetente que falha na autenticação, resposta de quem não é contato do cliente da solicitação) não cria nada sozinho: entra numa triagem da empresa, sem resposta ao remetente. Quem tem `solicitacao.criar` converte em solicitação (escolhendo cliente e contato, ou cadastrando o remetente como contato, o que exige também `cliente.gerenciar`), junta a uma solicitação aberta à conversa (com `solicitacao.comentar`) ou descarta, com registro na trilha; item não tratado em 30 dias é apagado no diário, com os anexos, também na empresa só leitura (pergunta 9 do G2 do F15; F15k). | T |
| RF-SOL-16 | **Trocar o contato da solicitação** (#411, F23, 31/12; valores das perguntas 5 e 6 da spec do F23 até o G2): quem tem `solicitacao.editar` define ou troca o contato de uma solicitação não encerrada por outro contato ativo do mesmo cliente, sem mudar status, SLA nem prazos. O novo passa a receber os avisos e a ver a solicitação no portal, com a conversa EXTERNA inteira, e recebe um e-mail avisando; o antigo deixa de receber avisos e de vê-la, salvo com o escopo de todas do cliente (RF-CLI-04), e os links sem senha dele para ela são revogados na hora. As mensagens e leituras continuam com quem as fez. A resposta por e-mail do antigo segue a regra de colega do RF-SOL-11. A troca fica na auditoria e no feed de atividade. | T |

**Tarefas e projetos**
| ID | Requisito | Verif. |
|---|---|---|
| RF-TAR-01 | Criar tarefa (título, descrição, responsável, prazo, estimativa em horas) avulsa, vinculada a uma solicitação e/ou a um projeto. Depois de criada, a tarefa pode entrar, trocar ou sair de projeto, desde que seja um projeto em andamento do mesmo cliente (F11d). | T |
| RF-TAR-02 | Status de tarefa: A_FAZER → FAZENDO → CONCLUIDA; CANCELADA. Visualização em lista e **quadro (kanban)**. | T |
| RF-TAR-03 | Checklist de subitens dentro da tarefa. | D |
| RF-TAR-04 | Marcar tarefa como **visível ao cliente** (aparece no portal quando vinculada a uma solicitação dele). | T |
| RF-PRJ-01 | Criar projeto para um cliente (nome, contrato, prazo, estimativa total de horas) e agrupar tarefas. O projeto pode nascer de uma solicitação, levando as tarefas abertas dela, e ser concluído ou cancelado junto com as tarefas abertas (F11e). | T |
| RF-PRJ-02 | Exibir progresso do projeto: tarefas concluídas/total e horas apontadas × estimadas. | T |

**Planejamento e agenda** — incluído em 14/10 (marco 13)
| ID | Requisito | Verif. |
|---|---|---|
| RF-PLN-01 | Capacidade semanal por pessoa da equipe (padrão 40h, de 0 a 168h), editável por quem gerencia papéis. | T |
| RF-PLN-02 | Planejar o dia em que a tarefa será feita, separado do prazo; projeto com início planejado opcional. | T |
| RF-PLN-03 | Agenda da equipe num período: solicitações pelo prazo de SLA, tarefas, projetos, próximas ocorrências de recorrências e marcos de contrato, com os dias úteis e feriados; cada tipo só para quem pode lê-lo. | T |
| RF-PLN-04 | Capacidade da semana: horas planejadas × capacidade por pessoa, com a contagem do que está sem estimativa. | T |

**Colaboração da equipe** — incluído em 14/10 (marcos 14 a 16)
| ID | Requisito | Verif. |
|---|---|---|
| RF-COL-01 | Comentários internos em tarefas, com anexos; imutáveis, excluídos só pelo autor; nunca aparecem no portal. | T |
| RF-COL-02 | Mencionar pessoas da equipe em interações internas e comentários de tarefa, com aviso no sino e por e-mail. | T |
| RF-COL-03 | Seguir solicitações e tarefas (automático para criador, responsável, quem comenta e quem é mencionado; manual para os demais) e receber avisos de novas interações, comentários e mudanças de status. | T |
| RF-COL-04 | Agenda assinável (ICS) por pessoa e atualização em tempo real da agenda e do quadro. | T |
| RF-COL-05 | Feed de atividade da equipe e aba de arquivos do cliente com todos os anexos. | T |

**Apontamento de horas**
| ID | Requisito | Verif. |
|---|---|---|
| RF-APT-01 | Registrar apontamento numa tarefa: data, **duração em minutos** (ou início/fim), descrição, faturável (sim/não). | T |
| RF-APT-02 | Cronômetro na tarefa (iniciar/parar) que gera o apontamento ao parar; no máximo **um cronômetro ativo por usuário**. Pode começar num horário de até 12 h atrás e ter a duração ajustada ao parar; pode ser iniciado ao criar a tarefa; lembrete opcional no expediente e aviso de cronômetro esquecido (F12). | T |
| RF-APT-03 | Apontamento faturável consome o **contrato da solicitação/projeto** da tarefa; sem contrato, é registrado como avulso. | T |
| RF-APT-04 | Apontamento tem visibilidade ao cliente (padrão: visível se faturável e se a tarefa é visível ao cliente; o de tarefa não visível nasce não visível, no lançamento e no cronômetro, salvo se vier com descrição externa, e pode ser marcado visível; ajustado, #295); a descrição externa pode diferir da interna. | T |
| RF-APT-05 | Editar/excluir apontamento apenas pelo autor ou por quem tem permissão; **período fechado** (mês já apurado e marcado como fechado pelo gestor) bloqueia edição. | T |

**Tarefas recorrentes**
| ID | Requisito | Verif. |
|---|---|---|
| RF-REC-01 | Configurar modelo de tarefa recorrente: título, descrição, cliente, contrato, responsável, checklist, estimativa. | T |
| RF-REC-02 | Regra de recorrência: SEMANAL (dia da semana), MENSAL (dia do mês), TRIMESTRAL, ANUAL; antecedência de geração em dias; fim opcional. | T |
| RF-REC-03 | Agendador gera a tarefa na data devida, **idempotente** (no máximo uma tarefa por recorrência e data de referência; na recorrência por etiqueta, RF-REC-06, por recorrência, cliente e data de referência). | T |
| RF-REC-04 | Dia inexistente no mês (29–31) → **último dia do mês**. | T |
| RF-REC-05 | Pausar, retomar e encerrar a recorrência; pausar não gera tarefas retroativas ao retomar. | T |
| RF-REC-06 | **Recorrência por etiqueta** (#210; F18, 12/12; valores das perguntas 1 a 8 da spec do F18 até o G2): o alvo da recorrência pode ser uma **etiqueta de cliente** (RF-CLI-07) em vez de um cliente. Em cada ocorrência, o agendador gera uma tarefa para cada cliente **ativo** da empresa que tem a etiqueta no momento da geração, cada uma com o cliente dela; cliente que ganha a etiqueta ou é reativado entra a partir da próxima ocorrência gerada, sem retroativas, e cliente que a perde ou é inativado sai, com as tarefas já geradas intactas. Cada execução do agendador gera até um teto de tarefas; o resto sai nas execuções seguintes, na ordem das datas de referência, sem duplicar nem pular cliente nem data. As horas de cada tarefa consomem o contrato do cliente dela do tipo escolhido na recorrência, vigente na data do apontamento (RF-CTR-02, RF-APT-03); sem ele, avulso. O responsável de cada tarefa é o responsável interno do cliente (RF-CLI-06) e, sem ele, o da recorrência. Pausar, retomar, editar e encerrar valem para o grupo todo; o tipo do alvo não muda depois de criada. A equipe vê os clientes no alvo hoje (o contrato de cada um só com `contrato.ver`) e as ocorrências geradas por cliente. | T |

**Portal do cliente**
| ID | Requisito | Verif. |
|---|---|---|
| RF-POR-01 | Contato do cliente abre solicitação pelo portal (formulário com título, descrição, prioridade sugerida, anexos). | T |
| RF-POR-02 | Lista e detalhe das solicitações com **status externo**: Recebida (ABERTA), Em andamento (EM_ANDAMENTO, AGUARDANDO_TERCEIRO), Aguardando você (AGUARDANDO_CLIENTE), Concluída (RESOLVIDA, FECHADA), Cancelada. | T |
| RF-POR-03 | Exibir responsável, prazo de SLA e situação (no prazo / em risco / vencido) de cada solicitação. | D |
| RF-POR-04 | Exibir apenas comentários, anexos, tarefas e apontamentos **EXTERNOS**; nunca itens internos. | T |
| RF-POR-05 | Contato responde (comentário) e anexa arquivos; responder em AGUARDANDO_CLIENTE retorna a solicitação a EM_ANDAMENTO. | T |
| RF-POR-06 | Aprovar entrega (RESOLVIDA → FECHADA) ou reprovar (volta a EM_ANDAMENTO, com motivo obrigatório). | T |
| RF-POR-07 | **Extrato do contrato**: horas contratadas × consumidas no período (ou saldo do banco de horas) e lista de apontamentos visíveis, por data e solicitação. | T |
| RF-POR-08 | **Link de acesso por solicitação** (sem senha, token de uso limitado e expiração) para contatos sem conta no portal, com acesso só àquela solicitação. Ajustado (F23, 31/12; decisão D1 do design do F23 até o G2): o aviso automático que leva um link novo substitui o anterior, que não abre mais, sem derrubar a sessão que ele já abriu; revogar ou gerar outro à mão, trocar o contato, inativar e anonimizar cortam também essa sessão na hora. | T |
| RF-POR-09 | Identidade visual do tenant no portal (nome e logotipo). | D |
| RF-POR-10 | **Entrega formal com confirmação de leitura** (#207; F17, 10/12; valores das perguntas 1 a 9 da spec do F17 até o G2): na conversa da solicitação, quem pode responder ao cliente marca um anexo EXTERNO enviado pela equipe como **entrega formal**, ao enviar ou depois, com a conversa aberta (RF-SOL-13); desmarca só enquanto ninguém o leu. Cada vez que um contato pede o arquivo pelo portal, com conta ou pelo link da solicitação (RF-POR-08), fica registrado quem (o contato da sessão; no link, o contato do link) e quando; a equipe não conta. A equipe vê de cada entrega a situação (enviada em, não lida ou lida em tal data por quem, e cada contato que leu, com a primeira e a última leitura), recebe aviso no sino e por e-mail na primeira leitura e filtra as solicitações com entrega não lida. O contato vê no portal que o arquivo é uma entrega, nunca quem leu. As leituras ficam enquanto a solicitação existir, sem IP nem navegador; marcar e desmarcar vão à trilha de auditoria. A aprovação da entrega (RF-POR-06) não depende da leitura. | T |

**Conhecimento (solução reutilizável)**
| ID | Requisito | Verif. |
|---|---|---|
| RF-CON-01 | Ao resolver a solicitação, registrar a **solução** estruturada: problema, causa, solução (obrigatória a solução; demais opcionais). | T |
| RF-CON-02 | Ao abrir/visualizar uma solicitação, sugerir até 5 **solicitações semelhantes já resolvidas** do mesmo tenant, por busca textual (full-text em português + similaridade de trigramas). | T |
| RF-CON-03 **(v2)** | Artigos da base de conhecimento (interno/externo), "transformar solução em artigo" e publicação no portal. | T |
| RF-CON-04 **(v3)** | Rascunho de artigo gerado por IA a partir da solicitação, sem dados do cliente, publicado só após aprovação humana. | T |

**Notificações**
| ID | Requisito | Verif. |
|---|---|---|
| RF-NOT-01 | E-mail ao contato: solicitação recebida (com protocolo), comentário externo, aguardando você, resolvida; ao novo contato, que a solicitação passou para ele (RF-SOL-16; #411, F23, 31/12; pergunta 6 da spec do F23 até o G2). | T |
| RF-NOT-02 | E-mail interno: nova solicitação, atribuição, SLA em risco/violado, consumo de contrato ≥ limiar; cliente sem resposta depois dos lembretes, ou sem quem lembrar (RF-NOT-07; #319, F23, 31/12; pergunta 3 da spec do F23 até o G2). | T |
| RF-NOT-03 | Notificações dentro do app (sino) para usuários internos. | D |
| RF-NOT-04 | Usuário configura quais notificações por e-mail recebe (exceto as obrigatórias de conta). | D |
| RF-NOT-05 | Notificação do sistema operacional pelo navegador, opcional por pessoa, com o app aberto (inclusive minimizado): avisos do sino, lembrete e cronômetro esquecido (F12). | D |
| RF-NOT-06 | **Avisos pelo canal de origem** (F15, 25/11): os avisos do RF-NOT-01 saem pelo canal por onde a solicitação veio; no v1 todos saem por e-mail (origens INTERNA, PORTAL e EMAIL), e WhatsApp entra no #184 pelo mesmo mecanismo. Na origem EMAIL, o aviso segue na mesma conversa do e-mail que abriu a solicitação. Com o recebimento por e-mail ligado, todo aviso responde para o endereço da conversa da solicitação, e a resposta entra nela (RF-SOL-11); desligado, os avisos ficam como antes do F15. Os avisos vão marcados como mensagem automática. | T |
| RF-NOT-07 | **Lembrete ao cliente** (#319, F23, 31/12; valores das perguntas 1 a 4 da spec do F23 até o G2): com a função ligada na empresa (desligada por padrão, por quem tem `configuracao.gerenciar`), a solicitação em AGUARDANDO_CLIENTE sem resposta gera um e-mail ao contato dela a cada intervalo de dias úteis do calendário da empresa (RF-CTR-04; padrão 3, de 1 a 30), até a quantidade configurada (padrão 2, de 1 a 5), pelo canal do RF-NOT-06, sem nenhum item interno. Mensagem EXTERNA da equipe, troca de contato, ligar a função, liberar o envio ou voltar do só leitura recomeçam a contagem; sair do status a encerra. Nunca sai em dobro nem acumulado. Não recebe contato inativo, anonimizado ou com os lembretes desligados, nem contato de empresa sem envio liberado; nada sai de empresa só leitura ou de demonstração, nem para dados de exemplo. Acabados os lembretes, ou sem quem lembrar, a equipe é avisada uma vez por contagem (sem o envio liberado, no sino, e por e-mail só a quem criou a empresa, RF-AUT-06), e a solicitação continua como está. A equipe vê na solicitação os lembretes enviados, o próximo ou por que não sai; o portal não mostra nada disso. | T |

**Dashboard interno**
| ID | Requisito | Verif. |
|---|---|---|
| RF-DAS-01 | Fila: solicitações abertas por status, responsável e prioridade. | D |
| RF-DAS-02 | SLA: solicitações em risco e violadas; taxa de cumprimento no período. | D |
| RF-DAS-03 | Horas: apontadas por cliente, contrato e usuário no período; faturável × não faturável. | D |
| RF-DAS-04 | Contratos: consumo de cada contrato ativo no período corrente. | D |
| RF-DAS-05 | Próximas tarefas recorrentes e tarefas vencidas. | D |
| RF-DAS-06 | **Panorama em gráficos** (#185; F19, 17/12; pergunta 6 da spec do F19 até o G2): as horas do período (faturável × não faturável e faturáveis por cliente, RF-DAS-03) e o consumo dos contratos (RF-DAS-04, com as marcas de 80% e 100%) aparecem em gráficos com os mesmos números do dashboard; fila, SLA e tarefas continuam como números. Cada gráfico tem nome e alternativa em texto com todos os números, e o que é alerta (passou de 100%) é dito também em texto (RNF-ACE-01). | T |

**Relatórios** (F16, 07/12; valores das perguntas 1 a 6 da spec do F16 até o G2)
| ID | Requisito | Verif. |
|---|---|---|
| RF-REL-01 | **Relatório de horas** (#209): a equipe vê as horas apontadas num período (datas dos apontamentos, as duas inclusive; padrão o mês corrente no fuso da empresa; até 366 dias), agrupadas por pessoa, por cliente ou por contrato, cada linha com o total, o faturável e o não faturável em minutos, e o total geral igual à soma das linhas. Filtros por cliente, etiqueta do cliente e responsável interno do cliente. No agrupamento por contrato, o contrato com franquia (MENSAL_FIXO, por mês civil) ou saldo (BANCO_HORAS, acumulado) mostra o consumido × contratado com os números do consumo do contrato (RF-CTR-05) e vem destacado quando passou (saldo negativo). Só a equipe, com `apontamento.ver`; a comparação com o contrato só com `contrato.ver`; o portal não tem relatório. Gráficos no #185; projeção e PDF na v2. | T |
| RF-REL-02 | **Exportação CSV do relatório**: o mesmo conteúdo da tela (linhas, ordem, total e comparação com o contrato), com os mesmos filtros e permissões, em minutos inteiros e em `hh:mm`, num arquivo que abre no Excel em português (UTF-8 com BOM, separador `;`) e sem executar fórmula vinda de nome digitado. | T |

**Listagens** (#185; F19, 17/12; valores das perguntas 1 a 4, 7, 8 e 10 da spec do F19 até o G2): a fila de solicitações e as listas de clientes, contratos, projetos, recorrências e a auditoria
| ID | Requisito | Verif. |
|---|---|---|
| RF-LIS-01 | **Ordenar pela coluna**: o cabeçalho de cada coluna ordenável alterna crescente, decrescente e a ordem padrão (a de hoje de cada lista), sobre a lista inteira (todas as páginas, no servidor), sem repetir nem pular linha entre páginas; a ordem fica no endereço e os endereços salvos antes continuam valendo. | T |
| RF-LIS-02 | **Filtrar pela coluna**: os filtros que a lista já tem e que correspondem a uma coluna ficam no cabeçalho dela, sobre a lista inteira, no endereço; filtro ativo em coluna escondida continua valendo e aparece; "Limpar filtros" tira todos e mantém a visão e a ordem. | T |
| RF-LIS-03 | **Colunas escolhidas pela pessoa**: mostrar e esconder colunas em cada lista, com a coluna que identifica a linha sempre visível e "Restaurar colunas"; a escolha fica no navegador, por pessoa e por lista, e não vai para o endereço. | T |
| RF-LIS-04 | **Exportação CSV da lista**: a lista inteira com os filtros e a ordem da tela, só as colunas visíveis, no formato do RF-REL-02 (UTF-8 com BOM, `;`, fórmula neutralizada; datas no fuso da empresa; tempos em minutos e `hh:mm`), até 10.000 linhas (acima disso, nenhum arquivo e o pedido para filtrar), com a mesma permissão da lista e sem o nome do fornecedor; na auditoria, sem o IP e os campos alterados. | T |

**Sugestões** (F13, 10/11)
| ID | Requisito | Verif. |
|---|---|---|
| RF-SUG-01 | "Sugerir melhoria" para qualquer pessoa da equipe (nunca pelo portal): texto de 10 a 2.000 caracteres, até 5 por hora por pessoa. Guardada fora dos tenants (a empresa e a pessoa só como referência) e avisada ao fornecedor em #sugestoes com o texto, a tela e o nome da empresa, sem o nome nem o e-mail da pessoa. | T |

### 3.3 Requisitos não funcionais

**Segurança e isolamento**
| ID | Requisito | Verif. |
|---|---|---|
| RNF-SEG-01 | Isolamento multi-tenant por `TenantId` via *global query filter*; recurso de outro tenant → 404. | T |
| RNF-SEG-02 | **Isolamento por cliente dentro do tenant:** usuário com papel Cliente só enxerga dados do seu `ClienteId` (e, se configurado, só as próprias solicitações). Imposto na Application e na consulta, nunca só na UI. Teste obrigatório: contato do cliente A nunca vê dados do cliente B do mesmo tenant. **Exceção (F15, 25/11; decidida no G2 do F15, pergunta 8 da spec, PR #234; entregue no F15j):** por e-mail, qualquer contato ativo do cliente pode responder a um aviso de uma solicitação desse cliente, mesmo com escopo PROPRIAS e sem ser o contato dela; a mensagem entra na conversa e ele continua sem ver a solicitação no portal (RF-SOL-11). | T |
| RNF-SEG-03 | Itens INTERNOS nunca são serializados em respostas destinadas ao portal (DTOs de portal separados dos internos). | T |
| RNF-SEG-04 | Senhas com hash forte (Identity/PBKDF2 ou Argon2). | I |
| RNF-SEG-05 | RBAC imposto no backend por caso de uso; sem permissão → 403. | T |
| RNF-SEG-06 | Link de acesso do portal: token aleatório ≥ 128 bits, armazenado como hash, expiração (padrão 30 dias), revogável, escopo de uma solicitação. | T |
| RNF-SEG-07 | Anexos: tamanho máximo (padrão 20 MB), lista de tipos permitidos, download só via URL assinada de curta duração após checagem de permissão. | T |
| RNF-SEG-08 | Rate limiting no login, no portal e no envio de formulários públicos. | T |
| RNF-SEG-09 | Headers de segurança e HTTPS obrigatório (Cloudflare na borda; ADR 0010). | I |
| RNF-SEG-10 | **Proteção do cadastro contra automação** (04/11): desafio Cloudflare Turnstile no cadastro, validado no servidor (sem SDK, por HTTP; desligado em dev e testes por configuração), e limite próprio de cadastros por IP (padrão 3 por hora), separado do limite das demais rotas de `/auth`. | T |
| RNF-SEG-11 | **Entrada por e-mail segura** (F15, 25/11): o e-mail ao endereço de uma empresa só grava nela (nunca em outra, nem pelo endereço da conversa de uma solicitação de outra empresa) e só entra numa solicitação se o remetente é contato ativo do cliente dela; o endereço de entrada não é derivado só do nome da empresa; remetente cujo domínio não confirma que o e-mail saiu dele não abre nem responde nada sozinho; e-mails automáticos (respostas automáticas, avisos de entrega, mensagens em massa), os do próprio Acordu, spam e vírus são ignorados, sem resposta (sem laço nem *backscatter*); entrega repetida não duplica; limites de tamanho do e-mail, por remetente, por empresa e por solicitação (G2 do F15, pergunta 10: 25 MiB por e-mail, 10 e-mails novos por remetente por hora em cada empresa, 300 por empresa por dia, 30 respostas por solicitação por hora; o excedente não cria nada nem é respondido, e a equipe é avisada no sino no máximo uma vez por hora; F15n); nada do conteúdo nem dos endereços vai ao log (RNF-OPS-01). | T |
| RNF-SEG-12 | **CSP do SPA sem estilo nem script inline livre** (F19, 17/12; formaliza o F8d): a política de produção não tem `'unsafe-inline'` nem `'unsafe-eval'`; todo `<style>` que uma biblioteca injeta em tempo de execução tem o hash em `style-src`, e a CI confere contra o build que o texto e a quantidade desses estilos não mudaram sem a política mudar junto. | T |
| RNF-SEG-13 | **Arquivo de importação seguro** (F21, 28/12): tamanho e quantidade de linhas limitados; conteúdo que não é CSV é recusado, qualquer que seja o nome do arquivo; os valores são tratados só como texto e saem neutralizados contra fórmula em todo CSV gerado; o arquivo enviado não fica guardado nem vai para o log; nenhuma resposta revela cliente, contato ou pessoa de outra empresa. | T |

**Auditoria**
| ID | Requisito | Verif. |
|---|---|---|
| RNF-AUD-01 | Registrar ações sensíveis: login (sucesso/falha); convite/remoção/troca de papel; concessão/revogação de acesso ao portal; criação/edição de contrato; ajuste de saldo; edição/exclusão de apontamento; mudança de status de solicitação; **ações da conta** (F20, 23/12; pergunta 11 da spec do F20 até o G2): troca de senha e de e-mail, encerramento de sessões, segundo fator ligado ou desligado, códigos novos e uso de código de recuperação, na trilha da empresa da sessão de onde a pessoa agiu, nunca com senha, código, chave do aplicativo nem endereços de e-mail; **importação de clientes ou de contatos** (F21, 28/12; pergunta 9 da spec do F21): um registro por importação que gravou algo, só com o tipo e as quantidades; **anonimização de contato** (F22, 29/12): quem, quando e o cliente, sem os dados apagados; **troca do contato de uma solicitação e mudança na configuração dos lembretes** (F23, 31/12): quem, quando, o antes e o depois, com os contatos só por identificador. | T |
| RNF-AUD-02 | Toda entidade de negócio registra criado/alterado em (UTC) e por quem. | I |

**Privacidade / LGPD**
| ID | Requisito | Verif. |
|---|---|---|
| RNF-PRIV-01 | O prestador é o **controlador** dos dados de seus clientes; o Acordu é **operador**. Exportação e exclusão dos dados do tenant sob solicitação. | A |
| RNF-PRIV-02 | Dados de um tenant nunca são usados em funcionalidades de outro tenant (incluindo sugestões e, futuramente, IA). | A |
| RNF-PRIV-03 | A política de privacidade (RF-AUT-11) informa os papéis de controlador e operador, a hospedagem nos EUA e a transferência internacional de dados (LGPD), a retenção (expurgos e backups) e o canal do titular; o texto é revisado pelo Daniel antes de valer (F14, 13/11). | I |
| RNF-PRIV-04 | **Alcance da anonimização de contato** (F22, 29/12; valores das perguntas 6, 7, 10 e 11 da spec do F22): depois dela, nenhuma tela, resposta, exportação ou aviso novo mostra o nome, o e-mail, o telefone ou o cargo vindos do cadastro ou da conta do contato. O que permanece é dito antes da confirmação e na política de privacidade: texto livre e anexos, dados do próprio cliente, triagem de e-mail (até 30 dias), trilha de auditoria (12 meses, com IP) e backups (até 14 dias). Depois de uma restauração de backup, quem opera o sistema refaz as anonimizações posteriores à cópia, também nas empresas só leitura, a partir de um registro fora do banco, sem dado pessoal, que dura mais que os backups. | T |

**Desempenho** (envelope compartilhado de 2 OCPU / 12 GB)
| ID | Requisito | Verif. |
|---|---|---|
| RNF-DES-01 | Listagens e dashboard com até ~50.000 solicitações e ~200.000 apontamentos por tenant: p95 < 800 ms. | T |
| RNF-DES-02 | Sugestão de semelhantes (RF-CON-02): p95 < 500 ms. | T |
| RNF-DES-03 | Agendador de recorrências processa todos os tenants em < 1 min por execução no volume acima. | T |
| RNF-DES-04 | **Tamanho do app** (F19, 17/12; pergunta 9 da spec do F19 até o G2): o JavaScript de entrada do app (o que toda tela baixa) não cresce mais que 5 kB comprimidos por causa da tabela e dos gráficos do F19, sobre a base medida na `main` imediatamente antes do PR que os traz (referência: 93,0 kB em 17/12/2026); o código deles só é baixado nas telas que os usam, nunca no portal nem na área de operação; a CI mede e barra quem passar. | T |
| RNF-DES-05 | **Importação** (F21, 28/12; pergunta 4 da spec do F21): a prévia e a confirmação de um arquivo no limite de linhas, numa empresa com 10.000 clientes, terminam em até 10 s cada. | T |

**Portabilidade, disponibilidade e localização**
| ID | Requisito | Verif. |
|---|---|---|
| RNF-POR-01 | Stack vendor-neutra (API em container OCI padrão + PostgreSQL 17 + armazenamento S3-compatível); nenhum SDK de provedor no código, configuração só por variável de ambiente; migrations aditivas. | I |
| RNF-DIS-01 | Backup diário do banco para armazenamento de objetos fora do provedor do banco; restore testado. Anexos com cópia fora do provedor de arquivos a partir do primeiro cliente pagante (ADR 0010 §8; decidido em 03/11/2026). | D |
| RNF-LOC-01 | Datas persistidas em UTC; exibição e cálculo de SLA no fuso do tenant. | T |
| RNF-UX-01 | App instalável (PWA) para a equipe, com ícone próprio; o service worker não guarda respostas da API (F12). | D |

**Acessibilidade** (F19, 17/12)
| ID | Requisito | Verif. |
|---|---|---|
| RNF-ACE-01 | As listagens e os gráficos do app da equipe são usáveis só pelo teclado (ordem lógica do foco, foco sempre visível, Esc fecha menus e devolve o foco a quem os abriu) e com leitor de tela (nome da tabela, cabeçalhos de coluna, estado da ordenação e dos filtros, total anunciado ao ordenar, filtrar ou paginar; cada gráfico com nome e alternativa em texto com todos os números); nada depende só de cor; contraste AA nos temas claro e escuro e em todo couro; nenhuma violação séria ou crítica na verificação automática. Conferência manual com NVDA (Firefox) e VoiceOver (Safari). | T |
| RNF-ACE-02 | **Importação** (F21, 28/12): todas as etapas são usáveis só pelo teclado e com leitor de tela (prévia, resultado e erros anunciados com os totais; situação da linha em texto, não só em cor), sem violação séria ou crítica na verificação automática. | T |

**Operação** (F13, 10/11; ADR 0012)
| ID | Requisito | Verif. |
|---|---|---|
| RNF-OPS-01 | Logs estruturados (JSON, um por linha, formato que o Error Reporting agrupa, sem SDK): erro com rota modelo, método e identificadores de tenant e usuário; nunca corpo, query string, cabeçalhos, e-mail ou nome. | T |
| RNF-OPS-02 | A operação é avisada no Discord, pela própria aplicação e sem SDK, de erro novo, falha de job, queda da API, deploy e backup, com deduplicação (uma vez a cada 24 h por erro, teto de 20 avisos por hora) e menções desligadas; a falha do aviso nunca muda a resposta ao usuário. | T |
| RNF-OPS-03 | Os erros do app no navegador são registrados por rota própria, pública, com limite por IP e corpo pequeno, sem dado pessoal nem identificador de contato ou cliente. | T |

### 3.4 Requisitos de banco de dados (modelo lógico)

Identidade e acesso (`Usuario`, `Tenant`, `Vinculo`, `Papel`, `Permissao`, `LogAuditoria`) seguem o desenho do ADR 0001; `Vinculo` ganha `clienteId` (opcional, obrigatório para o papel Cliente) e `escopoPortal`.

```plantuml
@startuml
hide circle
skinparam classAttributeIconSize 0

class Vinculo {
  +id: Guid
  +usuarioId: Guid
  +tenantId: Guid
  +papelId: Guid
  +clienteId: Guid?
  +escopoPortal: EscopoPortal?
}
class Cliente {
  +id: Guid
  +tenantId: Guid
  +nome: string
  +documento: string?
  +ativo: bool
}
class Contato {
  +id: Guid
  +tenantId: Guid
  +clienteId: Guid
  +nome: string
  +email: string
  +telefone: string?
  +usuarioId: Guid?
  +ativo: bool
}
class Contrato {
  +id: Guid
  +tenantId: Guid
  +clienteId: Guid
  +tipo: TipoContrato
  +inicio: Date
  +fim: Date?
  +franquiaMinutos: int?
  +status: StatusContrato
}
class PoliticaSla {
  +contratoId: Guid
  +prioridade: Prioridade
  +primeiraRespostaMin: int
  +resolucaoMin: int
}
class AjusteSaldo {
  +id: Guid
  +tenantId: Guid
  +contratoId: Guid
  +minutos: int
  +motivo: string
}
class Solicitacao {
  +id: Guid
  +tenantId: Guid
  +numero: int
  +clienteId: Guid
  +contatoId: Guid?
  +contratoId: Guid?
  +titulo: string
  +descricao: string
  +prioridade: Prioridade
  +status: StatusSolicitacao
  +responsavelId: Guid?
  +categoriaId: Guid?
  +origem: OrigemSolicitacao
  +primeiraRespostaEm: DateTime?
  +prazoPrimeiraResposta: DateTime?
  +prazoResolucao: DateTime?
  +resolvidaEm: DateTime?
}
class Solucao {
  +solicitacaoId: Guid
  +problema: string?
  +causa: string?
  +solucao: string
}
class Interacao {
  +id: Guid
  +tenantId: Guid
  +solicitacaoId: Guid
  +autorId: Guid
  +texto: string
  +visibilidade: Visibilidade
}
class Anexo {
  +id: Guid
  +tenantId: Guid
  +interacaoId: Guid
  +nomeArquivo: string
  +tamanhoBytes: long
  +chaveArmazenamento: string
}
class Projeto {
  +id: Guid
  +tenantId: Guid
  +clienteId: Guid
  +contratoId: Guid?
  +nome: string
  +prazo: Date?
  +estimativaMin: int?
}
class Tarefa {
  +id: Guid
  +tenantId: Guid
  +titulo: string
  +status: StatusTarefa
  +responsavelId: Guid?
  +prazo: Date?
  +estimativaMin: int?
  +solicitacaoId: Guid?
  +projetoId: Guid?
  +recorrenciaId: Guid?
  +dataReferencia: Date?
  +visivelCliente: bool
}
class Apontamento {
  +id: Guid
  +tenantId: Guid
  +tarefaId: Guid
  +usuarioId: Guid
  +contratoId: Guid?
  +data: Date
  +minutos: int
  +descricao: string
  +descricaoExterna: string?
  +faturavel: bool
  +visivelCliente: bool
}
class RecorrenciaTarefa {
  +id: Guid
  +tenantId: Guid
  +clienteId: Guid?
  +etiqueta: string?
  +contratoId: Guid?
  +tipoContrato: TipoContrato?
  +modelo: ModeloTarefa
  +periodicidade: Periodicidade
  +diaReferencia: int
  +antecedenciaDias: int
  +proximaData: Date
  +status: StatusRecorrencia
}
class AcessoPortal {
  +id: Guid
  +tenantId: Guid
  +solicitacaoId: Guid
  +contatoId: Guid
  +tokenHash: string
  +expiraEm: DateTime
  +revogado: bool
}
class ConvitePortal {
  +id: Guid
  +tenantId: Guid
  +clienteId: Guid
  +contatoId: Guid
  +escopo: EscopoPortal
  +criadoEm: DateTime
  +tokenHash: string?
  +expiraEm: DateTime?
  +aceitoEm: DateTime?
  +usuarioId: Guid?
  +revogadoEm: DateTime?
}
class ConviteEquipe {
  +id: Guid
  +tenantId: Guid
  +email: string
  +papelId: Guid
  +convidadoPor: Guid
  +criadoEm: DateTime
  +tokenHash: string?
  +expiraEm: DateTime?
  +aceitoEm: DateTime?
  +usuarioId: Guid?
  +revogadoEm: DateTime?
}

Cliente "1" --> "*" Contato
Cliente "1" --> "*" Contrato
Contrato "1" --> "*" PoliticaSla
Contrato "1" --> "*" AjusteSaldo
Cliente "1" --> "*" Solicitacao
Contrato "0..1" --> "*" Solicitacao
Solicitacao "1" --> "0..1" Solucao
Solicitacao "1" --> "*" Interacao
Interacao "1" --> "*" Anexo
Solicitacao "0..1" --> "*" Tarefa
Projeto "0..1" --> "*" Tarefa
RecorrenciaTarefa "0..1" --> "*" Tarefa
Tarefa "1" --> "*" Apontamento
Contrato "0..1" --> "*" Apontamento
Solicitacao "1" --> "*" AcessoPortal
Contato "1" --> "*" ConvitePortal
ConvitePortal "0..1" --> "0..1" Vinculo : aceite cria
ConviteEquipe "0..1" --> "0..1" Vinculo : aceite cria

enum TipoContrato { MENSAL_FIXO\nBANCO_HORAS\nAVULSO }
enum StatusContrato { ATIVO\nSUSPENSO\nENCERRADO }
enum Prioridade { BAIXA\nMEDIA\nALTA\nURGENTE }
enum StatusSolicitacao { ABERTA\nEM_ANDAMENTO\nAGUARDANDO_CLIENTE\nAGUARDANDO_TERCEIRO\nRESOLVIDA\nFECHADA\nCANCELADA }
enum OrigemSolicitacao { INTERNA\nPORTAL\nEMAIL\nWHATSAPP }
enum Visibilidade { INTERNA\nEXTERNA }
enum StatusTarefa { A_FAZER\nFAZENDO\nCONCLUIDA\nCANCELADA }
enum Periodicidade { SEMANAL\nMENSAL\nTRIMESTRAL\nANUAL }
enum StatusRecorrencia { ATIVA\nPAUSADA\nENCERRADA }
enum EscopoPortal { PROPRIAS\nTODAS_DO_CLIENTE }
@enduml
```

Observações de modelagem:
- Toda entidade de negócio carrega `TenantId` (indexado). Entidades ligadas a um cliente carregam `ClienteId` para permitir o filtro do RNF-SEG-02 sem joins.
- **Tempo em minutos inteiros** (`int`), nunca `float` (ADR 0004). Conversão para horas só na apresentação.
- `(TenantId, Numero)` único em `Solicitacao`; `(RecorrenciaId, DataReferencia, ClienteId)` único em `Tarefa` (idempotência do RF-REC-03: uma tarefa por recorrência, data e cliente; F18). A `RecorrenciaTarefa` tem exatamente um alvo, `clienteId` (com `contratoId?`) ou `etiqueta` (com `tipoContrato?`), fixado na criação (`CHECK` `ck_recorrencias_alvo`).
- O **consumo do contrato não é estado persistido**: é read model (soma de apontamentos faturáveis + ajustes no período).
- `OrigemSolicitacao` já prevê EMAIL e WHATSAPP para não exigir migration de enum depois; EMAIL passa a ser usada no F15 (RF-SOL-11), WHATSAPP no #184.
- **Convites** (RF-USR-01 e RF-CLI-03): `ConviteEquipe` convida um e-mail para um papel **interno**; `ConvitePortal` convida um **contato** para o portal, com o escopo do vínculo (é raiz com `ClienteId`, sob o filtro do ADR 0002). Os dois guardam só o **hash** do token, valem 7 dias a partir do envio, são de uso único e ficam pendentes até serem aceitos ou revogados (`aceitoEm`/`revogadoEm`). Reenviar gera token novo e invalida o anterior. O aceite cria o `Vinculo` (e o `Usuario`, se a conta não existe) e registra o `usuarioId`. Papel Cliente nunca entra por `ConviteEquipe`, nem papel interno por `ConvitePortal`.
- **Refresh tokens** ficam na tabela de identidade (hash, usuário, tenant, validade, consumo e revogação), fora do domínio; o transporte da sessão está no ADR 0007.
- Valores monetários de contrato (mensalidade, valor-hora) ficam **fora do v1** — entram com o faturamento (v3), usando o value object `Dinheiro`.

### 3.5 Restrições de projeto
- Runtime **.NET 10**; **EF Core + Npgsql**; **PostgreSQL 17** (extensões `pg_trgm` e `unaccent` para RF-CON-02).
- Frontend **React + Vite (TS)**; tipos gerados do OpenAPI.
- API em container no **Cloud Run**, SPA no **Cloudflare Pages** (`acordu.app.br`), API em `api.acordu.app.br` por um Worker; nenhum SDK de provedor no código (ADR 0010).
- Agendador (recorrências, fechamento automático, alertas de SLA) roda como **endpoints internos idempotentes** (`/internal/jobs/*`, com token), disparados pelo Cloud Scheduler (ADR 0010).
- CI/CD: GitHub Actions (imagem amd64) → Artifact Registry → Cloud Run, por Workload Identity Federation.
- Convenções de código, commit e estrutura em `docs/`, prefixo `Acordu.*`.

### 3.6 Atributos de qualidade
Prioridade decrescente no v1: **isolamento (tenant e cliente)**, **corretude do tempo e do SLA** (horas apontadas e prazos são a base da cobrança e da confiança), **simplicidade de uso** (implantação em uma tarde), **privacidade (LGPD)**, **desempenho** dentro dos planos gratuitos.

---

## 4. Arquitetura de implantação (referência)

```plantuml
@startuml
actor "Equipe do prestador" as eq
actor "Contato do cliente" as ct
cloud "Cloudflare" {
  component "Pages\nacordu.app.br (SPA)" as spa
  component "Worker\napi.acordu.app.br" as borda
  component "Worker vigia\n(cron 5 min + KV)" as vigia
  database "R2\n(anexos + backups)" as r2
}
cloud "Google Cloud · us-east4" {
  component "Cloud Run\nAcordu API .NET 10\n+ /internal/jobs" as api
  component "Cloud Scheduler" as sched
}
database "Neon · Postgres 17\naws-us-east-1" as pg
cloud "Resend" as mail
cloud "Discord\n#alertas · #deploy · #sugestoes" as discord

eq --> spa : HTTPS
ct --> spa : HTTPS (/portal)
eq --> borda : HTTPS /api
ct --> borda : HTTPS /api
borda --> api : X-Origem-Token
sched --> borda : /internal/jobs
api --> pg : endpoint pooled
api --> r2 : anexos (URL assinada)
api --> mail : notificações
api --> discord : avisos de operação (ADR 0012)
vigia --> borda : /api/health
vigia --> discord : queda e volta
@enduml
```

---

## 5. Fluxo-chave: solicitação → execução → horas → extrato (sequência)

```plantuml
@startuml
actor "Contato do cliente" as C
participant "Portal (SPA)" as P
participant "API" as API
actor "Atendente" as A
database PostgreSQL as DB
participant "Resend" as M

C -> P : abre solicitação
P -> API : POST /portal/solicitacoes
API -> DB : grava Solicitação #1042 (ABERTA)\ncalcula prazos de SLA pelo contrato
API -> M : e-mail "recebida #1042" ao contato
API -> M : e-mail interno "nova solicitação"
A -> API : comentário EXTERNO + status EM_ANDAMENTO
API -> DB : registra primeira resposta (SLA)
A -> API : cria Tarefa a partir da solicitação
A -> API : aponta 90 min faturáveis
API -> DB : Apontamento (contrato do cliente)
A -> API : resolve com Solução
API -> DB : status RESOLVIDA + Solução
API -> M : e-mail "resolvida" ao contato
C -> P : consulta extrato do contrato
P -> API : GET /portal/contratos/{id}/extrato
API -> DB : soma apontamentos visíveis do período
API --> P : horas consumidas × contratadas + detalhe
C -> P : aprova entrega
P -> API : POST /portal/solicitacoes/{id}/aprovacao
API -> DB : status FECHADA
@enduml
```

---

## 6. Estratégia de testes

Pirâmide de testes (xUnit + AwesomeAssertions, Testcontainers, WebApplicationFactory; Vitest no front; Playwright nos fluxos principais).

### 6.1 Núcleo de maior risco (unitários de domínio)
- **Máquina de estados** de `Solicitacao`, `Tarefa`, `Contrato`, `RecorrenciaTarefa` (transições válidas e inválidas).
- **Cálculo de SLA em horas úteis**: horário comercial, fins de semana, feriados, fuso, pausa em AGUARDANDO_CLIENTE, virada de dia/mês.
- **Consumo de contrato**: franquia mensal, banco de horas com ajustes, apontamentos não faturáveis, período fechado.
- **Geração de recorrências**: datas, fim de mês, antecedência, idempotência, pausa/retomada.

### 6.2 Testes críticos de isolamento
- **RNF-SEG-01:** acesso cross-tenant → vazio/404 (integração e API).
- **RNF-SEG-02:** contato do cliente A não lê, lista, comenta nem baixa anexo do cliente B do mesmo tenant; contato com escopo PROPRIAS não vê solicitações de colegas, nem depois de responder por e-mail a um aviso de uma delas (exceção do F15); as leituras de entrega formal (RF-POR-10) ficam no tenant e no cliente da solicitação e nunca aparecem a outro cliente nem a outra empresa.
- **RNF-SEG-03:** nenhuma resposta do portal contém interação, tarefa ou apontamento INTERNO.
- **RNF-SEG-06:** link de acesso expirado, revogado ou de outra solicitação → negado. O pedido de um arquivo negado não registra leitura de entrega formal (RF-POR-10).
- **RF-EMP-02:** empresa vencida ou cancelada não grava nem envia nada, na equipe, no portal e nos jobs; a mesma pessoa grava normalmente em outra empresa onde tem vínculo.
- **RF-NEB-01:** usuário de empresa (inclusive Dono) e contato do portal nunca alcançam a área de operação (404); a área não expõe dado de negócio dos prestadores.
- **RF-AUT-14 (F20):** a pessoa nunca vê nem encerra sessão de outra conta, da mesma empresa ou de outra (404); as ações da conta numa empresa não aparecem na trilha de outra.
- **RF-AUT-06:** empresa com criador sem e-mail confirmado não consegue convidar, emitir link do portal nem disparar aviso a terceiros; depois da confirmação, consegue.
- **RF-CLI-12 (F22):** anonimizar um contato não muda nada em outra empresa nem em outro cliente, e nada na resposta, na tela ou na trilha revela que a conta dele tem vínculo em outra empresa.
- **RF-SOL-16, RF-NOT-07 (F23):** o contato escolhido na troca é sempre do cliente da solicitação, e o de outro cliente ou de outra empresa é recusado como inexistente; depois da troca, o antigo com escopo PROPRIAS e os links dele não alcançam mais a solicitação (404); o lembrete de uma solicitação só vai ao contato dela e nunca traz item INTERNO; a configuração de uma empresa não faz sair lembrete em outra.
- **RF-SOL-11, RNF-SEG-11 (F15):** e-mail ao endereço da empresa A nunca cria nada na B, mesmo com o remetente contato da B ou com o endereço da conversa de uma solicitação da B; resposta de quem não é contato do cliente da solicitação não entra nela; a triagem de A não mostra nem trata itens da B; os limites de A não retêm nem contam e-mails da B (F15n).

### 6.3 Rastreabilidade
Cada requisito com verificação **T** tem ao menos um teste automatizado associado.

---

## Apêndice A — Premissas e dependências
- **Verticais de entrada ainda não escolhidas.** Cenários de referência desta versão: **agência** (projetos + solicitações de ajuste, contrato mensal) e **escritório de contabilidade** (tarefas recorrentes mensais + dúvidas de clientes). Revisar os requisitos quando a validação escolher as verticais.
- Planos gratuitos do Cloud Run, Neon e Cloudflare vigentes; ao se aproximar dos limites, subir de nível (ADR 0010).
- Resend como provedor de e-mail (substituível); anexos no Cloudflare R2 via API S3-compatível.
- Nada do ASMTasks é reaproveitado (ver `estrategia-produto-acordu.md` §1).

## Apêndice B — Definições
- **Tenant / prestador:** empresa que assina o Acordu; unidade de isolamento.
- **Cliente:** organização atendida pelo prestador.
- **Contato:** pessoa do cliente; pode ter acesso ao portal.
- **Solicitação:** pedido do cliente, com protocolo, status e SLA.
- **Tarefa:** unidade de execução; pode vir de solicitação, projeto ou recorrência.
- **Apontamento:** registro do tempo gasto numa tarefa.
- **Contrato:** acordo com o cliente que define franquia/saldo de horas e SLA.
- **SLA:** prazos de primeira resposta e de resolução, medidos em horas úteis.
- **Status externo:** tradução do status interno exibida ao cliente no portal.
- **Horas úteis:** tempo dentro do horário comercial do tenant, excluindo feriados.

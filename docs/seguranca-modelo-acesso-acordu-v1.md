# Acordu — Segurança e Modelo de Acesso (v1)

| | |
|---|---|
| **Versão** | 0.1 |
| **Data** | 06/10/2026 |
| **Escopo** | Identidade, autenticação, autorização (RBAC + escopo por cliente), sessões do portal, proteção de dados, anexos e auditoria. |
| **Base** | ADR 0001 (identidade e multiusuário), ADR 0002 (portal) e ADR 0007 (transporte da sessão). |
| **Natureza** | Especificação. Decisões e contratos, **sem implementação**. |

---

## 1. Princípios

- **Dois isolamentos:** entre tenants (prestadores) e entre clientes do mesmo tenant. Ambos impostos na consulta, não só na tela.
- **Seguro por omissão:** item novo nasce **interno**; tornar visível ao cliente é sempre uma ação explícita.
- **Autenticação ≠ autorização.** Autorização por permissão, na Application, por caso de uso.
- **Least privilege**, inclusive para o próprio contato do cliente.
- **Sessão de link é a mais restrita do sistema:** uma solicitação, sem extrato, sem listagem.

---

## 2. Modelo de identidade e acesso

Modelo base do ADR 0001 (`Usuario` global gerido pelo Identity, `Tenant`, `Vinculo` N-N, `Papel` como conjunto de `Permissao`), com a extensão do ADR 0002:

```plantuml
@startuml
hide empty members
skinparam classAttributeIconSize 0
class Usuario <<identity>>
class Tenant <<aggregate root>>
class Vinculo <<membership>> {
  +UsuarioId
  +TenantId
  +PapelId
  +ClienteId: Guid?
  +EscopoPortal: EscopoPortal?
  +CapacidadeSemanal: Duracao?  // só equipe (planejamento)
}
class Papel <<aggregate root>> {
  +TenantId, Nome, Padrao
  +Tipo: TipoPapel  // INTERNO | CLIENTE
}
class Permissao <<value object>> { +Chave }
class Contato <<entity>> { +UsuarioId? }
class AcessoPortal <<aggregate root>> { +SolicitacaoId, +ContatoId, +TokenHash }

Usuario "1" -- "*" Vinculo
Tenant "1" -- "*" Vinculo
Papel "1" -- "*" Vinculo
Papel "*" -- "*" Permissao
Contato "0..1" -- "1" Usuario
AcessoPortal "*" -- "1" Contato
@enduml
```

- **Papel do tipo CLIENTE** só pode conter as permissões **do portal** (§3.1); papel INTERNO, só as **internas**. A divisão é pelo catálogo, não pelo prefixo: `portal.gerenciar_acessos` é interna. Garantido no domínio de `Papel`.
- `Vinculo.ClienteId` e `EscopoPortal`: obrigatórios quando o papel é CLIENTE, proibidos nos demais.
- Um mesmo login pode ser Membro no próprio tenant e Cliente em outro (ex.: um freelancer que também contrata uma agência). A troca de tenant ativo (ADR 0001) resolve.

---

## 3. Autorização — RBAC

### 3.1 Catálogo de permissões (v1)

**Internas**
```
cliente.ver | cliente.gerenciar
contrato.ver | contrato.gerenciar | contrato.ajustar_saldo | contrato.fechar_periodo
solicitacao.ver | solicitacao.criar | solicitacao.editar | solicitacao.comentar
tarefa.ver | tarefa.criar | tarefa.editar
projeto.ver | projeto.gerenciar
apontamento.ver | apontamento.criar | apontamento.editar_todos
recorrencia.ver | recorrencia.gerenciar
dashboard.ver
configuracao.gerenciar
portal.gerenciar_acessos
usuario.convidar | usuario.remover
papel.gerenciar
auditoria.ver
```

- **Triagem dos e-mails (F15k; RF-SOL-15; design do F15, D10):** sem permissão nova. Ler a triagem (lista, contagem, detalhe e anexos) e descartar um item exigem `solicitacao.criar` (o Leitor, sem ela, recebe `403` e não vê o item no menu; F15-72); converter um item em solicitação exige `solicitacao.criar` com um contato que já existe e também `cliente.gerenciar` quando pede para cadastrar o remetente como contato, porque cria um contato como o `POST /clientes/{id}/contatos` (F15l; sem ela, `403` antes de qualquer outra conferência e nada muda, F15-82), e juntar a uma solicitação, também `solicitacao.comentar`, a de quem escreve na conversa (F15m; sem ela, `403` e nada muda). O contato do portal, conta ou link, recebe `403`, como em toda rota interna (F15-79).
- **Entrega formal (F17b; RF-POR-10; design do F17, D6):** sem permissão nova. Marcar e desmarcar um anexo como entrega (`PUT`/`DELETE /anexos/{id}/entrega`) exigem `solicitacao.comentar`, a de quem responde ao cliente: o Leitor recebe `403` antes de qualquer outra conferência e nada muda (F17-11). O anexo de outra empresa, de comentário de tarefa ou da triagem dá `404` (F17-12), e a empresa só leitura, `422 empresa-somente-leitura` depois da permissão e do `404` (F17-15).
- **Relatório de horas (F16a; RF-REL-01; design do F16, pergunta 1 do G2):** sem permissão nova. `GET /relatorios/horas` exige `apontamento.ver`, a mesma que já mostra as horas de toda a equipe na tela Horas e no `GET /apontamentos` (Dono, Membro e Leitor por padrão; F16-37); sem ela, `403` antes de qualquer validação (F16-35). O contato do portal, conta ou link, recebe `403`, como em toda rota interna. A comparação com o contratado no agrupamento por contrato (F16d: contratado, consumido, saldo, percentual e a marca "passou") exige também `contrato.ver`, como o bloco de contratos do Panorama: sem ela, as linhas trazem só as horas e o contrato que as identifica, `comparacaoVisivel` vem falso e as somas da comparação nem são lidas (F16-28). A exportação `GET /relatorios/horas.csv` (F16e) segue as mesmas regras, pela mesma leitura (F16-36, F16-39, F16-40, F16-45); a proteção do arquivo está no §6.

**Do portal** (só em papel CLIENTE)
```
portal.solicitacao.ver | portal.solicitacao.criar | portal.solicitacao.comentar
portal.solicitacao.aprovar
portal.extrato.ver
```

### 3.2 Papéis padrão (semeados em cada tenant)

| Papel | Tipo | Permissões |
|---|---|---|
| **Dono** | INTERNO | Todas as internas. |
| **Membro** | INTERNO | Todas as internas **exceto**: `contrato.gerenciar`, `contrato.ajustar_saldo`, `contrato.fechar_periodo`, `apontamento.editar_todos`, `configuracao.gerenciar`, `usuario.*`, `papel.gerenciar`, `auditoria.ver`. |
| **Leitor** | INTERNO | Todas as `*.ver` internas **exceto `auditoria.ver`** + `dashboard.ver`. (Auditoria é dado de gestão: fica com o Dono e papéis customizados.) |
| **Cliente** | CLIENTE | Todas as `portal.*`. |

Efeito do `EscopoPortal` sobre o papel Cliente (aplicado na Application, além das permissões):

| Escopo | Solicitações visíveis | Extrato |
|---|---|---|
| `TODAS_DO_CLIENTE` | Todas do cliente | Sim |
| `PROPRIAS` | Só as que ele abriu ou em que é o contato (abrir pelo portal grava o contato logado: é a mesma regra) | **Não** (o extrato expõe pedidos de colegas); nem a lista de contratos |

### 3.3 Guardas (invariantes)
- **≥ 1 Dono por tenant**.
- Papel padrão não é excluível; papel em uso não é excluível sem realocação.
- Não é possível atribuir papel CLIENTE por `/convites` nem papel INTERNO pelo convite de contato.
- Revogar acesso de contato remove o `Vinculo` e **revoga todos os refresh tokens e links** dele naquele tenant.
- Inativar cliente revoga os acessos de todos os seus contatos.
- **Empresa só leitura** (RF-EMP-02, F14b, ADR 0015): em VENCIDA ou CANCELADA, a guarda de gravação do `AcorduDbContext`, ao lado da de isolamento, recusa incluir, alterar ou remover o que é da empresa (`422 empresa-somente-leitura`). Como roda no `SaveChanges`, a ordem é permissão (`403`), `404`, regras do caso de uso e só então a situação, sem código em cada caso de uso; nada é gravado. A situação é lida do banco uma vez por escopo, não do token, e vale pelo tenant da entidade gravada: quem tem vínculo em outra empresa grava lá. Toda entidade com `TenantId` é classificada (`ClassificacaoSomenteLeitura`, conferida por teste) como da empresa ou da pessoa ou rastro; tipo novo sem classificação nasce bloqueado. Da pessoa ou rastro: sino, preferências de aviso, link da agenda, seguidores, refresh tokens, trilha de auditoria, feed de atividade, outbox e a leitura de entrega formal (`LeituraEntrega`, F17a; design do F17, D1 e D3: a prova da entrega não tem buraco no só leitura, F17-28); a marca de entrega (`EntregaFormal`) é da empresa e fica barrada (F17-15). A regra entre as duas ("entrega com leitura não se desmarca") é conferida depois de travar a linha da entrega (convenções §1, "Regra entre uma raiz da empresa e uma de rastro"). Gravações fora do change tracker que seguem no só leitura: marcar o sino, seguir, liberar o envio na confirmação do e-mail, a sugestão (global), os expurgos (inclusive o `expurgo-email-entrada`, que apaga o registro de entrada por e-mail vencido em todas as empresas, F15e, F15-108) e a marca dos avisos de situação (F14j, condicionada à versão da linha). Os jobs por tenant percorrem só as empresas graváveis; a outbox descarta as mensagens de empresa só leitura e os avisos automáticos não saem dela (F14d), mas os e-mails da conta (confirmação, redefinição de senha) e os avisos de situação aos Donos (antes do fim do teste, no vencimento e antes do expurgo; F14j, RF-EMP-04), que não passam pela outbox, continuam saindo: os avisos vão só aos Donos e, antes da liberação do envio, só ao criador (RF-AUT-06). Na superfície do contato (`/portal/*`, `/auth/portal/*`; F14c), a recusa sai como `422 portal-indisponivel` com mensagem neutra ("fale com {prestador}"), escolhida pela rota, para o cliente do prestador não ler a situação comercial dele; `/portal/eu` só diz `envioDisponivel`. Aceitar convite antigo (equipe ou portal) é gravação da empresa: o `Vinculo` é barrado e a transação inteira volta, sem conta nova nem consumo do convite. A troca do link de acesso só grava trilha e passa; a sessão de link só lê.
- **Efeitos automáticos não pedem a permissão do alvo** (modelo §3.1, F11): a permissão é checada na ação que a pessoa faz, e as transições que o sistema deriva dela valem sem checagem própria. Hoje: criar tarefa (`tarefa.criar`) ou iniciar o cronômetro (`apontamento.criar`) tira a solicitação de ABERTA sem `solicitacao.editar`; iniciar o cronômetro põe a tarefa A_FAZER em FAZENDO sem `tarefa.editar`; a primeira resposta EXTERNA (`solicitacao.comentar`) faz o mesmo na solicitação. Ação conjunta escolhida pela pessoa (concluir ou cancelar tarefas junto) não é efeito automático: pede as duas permissões.

---

## 4. Autenticação

ASP.NET Core Identity (ADR 0001: confirmação de e-mail, lockout, política de senha, recuperação por e-mail via Resend).

**(Acordu, 7b, decidido em 09/10):**
- **Login não exige e-mail confirmado:** bloquear trava quem está experimentando o produto; quem registrou com o e-mail de outra pessoa perde a conta para o dono real pela redefinição de senha. A SPA avisa pelo `emailConfirmado` do `/auth/eu`. Conta criada por convite já nasce confirmada.
- **Tokens próprios** (`tokens_conta`), não os do Identity: 32 bytes, só o SHA-256 no banco, uso único, um novo pedido revoga os anteriores da mesma finalidade; confirmação 48 h, redefinição 1 h. Sem dependência das chaves do DataProtection (que se perderiam a cada recriação do container).
- E-mails da conta saem na própria requisição, depois do commit (são pedidos do próprio usuário, repetíveis e sem tenant para a outbox); falha no envio vai para o log.
- `senha/esqueci` não revela se o e-mail tem conta. Redefinir revoga todos os refresh tokens do usuário e zera o bloqueio. Conta com e-mail em `.invalid` (TLD reservado pela RFC 2606, o das contas fictícias da demonstração; RF-NEB-02, #226) não recebe o link nem ganha token: a resposta é a mesma da conta que não existe (`202`, sem corpo).

**(Acordu, proteção contra cadastro em massa, decidido em 04/11; RF-AUT-06, RF-AUT-07, RNF-SEG-10):** uma pessoa com vários e-mails podia criar empresas sem limite e usar convites e links para mandar e-mail a qualquer endereço com o domínio do Acordu, estragando a reputação de envio de que os clientes reais dependem.
- **Envio a terceiros só com e-mail confirmado:** enquanto o criador da empresa não confirmar o e-mail, a empresa não envia nada a outra pessoa (convites, link do portal, avisos). O login continua sem exigir confirmação. A empresa guarda o criador e a data da liberação (`Tenant.EnvioLiberadoEm`), gravada na primeira confirmação, pelo link ou pela redefinição de senha, e permanente (spec do F9, decisão 2). Convites e links recusados respondem `422 email-nao-confirmado`, depois da checagem de permissão.
- **Turnstile + limite de cadastro:** desafio do Cloudflare no formulário, conferido pela API, e limite próprio de cadastros por IP.
- **Expurgo:** cadastro sem confirmação em 7 dias e sem dados é apagado pelo job diário. Como o teste nunca foi usado, a linha do registro do documento criada por ele sai junto, e o documento pode abrir outro teste; a liberação que ele tenha usado não volta (decisão do Daniel, 18/11) (decisão 16 do G2 do F14, F14-104).
- **Expurgo da empresa só leitura (RF-EMP-03, F14i; design do F14, D6):** a empresa VENCIDA ou CANCELADA há 30 dias (`Empresas__DiasAteExpurgo`) é apagada pelo diário: todas as tabelas com `TenantId` (dados, vínculos, convites, acessos ao portal, sessões, trilha, feed, sino), os anexos e o logotipo no storage (pelas chaves lidas antes de apagar, depois do commit; a falha fica no log) e as contas sem presença em outra empresa (vínculo, sessão, contato ou empresa que ela criou). Sugestões ficam sem a empresa e a pessoa; o registro do documento fica, só com o HMAC. A remoção é `ExecuteDelete` sem filtros e fora das guardas, num ponto revisado (`ApagadorDeEmpresa`, o mesmo do cadastro abandonado), uma empresa por transação serializável com a situação repetida no `DELETE`. A sessão aberta cai: o refresh token saiu com a empresa (`401`) e o `/auth/eu` não acha mais o vínculo (`401`). A trilha do fornecedor (sem tenant, ADR 0014) não é apagada pelo expurgo.
- **Um teste por documento (RF-AUT-09, F14g; design do F14, D8 e decisão 8 do G2):** o cadastro exige CPF ou CNPJ, e um documento que já teve teste em outra empresa, existente ou expurgada, é recusado com a orientação de falar com o fornecedor (`contato@acordu.app.br`), salvo uma liberação do fornecedor ainda não usada (vale para um cadastro só).
  - O documento em claro fica só na empresa (`Tenant.Documento`), enquanto ela existe. O registro global (`documentos_teste`) guarda só o **HMAC-SHA256 do documento normalizado**, sem referência à empresa nem à pessoa, com a data do primeiro teste e a da liberação. SHA-256 puro de um CPF se desfaz por força bruta (10⁹ combinações); com a chave fora do banco, o hash não identifica ninguém sozinho.
  - Chave em segredo (`Documentos__ChaveHmac`, ≥ 32 bytes, secret `API_DOCUMENTOS_CHAVE`; a API não sobe sem ela, e o `deploy.yml` para antes de publicar). Em desenvolvimento e nos testes há uma chave fixa. **A chave não gira:** os documentos originais não ficam, então não há como recalcular os hashes; trocar ou perder a chave zera a regra para os documentos das empresas já expurgadas (as que existem ainda têm o documento, mas o registro antigo deixa de casar).
  - A liberação (área de operação, F14l, §5.5) calcula o HMAC do documento digitado e não o guarda; a trilha registra a ação sem o documento e sem o HMAC (só as datas da liberação). Uma liberação usada só volta a valer por uma liberação nova.
  - O que a recusa revela: que aquele CPF ou CNPJ já teve teste no Acordu (não quando nem em que empresa). A enumeração fica limitada pelo Turnstile e pelo limite de 3 cadastros por hora por IP, que contam as tentativas recusadas.
- **Cadastro por convite (RF-AUT-08, F14n; design do F14, D11 e D12):** o modo vem de `Cadastro__Modo` (`convite` ou `aberto`), **fail-closed**: sem a variável a API trata como `convite`, e o `deploy.yml` exige `CADASTRO_MODO` (abrir o cadastro é trocar a variável e fazer um deploy autorizado). No modo convite, só cria empresa quem traz o token de um convite de empresa válido emitido pelo fornecedor (área de operação, §5.5).
  - O convite é uma tabela global (`convites_empresa`), sem referência a empresa. Token de 32 bytes, base64url, **só o SHA-256 no banco** (índice único), comparado em tempo constante, gerado na emissão e no reenvio e posto só no e-mail; a resposta da área nunca o traz. Validade de `Cadastro__DiasConvite` dias (7) a partir do último envio; reenviar troca o token (o anterior para de valer) e revogar o invalida. **Retenção (#213):** o convite, com o e-mail de quem foi convidado, sai no job diário (`expurgo-convites`) 90 dias depois de usado, revogado ou vencido (o vencimento do último envio); o pendente dentro da validade nunca sai.
  - O e-mail do convite sai na requisição, depois do commit, como os da conta (não há tenant para a outbox); a falha volta ao fornecedor na resposta.
  - **E-mail fixo** (decisão 7 do G2): o cadastro precisa usar o e-mail do convite, e o link não passa adiante; o erro não revela o e-mail do convite. **Uso único:** o convite fica usado na mesma transação da empresa, com concorrência otimista (dois cadastros ao mesmo tempo: um passa), e qualquer recusa o deixa valendo.
  - Convite inexistente, vencido, usado ou revogado recebe a mesma recusa, sem distinguir. O convite é conferido antes do e-mail em uso: sem um convite que vale, o modo convite não deixa ninguém sondar se um e-mail tem conta. A consulta do convite (`POST /auth/registro/convite/consulta`) responde `401` igual para todo token que não vale e conta no limite das rotas de `/auth`.
  - Quem se cadastra pelo convite já provou o e-mail (o token chegou por ele): a conta nasce confirmada e a empresa liberada para enviar, como nas contas criadas por convite da equipe e do portal. E-mail que já tem conta é recusado como no cadastro aberto (decisão 18 do G2: o fornecedor convida outro e-mail).
  - O Turnstile e o limite de 3 cadastros por hora por IP valem nos dois modos e vêm antes do convite: a recusa deles não gasta o convite, e a tentativa com convite conta no limite.
- **Lista de espera (RF-AUT-08, F14o; design do F14, D12):** no modo convite, quem não tem convite deixa nome, e-mail, nome da empresa e uma mensagem opcional pela rota pública `POST /api/v1/lista-espera`, com o Turnstile (ação própria, `lista-espera`) e um limite próprio por IP (§9). A entrada fica numa tabela global, sem referência a empresa, e não gera e-mail. **Não revela quem está na lista:** o e-mail repetido não duplica nem muda a entrada (índice único) e recebe a mesma resposta `202` sem corpo. O fornecedor vê a lista na área e converte manualmente (convite de empresa para o e-mail da entrada) ou descarta (a entrada é apagada, e a trilha guarda só o e-mail e a situação; §5.5 e §8). Retenção: a entrada fica até o fornecedor descartar, inclusive a convidada (decisão do Daniel em 24/11); o expurgo do convite que saiu dela (#213) não mexe na entrada (a chave estrangeira é do lado do convite).
- **E-mail descartável (RF-AUT-10, F14p; design do F14, D9):** o cadastro e a lista de espera recusam e-mail de domínio descartável, ou de subdomínio de um deles (`400` no campo do e-mail, nada gravado), antes de qualquer consulta ao banco e, no cadastro, antes do convite. A lista é o arquivo versionado `src/Acordu.Infrastructure/Seguranca/dominios-descartaveis.txt`, embutido na API e lido uma vez: copiado da lista pública `disposable-email-domains` (licença CC0 1.0, domínio público), com a origem e o commit no cabeçalho. Não há chamada a terceiro nem download em runtime (o e-mail não sai do Acordu, e a rede fora do ar não vira recusa sem motivo). Atualizar é trocar o arquivo e o commit do cabeçalho num PR `melhoria`. O domínio com acento é comparado na forma ASCII (`xn--`). O convite de empresa da área de operação também passa por ela (#224): a emissão recusa com `400` no e-mail e o mesmo texto, e o convite a partir da lista de espera com `422 transicao-invalida` (a lista de domínios pode ter ganhado o da entrada depois da inscrição), sem gravar, enviar nem registrar na trilha; o cadastro com um convite antigo para esse e-mail continua recusado. Os convites da equipe e do portal não passam pela lista: quem convida escolhe o e-mail, e a pessoa não cria empresa.
- Fora, por ora: período de teste atrelado a cartão (entra com a cobrança, v3).

Fluxos específicos:
- **Registro:** cria `Usuario` + `Tenant` (o prestador, com o documento) + `Vinculo` Dono + `CalendarioUtil` padrão + papéis padrão, e cria ou usa o registro global do documento e, pelo convite de empresa, marca o convite como usado, na mesma transação.
- **Convite para a equipe (6e1):** equipe com `usuario.convidar` convida um e-mail com um papel INTERNO → e-mail com link de aceite → `POST /auth/convite` cria a conta (ou confere a senha da existente) e o `Vinculo` com o papel do convite. Mesmas regras de token do convite do portal; o convite é entidade própria (`ConviteEquipe`), não um vínculo pendente. Quem convida lista os papéis (`GET /papeis`, 22/10) para escolher; criar, editar e excluir papel e ver o catálogo continuam só com `papel.gerenciar`. Convidar com o papel Dono exige também `papel.gerenciar` (23/10): sem ela, quem convida não entrega todas as permissões.
- **Convite de contato para o portal:** equipe convida → e-mail com link de aceite → contato define senha (ou, se já tem conta, confirma com a senha dela) → `Vinculo` com papel Cliente, `ClienteId` e escopo; `Contato.UsuarioId` preenchido.
  - Token do convite como o do link (32 bytes, base64url, só o SHA-256 no banco), **gerado no envio do e-mail**, nunca em claro na outbox. Validade de 7 dias a partir do envio; reconvidar ou revogar invalida.
  - Conta existente exige a senha dela: o token prova acesso ao e-mail, mas não autoriza adotar uma conta que pode ser da equipe de outro prestador. A falha conta para o bloqueio.
  - Conta criada no aceite já nasce com e-mail confirmado (o token chegou por ele).
  - E-mail que já tem vínculo no tenant (equipe ou contato de outro cliente) é recusado no convite e de novo no aceite: um vínculo por usuário e tenant.
- **Link de acesso por solicitação** (sem conta): ver §5.3.

---

## 5. Sessões e tokens

### 5.1 Equipe e contatos com conta
Base (ADR 0001): access token JWT curto (30–60 min) + refresh token persistido e revogável. **Transporte (ADR 0007):** access token no corpo e em memória no SPA, enviado por `Bearer`; refresh só em cookie HttpOnly, Secure, SameSite=Strict, restrito a `/api/v1/auth`, com rotação e detecção de reuso. Claims: `sub`, `tenant_id`, `papel`, `permissoes`; **(Acordu)** para Cliente, também `cliente_id` e `escopo_portal`.
- **(Acordu) Portal:** a cada requisição em `/api/v1/portal`, a Api confere no banco que o usuário ainda é contato ativo do cliente, com vínculo, e usa o escopo do vínculo (não o da claim). Revogação vale na requisição seguinte, sem esperar o access token expirar; uma consulta indexada por requisição.

### 5.2 Troca de tenant
Um usuário Cliente em um tenant e Membro em outro troca de tenant e recebe token com o papel correspondente.

### 5.3 Sessão de link (RF-POR-08)
- Token do link: 32 bytes aleatórios (CSPRNG), base64url; no banco, **só o SHA-256**.
- Validade padrão 30 dias; revogável; um link por (solicitação, contato), reemitir revoga o anterior.
- `POST /auth/portal/link` troca o token por um **access token de 60 min, sem refresh**. Claims: `tenant_id`, `cliente_id`, `acesso_portal_id`, `solicitacao_id`, `tipo = LINK_SOLICITACAO`, permissões fixas (`portal.solicitacao.ver`, `.comentar`, `.aprovar`).
- A cada requisição, o middleware confere se o `AcessoPortal` continua válido (não revogado nem expirado) — revogação vale imediatamente, sem esperar o token expirar.
- Se o contato ganhar conta depois, o link continua funcionando até expirar.
- **(Implementação)** A conferência por requisição lê o `AcessoPortal` (não revogado, não expirado) e o contato dele (ativo, de cliente ativo). Sem `sub` no token: interação registrada pelo link tem como autor o Id do contato. O e-mail do link sai logo após o commit, na requisição (o link também volta na resposta da emissão), nunca pela outbox.

### 5.4 Link da agenda assinável (RF-COL-04, marco 15a)
- **O que é:** um link secreto por pessoa da equipe e tenant, para Google, Outlook e afins, que buscam a URL sem login: `GET /api/v1/agenda/{token}.ics`.
- **Token:** gerado como o da sessão de link (32 bytes de CSPRNG em base64url), com só o SHA-256 no banco (`assinaturas_agenda`).
  - Emitir de novo troca o token e o anterior para de funcionar.
  - A pessoa pode revogar, e emissão e revogação vão para a auditoria (`agenda.link.emissao`, `agenda.link.revogacao`).
- **Somente leitura:** o feed não abre sessão nem dá acesso a nenhuma outra rota.
  - Mostra só os itens da própria pessoa e só os tipos que o papel atual dela pode ver; a checagem é refeita a cada busca, e quem saiu da equipe recebe `404`.
  - Token desconhecido ou revogado também dá `404`, sem distinguir.
  - Limite de 30 buscas por minuto por IP (`RateLimit__Agenda__PorMinuto`).
- **Risco aceito:** o conteúdo vai para um calendário de terceiro. O padrão leva título e cliente, e na descrição só o prazo e o link para o Acordu, nunca o texto de interações.
- **Modo discreto:** opcional, com títulos genéricos ("Tarefa", "Prazo de solicitação"), sem cliente e sem descrição. Pode ser trocado sem trocar o link.

### 5.5 Sessão de operação (RF-NEB-01, ADR 0014, F14k)
- **Quem:** os e-mails de `Operacao__Operadores` (secret `API_OPERACAO_OPERADORES`), de contas existentes com o e-mail confirmado. Sem a configuração, ninguém é operador e a área responde `404`. Não há tela para conceder o papel; trocar o operador é um deploy.
- **Abertura:** `POST /api/v1/operacao/sessao` confere a senha pelo Identity (bloqueio de 5 falhas por 15 min, como o login; limite de 10 por minuto por IP das rotas de `/auth`) e a lista. Devolve um **access token de 30 min, sem refresh e sem cookie**, com só `sub` e `tipo = OPERACAO`: **sem `tenant_id`**, papel nem permissões. O SPA o guarda só em memória. Qualquer recusa, e o limite estourado, respondem o `404` de rota inexistente.
- **Contexto vazio por construção:** a sessão de operação não define tenant no `ContextoTenant`. Os filtros globais continuam valendo e não devolvem dado de negócio; a guarda de gravação recusa gravar em tenant. O que a área lê vem de consultas próprias na Infrastructure (pontos revisados de `IgnoreQueryFilters`), que projetam só os campos da relação (read side, "Área de operação").
- **Ações sobre a empresa (F14l, ADR 0014 item 5):** ativar, prorrogar, cancelar e reativar mudam só o `Tenant`, num **escopo próprio** com o tenant da empresa fixado (como os jobs), e o escopo da requisição continua vazio. Esse escopo é **marcado** para a mudança de situação (ADR 0015, item 2): a guarda de só leitura deixa passar só o `Tenant` alterado nos campos da situação (situação, fim do teste, início do só leitura, cancelamento, volta do só leitura); outro campo do `Tenant`, ou qualquer dado da empresa, na mesma gravação, é recusado como sempre. Levam `If-Match` com a versão do detalhe, conferida antes da regra (`409` na divergência; design D5). A empresa expurgada não existe mais: `404`.
- **Convites de empresa (F14n, F14-72 a F14-74):** a área emite um convite para um e-mail (um em aberto por e-mail), reenvia e revoga; lista e detalhe mostram o e-mail, a situação e as datas, nunca o token nem o hash. Ficam fora do escopo de tenant: a tabela é global e a área não cria empresa.
- **Lista de espera (F14o, F14-75 a F14-77):** a área lista as entradas por ordem de chegada (o que a pessoa mandou, a situação e o convite que saiu dela), convida a partir de uma entrada (o convite sai como o da emissão direta, com a entrada de origem, e a entrada fica convidada) e descarta (apaga a entrada; o convite que saiu dela fica, sem a origem). Fora do escopo de tenant, como os convites.
- **Empresa de demonstração (F14s, F14-87 a F14-90, F14-110; RF-NEB-02):** criar, restaurar e indicar rodam, como as ações de situação, num escopo próprio com o tenant da demonstração fixado; o escopo da requisição continua vazio, e a área só vê da demonstração o nome, a data e as pessoas indicadas (nome e e-mail). As contas fictícias (e-mails em `.invalid`) nascem **sem senha**: ninguém entra com elas, e um desses e-mails numa conta com senha nunca é reaproveitado. **Indicar** dá o papel Dono na demonstração a uma conta que já existe (com senha), pelo e-mail: não cria conta nem manda convite (decisão 17 do G2); sem conta, a recusa é no campo. A pessoa indicada entra pela troca de empresa, com as mesmas permissões de qualquer Dono, só na demonstração; quem não foi indicado não tem vínculo e recebe `403` ao trocar. **Tirar** a indicação apaga o vínculo e revoga as sessões dela ali. **Restaurar** apaga só o que tem o tenant da demonstração (o mesmo `ApagadorDeEmpresa` do expurgo), mantendo a empresa, as contas e as sessões, e semeia de novo; nenhuma outra empresa é tocada (teste de isolamento). **Nada sai dela por e-mail:** convite e link por e-mail → `422 demonstracao-sem-envio`; avisos automáticos descartados como no só leitura; o `senha/esqueci` para uma conta fictícia responde neutro e não envia nada (#226).
- **Liberação de documento (F14-71, F14-108):** a área recebe o documento digitado, normaliza, calcula o HMAC com a mesma chave do cadastro (§4) e acha o registro global por ele; o documento não é gravado em lugar nenhum nem vai para a trilha ou para o log, e um documento que nunca teve teste não cria registro (`422`). A liberação vale para um cadastro só.
- **Barreira de rota:** um middleware, logo depois da autenticação, responde `404` a qualquer requisição em `/api/v1/operacao/*` sem a sessão de operação (equipe, contato, link, token expirado ou ninguém), qualquer que seja o método ou a caixa do caminho, antes de `401`, `403`, `405` e `400`; e responde `404` à sessão de operação em toda rota não pública fora da área. Um filtro do grupo confere no banco, a cada requisição, que a conta do token continua operadora. As políticas da equipe e de quem tem conta exigem `tenant_id`, e a de operação exige a ausência dele (segunda camada).
- **No SPA (F14m, F14-64):** a área (`/operacao`, código em `apps/web/src/areaOperacao`, carregado sob demanda) guarda o token só na memória do módulo `shared/sessao/sessaoOperacao.ts`, separado da sessão da equipe e da sessão por link: sem refresh, sem cookie (o cliente da área usa `credentials: 'omit'`), sem `BroadcastChannel` nem armazenamento do navegador; no fim dos 30 min, ou se a lista recebe `404` da barreira, a sessão acaba e a área volta para a entrada. Com sessão da equipe, do contato ou por link aberta na aba, `/operacao` e as rotas dela caem no "não encontrado" e uma sessão de operação que houvesse é encerrada; sem sessão de operação, as rotas internas vão para a entrada sem chamar a API. Nenhuma tela da empresa ou do portal importa a área nem tem link para ela (regra do ESLint). O documento da liberação fica só no campo enquanto se digita: nem endereço, nem armazenamento, nem cache, e o campo se esvazia depois do `204`.
- **Defesa em camadas, como no portal:** barreira de rota (404), DTOs próprios sem campo de negócio, teste de arquitetura (`Acordu.Application.AreaOperacao` e as consultas da área não referenciam tipos de negócio nem o portal), filtros globais com o contexto vazio.
- **Tempo de resposta:** toda recusa da abertura (e-mail sem conta, senha vazia, conta bloqueada, senha errada, fora da lista, e-mail não confirmado) confere uma senha pelo hasher do Identity (a real, ou um hash fixo descartável) e grava a trilha, para o tempo não separar conta existente, bloqueio e operador.
- **Riscos aceitos:**
  - sem segundo fator nesta versão (fora de escopo do F14); a senha do operador é a barreira, com lista fechada, sessão curta sem refresh, bloqueio do Identity e trilha de toda ação;
  - **bloqueio provocado:** qualquer pessoa que saiba o e-mail do operador bloqueia a conta dele por 15 min com 5 senhas erradas, pela área ou pelo login (o bloqueio é da conta e o limite de 10 por minuto por IP é o de `/auth`, compartilhado). É o custo do bloqueio do Identity, que o ADR 0014 (item 2) manda valer; a redefinição de senha desbloqueia, e as tentativas ficam na trilha;
  - **diferença residual de tempo:** a abertura da sessão faz hash e grava a trilha, e uma rota inexistente não; a senha errada também grava a contagem de falhas no Identity. Medindo o tempo, dá para saber que `POST /operacao/sessao` existe, e com muitas amostras talvez separar a senha errada das demais recusas. Aceito no nível 0: a rota em si não protege dado (a barreira é a lista, a senha e o bloqueio), e o limite por IP restringe as amostras.

---

## 6. Proteção de dados

- **Em trânsito:** HTTPS obrigatório (Cloudflare na borda do SPA e da API; Google entre o Worker e o Cloud Run; TLS até o Neon), HSTS.
- **Em repouso:** criptografia gerenciada pelos provedores (Neon, R2). Dados hospedados nos EUA (ADR 0010): a transferência internacional consta na política de privacidade.
- **Política de privacidade e termos de uso (F14f, RF-AUT-11, RNF-PRIV-03):** páginas públicas `/privacidade` e `/termos` do SPA, com versão e data de vigência (convenções §4), ligadas no entrar e nas telas de acesso, no aceite de convite do portal e no pé do portal (só a política, para o contato). A política diz os papéis (o fornecedor controlador dos dados de cadastro e conta; prestador controlador e o fornecedor operador dos dados dos clientes dele), os fornecedores e a hospedagem nos EUA, e a retenção: expurgo da empresa só leitura em 30 dias e do cadastro abandonado em 7 (RF-EMP-03, RF-AUT-07), só o hash do documento depois do expurgo, backups de 14 dias, trilha de auditoria de 12 meses, inclusive a do fornecedor (ADR 0008, ADR 0014), e avisos e atividade de 90 dias. Canal do titular: `contato@acordu.app.br`. Prazo ou fornecedor novo que trata dado pessoal muda a política (e a versão) no mesmo PR. **Aceite (F14h, D10 e D16 do F14):** só com os textos publicados (`TextosLegais__Publicados`, a mesma variável que mostra as páginas), o cadastro e o aceite de convite da equipe exigem o aceite dos dois textos na versão vigente, e a conta guarda a versão de cada um, o nome do fornecedor que o texto trazia e a data (tabela global `aceites_textos`, apagada com a conta); versão nova ou troca do nome do fornecedor (ADR 0017) pede "ciente", sem bloquear o uso. Com os textos não publicados, nada de aceite é pedido nem gravado. O contato do portal nunca aceita nem marca "ciente" (a relação dele é com o prestador).
- **Coluna:** sem criptografia de coluna no v1 (textos precisam de busca full-text).
- **LGPD:** o prestador é **controlador** dos dados dos seus clientes; o Acordu é **operador**. Exportação e exclusão por tenant sob solicitação; exclusão de contato anonimiza nome/e-mail nas interações, preservando o histórico do trabalho.
- **Nada de dado de cliente em log e no Discord:** só identificadores e status. O erro inesperado vai ao log com a rota modelo (`/api/v1/tarefas/{id}`), o método e os ids de tenant e usuário; o caminho com valores, a query, o corpo e os cabeçalhos ficam de fora (F13a, RNF-OPS-01). No Discord, o erro vai pela impressão digital (tipo, quadro do código, rota modelo e versão), sem a mensagem da exceção (F13b). Os webhooks são segredo: só em variável de ambiente, e o log do HttpClient do Discord fica desligado porque registraria a URL.
- **Exceção, sugestões (F13e, decisão 4 da spec do F13):** o texto da sugestão vai a #sugestoes com o número, a tela e o nome da empresa (a empresa é cliente do fornecedor, não dado do prestador), nunca com o nome ou o e-mail da pessoa. A janela avisa para não escrever dados de clientes. A sugestão fica fora dos tenants, e o expurgo de um cadastro ou de uma empresa só leitura tira dela a empresa e a pessoa; a mensagem que já saiu em #sugestoes (nome da empresa e texto) fica no Discord, e num MEI o nome da empresa pode ser o da pessoa.
- **E-mails recebidos (F15d; design do F15, D6 e D14; ADR 0016, itens 5 e 8):** a mensagem bruta não é guardada. Cada e-mail aceito para uma empresa deixa só um registro de entrada (`emails_recebidos`, da empresa), com o SHA-256 da identificação da mensagem e do destino, o SHA-256 do e-mail do remetente, o instante e o resultado; nada do assunto, do texto nem dos endereços em claro. Retenção de 7 dias (`EmailEntrada__DiasRegistro`) pelo passo `expurgo-email-entrada` do diário, também nas empresas só leitura (F15e, F15-108; design D16). O automático, o laço e o spam ou vírus do filtro do provedor deixam só esse registro, como `IGNORADO` (F15-85, F15-87, F15-88). Os endereços e o conteúdo recebidos nunca vão ao log da API nem do Worker: só a contagem por desfecho. **Triagem (F15h, F15k; D10):** o e-mail de remetente não identificado fica no item da triagem (remetente, assunto, texto e anexos, só para quem tem `solicitacao.criar`) até ser tratado ou por **30 dias** (`EmailEntrada__DiasTriagem`): o passo `expurgo-email-entrada` do diário apaga o item não tratado com os anexos (banco e storage), em todas as empresas, inclusive as só leitura (F15-77, F15-107; D16), porque é dado pessoal de quem talvez nem seja cliente. O descarte pela equipe apaga na hora (F15-76).
- **Exportação CSV do relatório de horas (F16e; design do F16, D5; convenções §3):** o arquivo é gerado na API, com as permissões da rota JSON (`apontamento.ver`; comparação só com `contrato.ver`) e os erros em Problem Details antes de qualquer byte. Contra **injeção de fórmula** (OWASP), todo campo de texto vindo de quem usa (nome de pessoa e de cliente) que começa por `=`, `+`, `-`, `@`, tabulação ou `\r` sai com um apóstrofo na frente, e o campo com `;`, aspas ou quebra de linha vai entre aspas (RFC 4180), para um nome não deslocar colunas; números e rótulos da API não passam pela regra. A resposta vai com `Cache-Control: no-store` (nem o navegador nem um proxy guardam o arquivo, que tem as horas da equipe inteira). É da equipe: o portal não tem relatório nem exportação (nenhuma rota em `/api/v1/portal`), o arquivo não tem descrição de apontamento (só nomes e somas), e o contato do portal ou a sessão de link recebe `403` (F16-39, F16-40). Nome do arquivo e conteúdo sem o nome do fornecedor (ADR 0017).
- **App instalável (F12f):** o service worker só guarda a página "Sem conexão" e o ícone; nenhuma resposta da API nem página do app fica no aparelho, então um computador compartilhado não guarda dados de outra empresa ou cliente.
- **Notificação do navegador (F12c):** a escolha (por empresa e pessoa, para quem entra depois no mesmo computador não herdar), as marcas de "já mostrada" e o intervalo do lembrete do cronômetro (F12d) ficam no `localStorage` do navegador, só com ids e números; o texto da notificação é o título do aviso do sino, que a pessoa já vê. Desligar no Acordu não revoga a permissão do navegador (ela é do site); a pessoa revoga nas configurações do navegador.

---

## 7. Anexos

- Upload via API (a API faz streaming para o object storage); nunca upload direto do navegador ao bucket no v1.
- Limites: 20 MB por arquivo, 5 por interação; tipos permitidos por lista (imagens, PDF, documentos Office, texto, zip). Conferência pelo conteúdo (*magic bytes*), não só pela extensão.
- Chave no bucket: `{tenantId}/{solicitacaoId}/{anexoId}` — sem nome original na chave. Anexos da triagem de e-mails (F15h; design do F15, D10): `{tenantId}/triagem/{itemId}/{anexoId}`, fora das pastas das solicitações; a conversão (F15l) e a junção (F15m) copiam para a chave da solicitação antes do commit (`CopyObject` no próprio bucket, sem o arquivo passar pela API; as cópias saem se a gravação falhar) e os arquivos da triagem saem depois do commit, e o item apagado (descarte, F15k, ou o expurgo de 30 dias) leva os seus, depois do commit, em melhor esforço. Download com `solicitacao.criar`, pela rota do item (`/triagem-email/{id}/anexos/{anexoId}`): o anexo de outro item, de outra empresa ou de item já tratado é `404`.
- **Download:** a API verifica permissão (e visibilidade EXTERNA, no portal) e devolve (`200 { url }`) uma URL pré-assinada de **5 minutos**, que o navegador abre; o bucket recebe a requisição sem o token da API. O bucket é privado.
- `Content-Disposition: attachment` sempre (evita executar HTML/SVG no navegador).
- Antivírus fora do v1 (registrado como risco; avaliar ClamAV em container quando houver clientes pagantes).
- **Anexos do e-mail recebido** (F15g; RF-SOL-11, RNF-SEG-07; design do F15, D14): a mesma política e a mesma detecção pelo conteúdo, mas **um por um**: em vez de recusar o e-mail inteiro (o portal recusa o envio), cada parte fora da política fica de fora com o motivo, e as válidas entram até o 5º, na ordem do MIME. Toda parte que não é o corpo em texto conta, inclusive a imagem embutida (`cid:`). Nunca entram, qualquer que seja o conteúdo: mensagem anexada (`message/*`, que passaria como texto), as partes de um e-mail cifrado (`multipart/encrypted`) e as assinaturas e chaves (`application/pgp-*`, `application/pkcs7-*`). O nome do arquivo perde caminho e caracteres de controle. Os válidos sobem com a chave da solicitação acima (ou, do remetente não identificado, com a chave da triagem, F15h), antes do commit, e saem se a gravação falhar (inclusive na corrida de duas entregas iguais); os recusados não são guardados (só o nome e o motivo, na nota do sistema INTERNA e no registro de entrada de 7 dias, para o aviso de recebida ao próprio contato; do não identificado, no item da triagem, só para a equipe). O nome dos arquivos, como o resto do e-mail, nunca vai ao log.
- **(Implementação, 10a)** `AWSSDK.S3` no endpoint S3 configurado (hoje o R2, região `auto`; path style, checksums só quando exigidos, upload sem `aws-chunked`). Arquivos validados (quantidade, tamanho, tipo pelo conteúdo) **antes** de enviar qualquer um; enviados antes do commit e removidos (melhor esforço) se a gravação falhar — órfão eventual fica no bucket (o R2 não tem versionamento; ADR 0010 §8). Tipos detectados por tabela própria de assinaturas (`TiposDeArquivo`); a extensão só desempata ZIP × Office, OLE × Office antigo e texto × CSV.

---

## 8. Auditoria (v1)

Quem, tenant, ação, alvo, quando (IP opcional). Não audita leituras. Mecanismo, retenção e IP atrás do proxy: [ADR 0008](adr/0008-trilha-de-auditoria.md).

- Registro na mesma transação da ação (`IAuditoria`, chamada nos casos de uso); ações com nome estável (lista no contrato §11a). Status e responsável da solicitação pelos eventos, num manipulador dentro da transação, para cobrir todos os caminhos.
- Login com sucesso fica no tenant da sessão emitida; com falha, **sem tenant** (e-mail digitado, motivo, IP), visível só para a operação. Troca de link por sessão fica no tenant do link, sem usuário.
- **Área de operação (ADR 0014, item 6):** toda ação dela fica **sem tenant**, com o operador em `usuario` e ação `operacao.*`, fora do alcance de qualquer empresa, e sobrevive ao expurgo dela. Desde o F14k: abertura da sessão de operação (`operacao.sessao`) e recusa (`operacao.sessao.falha`, com o e-mail digitado e o motivo). Desde o F14l: ativar, prorrogar, cancelar e reativar uma empresa (`operacao.empresa.*`, alvo a empresa, `dados` com a situação e as datas antes e depois) e liberar um documento (`operacao.documento.liberacao`, sem alvo e só com as datas da liberação antes e depois: **nunca o documento nem o HMAC**). Desde o F14n: emitir, reenviar e revogar um convite de empresa (`operacao.convite.*`, alvo o convite, `dados` com o e-mail convidado e a situação e a validade antes e depois; **nunca o token**). Desde o F14o: convidar a partir de uma entrada da lista de espera (`operacao.lista.convite`, alvo a entrada, `dados` com o e-mail dela, a situação antes e depois e o convite emitido, além da `operacao.convite.emissao` do convite) e descartar a entrada (`operacao.lista.descarte`, `dados` só com o e-mail e a situação e as datas de antes: o nome, a empresa e a mensagem não ficam na trilha). Desde o F14s: criar e restaurar a empresa de demonstração (`operacao.demonstracao.criacao`, `.restauracao`, alvo a demonstração, `dados` com o nome e a contagem de clientes antes e depois) e indicar ou tirar uma pessoa (`operacao.demonstracao.indicacao`, `.retirada`, `dados` com o e-mail dela e o papel antes e depois). A linha entra na mesma transação da ação; a ação recusada não grava nada. **Conferência (F14-70, F14p):** toda ação da área tem `antes` e `depois` em `dados` (`null` do lado em que o alvo não existe: o `antes` da emissão do convite, o `depois` do descarte), o operador, o instante e a empresa (no alvo) ou o e-mail (em `dados`) afetado; um teste funcional percorre cada ação e falha se aparecer uma ação `operacao.*` ou uma rota de ação da área sem o seu caso. Ler a lista e o detalhe não é auditado (leitura). Exceção única: o convite aos operadores sem conta (`/internal/jobs/convite-operadores`, com o token dos jobs; ADR 0017) grava a emissão com `usuario` vazio, porque é do sistema; a marca de sistema só existe nessa rota, e sem ela toda ação da área exige o operador.
- Leitura: `GET /auditoria` com `auditoria.ver` (Dono e papéis customizados). Contato nunca lê.
- Retenção: 12 meses (job diário de expurgo), porque guarda IP e e-mail.


- Login: sucesso e falha; troca de link por sessão; sessão de operação (abertura e recusa).
- Área de operação: ações sobre a situação das empresas e liberação de documento (F14l); convites de empresa (F14n).
- Usuários: convite, remoção, troca de papel, capacidade semanal.
- Portal: concessão/revogação de acesso de contato, emissão/revogação de link, alteração de escopo.
- Contratos: criação, edição, suspensão/encerramento, ajuste de saldo, fechamento de período.
- Apontamentos: edição e exclusão (com valor anterior).
- Solicitações: mudança de status, de responsável e de contrato; anexo marcado ou desmarcado como entrega formal (`entrega.marcacao`, `entrega.desmarcacao`, F17b), alvo a solicitação, com o `anexoId` e a `interacaoId` (sem o nome do arquivo), só quando o estado muda. As leituras da entrega pelo contato não vão à trilha (leitura).
- Empresa: carga e remoção dos dados de exemplo pelo Dono (`exemplos.carga`, `exemplos.remocao`, F14r), com quantos clientes de exemplo entraram ou saíram; recebimento por e-mail ligado ou desligado (`configuracao.recebimento-email`, F15b), com o antes e o depois, sem o endereço de entrada.
- Triagem dos e-mails: descarte de um item (`triagem.descarte`, F15k), alvo o item, com o motivo dele; conversão em solicitação (`triagem.conversao`, F15l), alvo o item, com o motivo e o resultado (`solicitacaoId`, `contatoId`, `contatoCadastrado`); junção a uma solicitação (`triagem.juncao`, F15m), alvo o item, com o motivo e o resultado (`solicitacaoId`, `interacaoId`, `contatoId`). Nunca o endereço nem o texto do e-mail (ADR 0008). O expurgo de 30 dias do diário não vai à trilha, como os outros expurgos.

---

## 9. Requisitos adicionais

- **Rate limiting:** login, `/auth/portal/link` (por IP e por token), abertura de solicitação pelo portal, upload de anexos.
  - Sessão de operação (`POST /operacao/sessao`, F14k): o limite das rotas públicas de `/auth` (10 por minuto por IP, compartilhado com elas), mas o estouro responde `404`, não `429`, para não revelar a rota (§5.5).
  - Sugestões (`POST /api/v1/sugestoes`, F13e): 5 por hora por pessoa, contadas no banco (valem entre instâncias) → `429 limite-requisicoes`.
  - Relato de erro do app (`POST /api/v1/erros-web`, pública, F13d): 10 por minuto por IP, IPv6 por /64 (`RateLimit__ErrosWeb__PorMinuto`), corpo de até 16 KB. Vai sem cookie nem token; a API limpa e-mails, ids, números longos e a query antes de registrar, e o app não manda id de contato, cliente ou link.
  - As rotas públicas de `/auth` (login, convites, inclusive a consulta do convite de empresa, recuperação de senha) e o reenvio da confirmação: 10 por minuto por IP (`RateLimit__Auth__PorMinuto`).
  - **Cadastro (`/auth/registro`): limite próprio**, 3 por hora por IP (padrão, `RateLimit__Registro__PorHora`; IPv6 agrupado por /64, para trocar de endereço dentro do prefixo não renovar a cota), mais o Turnstile (RNF-SEG-10, 04/11). Substitui o de `/auth` nessa rota: o ASP.NET aplica uma política por rota, e os 3 por hora já são mais restritos que os 10 por minuto.
  - **Lista de espera (`POST /api/v1/lista-espera`, pública, F14o): limite próprio**, 3 por hora por IP (padrão, `RateLimit__ListaEspera__PorHora`; IPv6 por /64), separado do cadastro (esgotar um não afeta o outro); as tentativas recusadas contam. Mais o Turnstile, como no cadastro.
  - **Turnstile (F9c, F14o):** conferido no servidor por HTTP (`siteverify`), sem SDK, com sucesso, a ação da rota (`registro` no cadastro, `lista-espera` na lista de espera: o token de uma não vale na outra) e hostname. Fail-closed: sem resposta do Cloudflare (ou com o segredo do servidor recusado, que vai para o log como erro), o cadastro ou a entrada na lista é recusado. Desligado sem `Turnstile__Segredo`. As chaves de teste do Cloudflare não servem com ele ligado: a resposta delas traz outro hostname e é recusada.
  - **Renovação da sessão (`/auth/refresh`): limite próprio, 30 por minuto por refresh token** (`RateLimit__Refresh__PorMinuto`; a partição é o hash do cookie, e sem cookie o IP). Fica fora do limite por IP porque cada carga de página renova: um escritório atrás de um IP só, ou alguém com várias abas, esgotava o limite do login e caía na tela de entrar com a sessão ainda válida (achado da fumaça do F1c3; decidido em 15/10). O risco de abuso é baixo: sem um refresh válido a resposta é 401, e reapresentar um token já trocado revoga as sessões (ADR 0007).
- **Borda da API (ADR 0010 §3, F8b):** com `Proxy__TokenOrigem`, a API responde 404 a toda requisição sem o `X-Origem-Token` do Worker de `api.acordu.app.br`, antes de proxy, autenticação e rate limit. O IP do rate limit e da auditoria vem do `X-Forwarded-For` com `Proxy__Saltos=2` (Worker + front do Cloud Run), que só vale com o token ativo; sem ele, um salto. CORS só para `Cors__Origem` (`https://acordu.app.br`), com credenciais.
- **Entrada por e-mail (F15d a F15n; design do F15, D1, D5, D11, D12 e D14; ADR 0016, itens 1 a 3 e 9):** o e-mail chega pelo Cloudflare Email Routing (subdomínio `entrada.acordu.app.br`, regra *catch-all*) ao Worker `acordu-email-entrada`, que o repassa, pela borda (com o `X-Origem-Token`), a `POST /internal/email/entrada`. Conferências, nesta ordem:
  - **token:** `X-Email-Token` igual a `EmailEntrada__Token` (secret `API_EMAIL_ENTRADA_TOKEN`, o mesmo no Worker como `TOKEN_ENTRADA`), em tempo constante; sem ele, ou sem o token configurado, `404`, como os jobs. Repetir uma requisição autêntica só reprocessa o que a idempotência descarta;
  - **tamanho:** `EmailEntrada__TamanhoMaximoBytes` (25 MiB): o Worker recusa a entrega (`setReject`) acima dele, e a API responde `413` pelo `Content-Length` ou na leitura em stream, sem gravar (F15-89);
  - **destino → empresa:** o código do endereço é procurado entre todas as empresas numa consulta revisada (`Persistence.EntradaEmail.EmpresasDeEntrada`, só o Id, a situação e a opção; teste de arquitetura), e o resto roda num escopo com o tenant fixado, com os filtros e as guardas de isolamento e de só leitura (ADR 0002, ADR 0015). Endereço que não é de empresa nenhuma, empresa só leitura ou com o recebimento desligado: nada é gravado, nem o registro de entrada (F15-05, F15-19, F15-22);
  - **respostas que não revelam:** `202` sem corpo para tudo o que foi tratado ou ignorado, sem dizer qual (ADR 0016, item 2): quem vê o Worker não aprende a situação nem a configuração das empresas. Nada é respondido ao remetente (sem *backscatter*);
  - **conteúdo:** lido com o MimeKit (biblioteca de protocolo, sem conta nem serviço); MIME ilegível responde `202` para o servidor de origem não repetir;
  - **automáticos, laço e filtro (F15e; D11, D12; ADR 0016, item 9):** antes da identificação, o e-mail automático (devolução, `mailer-daemon`/`postmaster`/`noreply`, `Auto-Submitted`, `Precedence`, listas, `X-Autoreply`, `multipart/report`; contrato §18), o que vem de um endereço do próprio Acordu (domínio de entrada ou do remetente dos avisos) e o que o filtro do provedor marca como spam ou vírus são descartados com o registro `IGNORADO` e a contagem no log; nada é criado nem respondido. É o que impede o laço entre empresas e entre o Acordu e as respostas automáticas (F15-85, F15-86, F15-88). O plano gratuito do provedor não expõe nota de spam nem antivírus (risco aceito no G2; D11): o Worker manda `ok`, e o descarte por `spam`/`virus` vale para o provedor que indicar.
  - **identificação e autenticidade (F15f; D11; ADR 0016, item 3):** só o remetente conhecido abre solicitação: o `From` com um endereço só, de exatamente um contato ativo de cliente ativo **da empresa do destino** (a consulta dos contatos roda no escopo dela, sob os filtros; o mesmo e-mail em outra empresa não conta, F15-21), com `X-Email-Autenticidade: pass` do Worker (o domínio do remetente confirmou o e-mail; `fail` e `none` não). O envelope não identifica (é do servidor que entregou, e o redirecionamento o reescreve). O conteúdo entra só como texto (assunto e corpo, o HTML convertido sem marcação nem script; D14), e o horário é o da recepção. O aviso de recebida vai só ao contato identificado, com as regras de liberação de sempre (RF-AUT-06): o remetente não identificado não recebe nada;
  - **triagem do não identificado (F15h; D10; ADR 0016, item 4):** quem não é remetente conhecido vai à triagem da empresa do destino, com o motivo (desconhecido, contato inativo, contato em mais de um cliente, ou "remetente não confirmado" quando o `From` é de um contato e a autenticidade não é `pass`, F15-26): um e-mail forjado em nome de um contato nunca abre solicitação nem entra em conversa, e a equipe vê que o domínio não confirmou. O item é por tenant e sem cliente (o contato do portal nunca o vê, e a guarda recusa gravá-lo no contexto dele); nada é respondido ao remetente;
  - **resposta na conversa (F15i; D3; ADR 0016, item 3):** o endereço da conversa (`{código}+{token}@…`) é só roteamento: o token é procurado **dentro da empresa do código** (índice `(tenant_id, token)`, sob o filtro de tenant), então o de outra empresa, adulterado ou de uma conversa que não existe mais não leva a solicitação nenhuma, e o e-mail segue como e-mail novo ou triagem na empresa do código (F15-40); o "#N" do assunto e os cabeçalhos de resposta nunca contam (F15-37). Achada a conversa, só entra na conversa quem é **contato ativo do cliente da solicitação**, de cliente ativo, com autenticidade `pass` (o contato dela ou um colega, F15-38; a exceção do RNF-SEG-02): o token sozinho não grava nada. A mensagem é EXTERNA de quem respondeu, como pelo portal, e o portal a mostra só a quem já via a solicitação (o escopo não muda: o colega PROPRIAS continua sem vê-la). Os avisos da solicitação continuam indo só ao contato dela; o aviso dos anexos recusados da resposta vai a quem respondeu **sem link** e só com o número da solicitação, sem o título, porque o link sem senha abriria a solicitação a quem o escopo não deixa ver, e o título é dela. A resposta de quem não é contato ativo do cliente (outro cliente, desconhecido, inativo, forjado) não entra: vai à triagem da empresa com a solicitação respondida, sem nada responder (F15-39, isolamento por cliente). A resposta a solicitação encerrada abre outra, do mesmo cliente e de quem respondeu, com o título "Continuação: <título da anterior>" (F15-33; quem respondeu é contato ativo do cliente e passa a ser o contato da nova). Do texto fica só o novo, sem a citação do aviso (D13), que podia levar o link sem senha do contato;
  - **limites (F15n; D12; ADR 0016, item 9):** contra enxurrada, laço entre sistemas e a cota do provedor, contados pelo registro de entrada **da empresa do destino** (sob o filtro de tenant: uma empresa cheia não retém nada de outra, F15-91): por empresa, `EmailEntrada__PorEmpresaPorDia` (300) e-mails que criaram algo nas últimas 24 horas, conferido logo depois do automático, do laço e do filtro; por remetente (hash do `From`), `EmailEntrada__NovasPorRemetentePorHora` (10) e-mails novos (que abriram solicitação ou foram à triagem) na última hora, antes de abrir ou de ir à triagem (F15-90), o que também limita quanto um desconhecido põe na triagem; por solicitação, `EmailEntrada__RespostasPorSolicitacaoPorHora` (30) respostas que entraram na última hora, antes da resposta entrar (F15-92). O excedente fica só no registro (`RETIDO`, sem conteúdo nem endereço): nada é criado, nada sobe ao storage, nada é respondido (sem *backscatter*) e nenhum aviso sai, e o retido não conta em limite nenhum (quem insiste não fica preso além da janela). A equipe sabe pelo sino, a quem tem `solicitacao.criar`, no máximo uma vez por hora na empresa, sem nada do e-mail retido. Valor presente e inválido impede a subida;
  - **log (F15-109; convenções §5; RNF-OPS-01):** cada e-mail deixa uma linha só com o desfecho (inclusive os retidos e os recusados pelo tamanho), e o Worker, só o resultado do repasse; nunca o endereço do remetente ou do destino, o assunto ou o conteúdo (teste que percorre todos os resultados, na API e no Worker).
- **Segredos de produção no GitHub (F8f):** ficam como secrets do repositório; qualquer workflow do próprio repositório pode lê-los. Risco aceito no nível 0, com escrita só do Daniel e MFA (`deploy-ci-acordu-v1.md` §7).
- **Headers de segurança:** HSTS, CSP (sem `unsafe-inline` no portal), `X-Content-Type-Options`, `Referrer-Policy: same-origin` (o token do link não pode vazar por Referer — a SPA troca o token e remove-o da URL na primeira carga).
  - **CSP, `connect-src`:** `'self'`, `https://api.acordu.app.br` (a API fica noutra origem do mesmo site, ADR 0010), `https://viacep.com.br` e `https://brasilapi.com.br`. O SPA consulta o CEP direto no ViaCEP para preencher o endereço do cliente (decidido em 16/10), e o CNPJ na BrasilAPI (item abaixo). O `pnpm csp:conferir` confere essa lista exata, sem curinga. As chamadas vão sem cookie e sem Referer, então cada serviço só recebe o dado público que consulta (o ViaCEP, o CEP; a BrasilAPI, o CNPJ); se falhar, a pessoa preenche à mão. O script inline do tema em `index.html` entra na CSP por hash, não por `unsafe-inline`. A CSP e os demais cabeçalhos do SPA vão no arquivo `_headers` do Cloudflare Pages; os da API, num middleware da própria API.
  - **Consulta de CNPJ (RF-CLI-08, 04/11):** feita do navegador na BrasilAPI (`https://brasilapi.com.br/api/cnpj/v1/{cnpj}`, dados abertos da Receita; spec do F10, decisão 1a, sem provedor de reserva), como o CEP: a origem entra no `connect-src`, a chamada vai sem cookie e sem Referer, e só o CNPJ (dado público de empresa) sai do Acordu. Pela API do Acordu não, no nível 0: gastaria CPU do Cloud Run e somaria todos os usuários no limite por IP do provedor. CPF nunca é enviado a terceiros.
  - **Política completa do SPA (F8d, `apps/web/public/_headers`):** `default-src 'self'`; `script-src 'self'` + hash do script de tema + `https://challenges.cloudflare.com` (Turnstile do cadastro, F9e); `style-src 'self'` + hashes dos dois `<style>` fixos que o React Aria injeta (toque e rolagem de modal), **sem `unsafe-inline`** (os `style={}` do React vão pelo CSSOM, que a CSP não bloqueia); `img-src 'self' data: https://*.r2.cloudflarestorage.com` (logotipo do portal por URL assinada); `font-src 'self'`; `frame-src https://challenges.cloudflare.com` (o desafio é um iframe); `frame-ancestors 'none'`; `base-uri` e `form-action 'self'`; `object-src 'none'`. Mais HSTS (1 ano, subdomínios), `X-Frame-Options: DENY` e `Permissions-Policy` sem câmera, microfone, localização e pagamento. `connect-src 'self' https://api.acordu.app.br https://viacep.com.br https://brasilapi.com.br` (item acima). A CI confere os hashes contra o build, o Cloudflare em `script-src` e `frame-src`, a lista exata do `connect-src` sem curinga e a ausência de `unsafe-inline` (`pnpm csp:conferir`). Os clientes HTTP usam `credentials: 'include'`: o cookie da sessão só vai às rotas de `/api/v1/auth` pelo caminho dele, e a API só aceita a origem do SPA com credenciais (CORS).
- **Testes obrigatórios:**
  - cross-tenant (ADR 0001) e **cross-cliente** (ADR 0002), em integração e API;
  - papel Cliente em rota interna → 403;
  - sessão de link acessando outra solicitação → 404; link revogado → 401 na requisição seguinte;
  - área de operação (F14-63): equipe, contato, link e anônimo → 404 igual a rota inexistente em toda `/api/v1/operacao/*`; sessão de operação → 404 nas rotas de negócio (F14-62);
  - nenhuma resposta do portal com interação/tarefa/apontamento interno;
  - Membro sem `contrato.gerenciar` → 403 ao criar contrato.

# Acordu — Setup de Infraestrutura (nível 0)

| | |
|---|---|
| **Versão** | 0.4 |
| **Data** | 03/11/2026 |
| **Objetivo** | Provisionar o nível 0 do ADR 0010: Google Cloud (Cloud Run, Artifact Registry, Scheduler), Neon, Cloudflare (DNS, Pages, Worker, R2) e Resend. |
| **Natureza** | Runbook operacional (ordem de execução) + registro do estado provisionado (ver fim). |

> Substitui o runbook da Oracle Cloud (`setup-infra-oracle-acordu.md`), descartado com o ADR 0006. O histórico está no git.

> **Aviso de recência:** planos gratuitos mudam sem aviso. Antes de provisionar, confirme os limites vigentes do Cloud Run, Cloud Scheduler, Artifact Registry, Neon Free, R2 e Workers (tabela no ADR 0010).

---

## 0. Nomenclatura

| Recurso | Nome |
|---|---|
| Conta de faturamento Google | `acordu-billing` |
| Projeto Google | `acordu-prod` |
| Serviço Cloud Run | `acordu-api` (`us-east4`) |
| Repositório do Artifact Registry | `acordu` (`us-east4`, Docker) |
| Service accounts | `acordu-api`, `acordu-deployer` |
| Pool de Workload Identity | `github` (provider `acordu-repo`) |
| Jobs do Cloud Scheduler | `acordu-tick`, `acordu-diario` |
| Projeto Neon | `acordu` (banco `acordu`; roles `acordu_migrator`, `acordu_app`) |
| Buckets R2 | `acordu-anexos`, `acordu-backups` |
| Tokens R2 | `acordu-api-anexos`, `acordu-backup` |
| Worker | `acordu-api-borda` (`api.acordu.app.br`) |
| Projeto Pages | `acordu-web` (`acordu.app.br`) |

---

## Parte 0 — Contas

1. **MFA** em Google, Neon, Cloudflare, GitHub e Resend, com códigos de recuperação guardados **fora** do provedor e um segundo fator cadastrado (ADR 0010 §10).
2. Conta de faturamento **`acordu-billing`** com cartão. O free tier do Google exige faturamento ativo; o alerta de orçamento (A1) é a proteção.

---

## Parte A — Google Cloud

### 1. Projeto e faturamento
1. Criar o projeto **`acordu-prod`** e vinculá-lo à `acordu-billing`.
2. Ativar APIs: Cloud Run, Artifact Registry, Cloud Scheduler, IAM Credentials, Security Token Service, Cloud Monitoring.
3. **Alerta de orçamento** na `acordu-billing`, valor baixo (ex.: R$ 10), alertas em 50/90/100%. Não bloqueia gasto.

### 2. Artifact Registry
- Repositório Docker **`acordu`** em `us-east4`.
- **Política de limpeza:** apagar qualquer imagem com mais de 7 dias, mantendo sempre as 5 versões mais recentes (a regra *Keep* vence a *Delete*). Só apagar as sem tag não limparia nada: cada deploy marca a imagem com o SHA do commit. Aplicada em 04/11 pelo Cloud Shell:
  ```
  cat > limpeza.json <<'EOF'
  [
    {"name": "manter-5", "action": {"type": "Keep"}, "mostRecentVersions": {"keepCount": 5}},
    {"name": "apagar-antigas", "action": {"type": "Delete"}, "condition": {"tagState": "ANY", "olderThan": "7d"}}
  ]
  EOF
  gcloud artifacts repositories set-cleanup-policies acordu --location=us-east4 --policy=limpeza.json --no-dry-run
  ```

### 3. Service accounts
| Service account | Papéis | Uso |
|---|---|---|
| `acordu-api` | nenhum | Identidade do Cloud Run (a API não chama serviços do Google). |
| `acordu-deployer` | `roles/run.admin`; `roles/artifactregistry.writer` no repositório `acordu`; `roles/iam.serviceAccountUser` em `acordu-api` | Deploy pelo GitHub Actions. |

**Nenhuma chave JSON** é criada.

### 4. Workload Identity Federation
1. Pool **`github`** com provider OIDC **`acordu-repo`** (`https://token.actions.githubusercontent.com`).
2. Condição: `assertion.repository_id == '<id do repositório>' && assertion.ref == 'refs/heads/main'` (o id numérico: `gh api repos/dansantxs/acordu --jq .id`). Pelo id e não pelo nome: o nome no token vem com a caixa do GitHub (`dansantxs/Acordu`), a comparação diferencia maiúsculas e o primeiro deploy foi recusado por isso.
3. `roles/iam.workloadIdentityUser` em `acordu-deployer` para `principalSet://iam.googleapis.com/projects/<número do projeto>/locations/global/workloadIdentityPools/github/*`; quem restringe ao repositório e à `main` é a condição do provider.
4. No repositório: variáveis `GCP_WIF_PROVIDER` e `GCP_PROJECT_ID` (ver "Segredos do GitHub").

### 5. Cloud Run
Criado pelo primeiro deploy (Actions → **Deploy** → Run workflow, na `main`; `deploy-ci-acordu-v1.md` §4), com os parâmetros do §2.2 de lá. Anotar a URL `*.run.app` para a variável `ORIGEM` do Worker. Enquanto a variável `BORDA_ATIVA` não for `true`, o deploy confere o health direto na URL `*.run.app` (com o token de origem), porque a borda ainda não aponta para o serviço; depois de C4, pela borda.

### 6. Cloud Scheduler (depois do primeiro deploy e do Worker)
Fuso `America/Sao_Paulo`, região `us-east4`, cabeçalho `X-Job-Token` (o valor do secret `API_JOBS_TOKEN`), retry com backoff curto:
- **`acordu-tick`:** `*/15 7-19 * * 1-6` → `POST https://api.acordu.app.br/internal/jobs/tick`.
- **`acordu-diario`:** `40 6 * * *` → `POST https://api.acordu.app.br/internal/jobs/diario`.

Política de alerta do Cloud Monitoring sobre tentativas falhas dos dois jobs, com aviso por e-mail (conferir o custo antes de criar).

---

## Parte B — Neon

1. Projeto **`acordu`**, **Postgres 17**, **`aws-us-east-1`**, plano Free. Autoscaling de **0,25 a 1 CU**; suspensão padrão.
2. Banco **`acordu`**, dono **`acordu_migrator`** (criado pelo console).
3. Role da aplicação, pelo SQL Editor, como `acordu_migrator`:
   ```sql
   CREATE ROLE acordu_app LOGIN PASSWORD '<gerar>';
   REVOKE ALL ON DATABASE acordu FROM PUBLIC;
   GRANT CONNECT ON DATABASE acordu TO acordu_app;
   GRANT USAGE ON SCHEMA public TO acordu_app;
   ALTER DEFAULT PRIVILEGES FOR ROLE acordu_migrator IN SCHEMA public
     GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO acordu_app;
   ALTER DEFAULT PRIVILEGES FOR ROLE acordu_migrator IN SCHEMA public
     GRANT USAGE, SELECT ON SEQUENCES TO acordu_app;
   ```
4. Connection strings no formato do Npgsql (`Host=...;Database=acordu;Username=...;Password=...;SSL Mode=Require`), não a URI `postgresql://` do console:
   - **direta** (host sem `-pooler`) com `acordu_migrator` → secret `NEON_MIGRATOR` (migrations e `pg_dump`; o `backup.yml` converte para a libpq);
   - **pooled** (host com `-pooler`) com `acordu_app` e `Maximum Pool Size=10` → secret `API_CONNECTION_STRING`.

---

## Parte C — Cloudflare

### 1. Domínios
1. Registrar **`acordu.app.br`** e **`acordu.com.br`** no registro.br e delegar para o Cloudflare.
2. `acordu.com.br` e `www.acordu.app.br`: regra de redirecionamento permanente para `https://acordu.app.br`.

### 2. R2
Dois buckets **privados**, sem domínio público nem `r2.dev`:

| Bucket | Uso | Configuração |
|---|---|---|
| `acordu-anexos` | Anexos e logotipos (runtime) | Sem lifecycle. CORS desligado (download por URL pré-assinada com redirecionamento). |
| `acordu-backups` | Dumps diários do banco | Lifecycle: apagar objetos com mais de 14 dias. |

Tokens de API do R2 (S3):
- **`acordu-api-anexos`:** *Object Read & Write* só em `acordu-anexos` → secrets `API_R2_CHAVE_ACESSO` / `API_R2_CHAVE_SECRETA`.
- **`acordu-backup`:** *Object Read & Write* só em `acordu-backups` → secrets `R2_BACKUP_CHAVE_ACESSO` / `R2_BACKUP_CHAVE_SECRETA`.

Endpoint S3: `https://<id-da-conta>.r2.cloudflarestorage.com` (secret `R2_ENDPOINT`), região `auto`. Conferir no primeiro deploy que a URL pré-assinada de download funciona (teste manual de anexo).

### 3. Pages
Projeto **`acordu-web`** (upload direto pelo `wrangler pages deploy`, sem integração Git; o primeiro deploy o cria), domínio `acordu.app.br`.

Token de API do Cloudflare para o `deploy.yml` (secret `CLOUDFLARE_API_TOKEN`; o ID da conta vai em `CLOUDFLARE_ACCOUNT_ID`). O Cloudflare não restringe token a um script ou projeto, só a conta e zona; o mínimo é:
- conta: *Workers Scripts: Edit*, *Workers KV Storage: Edit* (o KV da vigia é criado no primeiro deploy) e *Cloudflare Pages: Edit*;
- zona `acordu.app.br`: *Workers Routes: Edit* e *DNS: Edit* (o domínio personalizado `api.acordu.app.br` do Worker cria o registro).

Conferir no primeiro deploy; se o `wrangler` pedir outra permissão, acrescentá-la aqui.

### 4. Worker da borda
1. Script **`acordu-api-borda`** publicado pelo `deploy.yml` (`infra/cloudflare/api-borda`).
2. Rota/domínio personalizado **`api.acordu.app.br`**.
3. Variável `ORIGEM` = URL `*.run.app`; segredo `TOKEN_ORIGEM` com **o mesmo valor** do secret `API_TOKEN_ORIGEM`, gerado antes do primeiro deploy (o deploy o grava em `Proxy__TokenOrigem` da API): `pnpm exec wrangler secret put TOKEN_ORIGEM` em `infra/cloudflare/api-borda`, ou pelo painel. O `wrangler.toml` tem `keep_vars = true`: os deploys do `deploy.yml` preservam a `ORIGEM` definida no painel.
4. Conferir `curl https://api.acordu.app.br/api/health` e criar a variável do repositório `BORDA_ATIVA=true`: daí em diante o health do deploy passa pela borda.

### 5. Turnstile do cadastro (RNF-SEG-10, F9)
1. No painel do Cloudflare: **Turnstile** → Add widget. Nome `acordu-cadastro`, hostname **`acordu.app.br`**, modo *Managed*.
2. A chave do site (pública) vai na variável do repositório `TURNSTILE_CHAVE_SITE`; a chave secreta, no secret `API_TURNSTILE_SEGREDO` (vira `Turnstile__Segredo` da API). O `deploy.yml` recusa publicar sem as duas (confere antes da nova revisão).
3. Depois do primeiro deploy, criar uma conta de teste em `acordu.app.br/cadastro` e conferir que passa. A API confere o hostname que o Cloudflare devolve (o de `App__UrlPublica`); se todo cadastro voltar com "Confirme que você não é um robô", ver no Turnstile do painel o hostname registrado nas tentativas e se a `Referrer-Policy: same-origin` do SPA interfere. Segredo errado aparece no log da API como erro (EventId 312). Conferência negativa: `curl -X POST https://api.acordu.app.br/api/v1/auth/registro -H 'Content-Type: application/json' -d '{"nome":"x","email":"x@exemplo.com","senha":"senha-bem-comprida","nomeEmpresa":"x"}'` responde `400` com `errors.tokenTurnstile`.
4. A lista de espera (F14o, `POST /api/v1/lista-espera`) usa o mesmo widget, com a ação `lista-espera` (o servidor confere a ação de cada rota): nada muda no painel. Conferência negativa: `curl -X POST https://api.acordu.app.br/api/v1/lista-espera -H 'Content-Type: application/json' -d '{"nome":"x","email":"x@exemplo.com","nomeEmpresa":"x"}'` responde `400` com `errors.tokenTurnstile`.

---

## Parte D — Resend

O Acordu envia e-mail para os **clientes dos clientes**: reputação de domínio importa.
1. Adicionar `send.acordu.app.br` no Resend; criar no Cloudflare os registros indicados (SPF, DKIM, MX de retorno).
2. **DMARC:** `TXT _dmarc.acordu.app.br "v=DMARC1; p=none; rua=mailto:<seu-email>"` (subir para `quarantine` após algumas semanas).
3. Remetente `nao-responda@send.acordu.app.br`; chave de API exclusiva do Acordu → secret `API_RESEND_CHAVE`.
4. **Caixa de entrada `contato@acordu.app.br`** (o canal do fornecedor, variável `CONTATO_FORNECEDOR`): o Acordu só envia pelo Resend, e quem recebe é o **Cloudflare Email Routing**, que encaminha para uma caixa pessoal.
   - **Antes de ativar**, em DNS da zona `acordu.app.br`, apagar do **domínio raiz** o MX nulo (`acordu.app.br` → `.`, prioridade 0) e o `TXT "v=spf1 -all"`: eles dizem que o raiz não recebe nem envia e-mail, e o Cloudflare recusa a ativação com "Registros MX existentes que não são da Cloudflare entram em conflito". **Manter** os registros de `send.acordu.app.br` (Resend) e o `_dmarc`.
   - No painel novo do Cloudflare, no nível da **conta** (não da zona): **Computação › Serviço de hospedagem de e-mail › Encaminhamento de e-mails** (Email Routing) › **Adicionar domínio** › escolher a zona `acordu.app.br` › **Verificar e ativar**. Aceitar os registros que ele propõe **no domínio raiz** (`acordu.app.br`): MX `route1.mx.cloudflare.net`, `route2.mx.cloudflare.net` e `route3.mx.cloudflare.net`; SPF `TXT "v=spf1 include:_spf.mx.cloudflare.net ~all"`; e o DKIM (o `TXT` em `<seletor>._domainkey` com o nome e o valor que ele mostra).
   - **Endereços de destino** (no topo da tela do Encaminhamento de e-mails): cadastrar a caixa pessoal e confirmar pelo link que chega nela (só endereço verificado recebe encaminhamento).
   - **Regras de roteamento:** endereço personalizado `contato` → ação "Enviar para um e-mail" → a caixa verificada. Testar mandando um e-mail de fora para `contato@acordu.app.br`.
   - Sem conflito com o Resend: ele usa o subdomínio `send.acordu.app.br` (SPF, DKIM e MX de retorno próprios), e o Email Routing fica no raiz. O DMARC do passo 2 (`_dmarc.acordu.app.br`) segue como está e vale para os dois.
5. **Entrada por e-mail `entrada.acordu.app.br`** (F15d; design do F15, D1, D2 e D11; ADR 0016): os e-mails mandados aos endereços das empresas (`{código}@entrada.acordu.app.br`) e às conversas (`{código}+{token}@…`) chegam pelo Email Routing ao Worker `acordu-email-entrada`, que os repassa à API pela borda.
   - **Antes do merge do F15d:** gerar o secret `API_EMAIL_ENTRADA_TOKEN` (`openssl rand -base64 48`; tabela abaixo). O `deploy.yml` o passa à API (`EmailEntrada__Token`) e ao Worker (`TOKEN_ENTRADA`).
   - **Antes do merge do F15d, no painel:** Encaminhamento de e-mails (o mesmo do passo 4) › **Configurações** › **Subdomínios** (ou "Adicionar subdomínio") › `entrada` (na zona `acordu.app.br`). Aceitar os registros que ele propõe **só no subdomínio** `entrada.acordu.app.br`: MX `route1/2/3.mx.cloudflare.net` e o SPF `TXT "v=spf1 include:_spf.mx.cloudflare.net ~all"`. **Não tocar** nos do raiz (passo 4) nem nos de `send` (Resend). O DMARC do raiz vale para o subdomínio (política `sp` herdada).
   - **Conferir aqui (premissa do D2):** que o Email Routing aceita o subdomínio com regra *catch-all* própria. Se não aceitar, a alternativa é `entrada+{código}@acordu.app.br` no raiz, e o formato do endereço volta ao G2 antes do F15e.
   - **Depois do primeiro deploy do F15d** (o Worker precisa existir): no subdomínio `entrada.acordu.app.br`, **Regras de roteamento** › **Pegar tudo** (*catch-all*) › ação **"Enviar para um Worker"** › `acordu-email-entrada` › ativar. Endereço personalizado não é preciso: o código de cada empresa é sorteado.
   - **Conferência com e-mail real:** ligar o recebimento da própria empresa (desde o F15o, em Configurações › Empresa, interruptor "Receber solicitações por e-mail"; antes, pelo `PUT /api/v1/configuracoes/recebimento-email` `{ "ligado": true }`) e mandar um e-mail de uma conta Gmail e de uma Outlook ao endereço dela ("Endereço de entrada", na mesma seção; ou `GET /api/v1/configuracoes/empresa`, `enderecoEntrada`). No log do Worker (Workers › `acordu-email-entrada` › Logs; os Workers Logs ficam ligados pelo `wrangler.toml`, e o fluxo em tempo real serve antes do primeiro deploy com eles): `repassada (202); carimbo presente; autenticidade pass`. Se vier `carimbo ausente`, a premissa do D11 caiu: a conferência de DKIM na API (D11 b) entra antes do F15f. No log da API (Cloud Logging): `Entrada por e-mail: Registrada.` (até o F15f, o e-mail é só registrado) e, com o recebimento desligado de novo, `Entrada por e-mail: Desligada.`. Um e-mail acima de 25 MiB volta ao remetente como não entregue. Registrar o achado (servidor do carimbo, Gmail e Outlook) nas notas do F15.
   - O token do Cloudflare do `deploy.yml` (C3) já tem *Workers Scripts: Edit*, que basta para publicar o Worker e o segredo; a regra do Email Routing não é feita pelo `wrangler`. Se o primeiro deploy do Worker falhar por permissão, o passo só avisa (não segura o deploy): acrescentar a permissão que o erro pedir e rodar o deploy de novo.

---

## Parte E — Monitoramento

- **Vigia (F13h):** o Worker `acordu-vigia` sobe pelo `deploy.yml`, com o KV e o segredo `DISCORD_ALERTAS`; não há nada a configurar à mão. Sem UptimeRobot (ADR 0012). Se o primeiro deploy criar o KV `acordu-vigia-estado` e falhar antes de publicar a vigia (ou se a vigia for apagada), o deploy seguinte não consegue criar outro com o mesmo nome: apague o namespace no painel (Workers → KV) e rode o deploy de novo.
- **Discord (ADR 0012):** um servidor privado com três canais, cada um com um webhook (Configurações do canal → Integrações → Webhooks):
  - **#alertas** → secret `DISCORD_ALERTAS`: erros da API e do app, jobs com falha, queda, deploy e backup que falharam. Deixe a notificação do celular ligada.
  - **#deploy** → secret `DISCORD_DEPLOY`: deploy ok, heartbeat do backup e resumo do diário. Pode ficar silenciado.
  - **#sugestoes** → secret `DISCORD_SUGESTOES`: as sugestões das equipes.
  - Os workflows e a API usam os mesmos secrets (o `deploy.yml` passa os três para a API). Sem um deles, aquele canal só fica sem avisos.
  - Opcional: variável `OPERACAO_LINK_ERROS` com o link do Error Reporting do projeto, que vai nos avisos de erro.
- Sem Sentry (ADR 0012): os erros ficam no Error Reporting, pelos logs JSON da API.

---

## Segredos do GitHub

Repositório → Settings → Secrets and variables → Actions. Só os nomes ficam aqui; os valores, nunca.

| Tipo | Nome | Conteúdo |
|---|---|---|
| Variável | `GCP_WIF_PROVIDER` | Nome completo do provider `acordu-repo` (A4) |
| Variável | `GCP_PROJECT_ID` | `acordu-prod` |
| Variável | `BORDA_ATIVA` | `true` depois de C4; o health do deploy passa a ir pela borda |
| Variável | `TURNSTILE_CHAVE_SITE` | Chave do site do widget `acordu-cadastro` (C5); vai para o build do SPA |
| Variável | `CONTATO_FORNECEDOR` | `contato@acordu.app.br` (decisão 14 do G2 do F14): o canal do fornecedor nas faixas, recusas e avisos. Vai para o build do SPA (`VITE_CONTATO_FORNECEDOR`) e para a API (`Fornecedor__Contato`); obrigatória no `deploy.yml`. O endereço recebe pelo Cloudflare Email Routing (Parte D, passo 4) |
| Variável | `NOME_FORNECEDOR` | Obrigatória (ADR 0017): quem fornece o Acordu nos textos da API e do SPA (hoje, o nome da empresa). Sem ela o deploy para; o padrão "o Acordu" é só de desenvolvimento |
| Variável | `ARTIGO_FORNECEDOR` | Obrigatória (ADR 0017): `a`, `o` ou `nenhum`, o artigo do nome nos textos ("a Exemplo", "o Grupo Exemplo", "Exemplo Ltda"). Ausente ou outro valor para o deploy |
| Variável | `TEXTOS_LEGAIS_PUBLICADOS` | Opcional (F14f, F14h). Só aceita `true` ou `false` (outro valor para o deploy). `true` publica no SPA as páginas `/termos` e `/privacidade`, os links delas nas telas de acesso e do portal e a caixa de aceite no cadastro e no convite da equipe (`VITE_TEXTOS_LEGAIS_PUBLICADOS`) e, na mesma variável, liga o aceite na API (`TextosLegais__Publicados`: exigido e gravado, "ciente" de versão nova); sem ela, tudo escondido e nada de aceite. **Criar só depois da issue #194** (registro da empresa e marcadores do texto resolvidos), num deploy fora do horário de uso (deploy-ci §7) |
| Variável | `CADASTRO_MODO` | **Obrigatória** (F14n, design do F14, D11): `convite` (o lançamento, decisão 6 do G2) ou `aberto`. Vai à API como `Cadastro__Modo`. Sem ela, ou com outro valor, o deploy para antes de publicar. **Criar antes do primeiro deploy com o F14n** (`convite` fecha o cadastro já, antes da tela do convite no F14q; `aberto` o mantém como hoje até lá). Trocar o modo: mudar a variável e fazer um deploy |
| Variável | `EMAIL_ENTRADA_DOMINIO` | **Obrigatória** (F15b, design do F15, D2): `entrada.acordu.app.br`, o domínio dos endereços de entrada por e-mail das empresas. Vai à API como `EmailEntrada__Dominio`. Sem ela, ou com um valor que não é nome de domínio, o deploy para antes de publicar. **Criar antes do merge do F15b.** Só o nome: o subdomínio no Email Routing e a regra para o Worker vêm no F15d (Parte D, passo 5) |
| Variável | `BACKUP_ATIVO` | `true` quando Neon e R2 estiverem prontos; liga o agendamento do `backup.yml` |
| Secret | `NEON_MIGRATOR` | String direta, `acordu_migrator` (B4) |
| Secret | `API_CONNECTION_STRING` | String pooled, `acordu_app` (B4) |
| Secret | `API_JWT_CHAVE` | 64 bytes aleatórios (`Jwt__ChaveAssinatura`) |
| Secret | `API_JOBS_TOKEN` | 32 bytes aleatórios (`Jobs__Token`; o mesmo no Scheduler) |
| Secret | `API_TOKEN_ORIGEM` | 32 bytes aleatórios; o mesmo valor vai no `TOKEN_ORIGEM` do Worker (C4) |
| Secret | `API_RESEND_CHAVE` | Chave do Resend (D3) |
| Secret | `API_TURNSTILE_SEGREDO` | Chave secreta do widget do Turnstile (C5) |
| Secret | `API_DOCUMENTOS_CHAVE` | Texto aleatório de pelo menos 32 bytes (`openssl rand -base64 32`, 44 caracteres; criado assim em 16/11; `Documentos__ChaveHmac`, F14g): chave do HMAC do registro "um teste por documento". Obrigatória no `deploy.yml` (≥ 32 bytes). **Nunca trocar:** trocar ou perder a chave faz o Acordu esquecer quais documentos já tiveram teste nas empresas expurgadas (segurança §4). Guarde uma cópia fora do GitHub |
| Secret | `API_SEGUNDO_FATOR_CHAVE` | 32 bytes aleatórios em base64 (`openssl rand -base64 32`, 44 caracteres; `Conta__ChaveSegundoFator`, F20e): chave AES-256-GCM que cifra o segredo do segundo fator de cada conta (segurança §6). Obrigatória no `deploy.yml` (32 bytes em base64). **Criar antes do primeiro deploy depois do merge do F20e:** sem ele, o `deploy.yml` para antes de publicar. **Guarde uma cópia fora do GitHub:** perder a chave desliga, na prática, o segundo fator de todos (cada pessoa entra pela recuperação). Para girar: copie o valor atual para `API_SEGUNDO_FATOR_CHAVE_ANTERIOR`, gere um novo em `API_SEGUNDO_FATOR_CHAVE` e faça o deploy; o próximo código aceito de cada conta regrava o segredo com a nova |
| Secret | `API_SEGUNDO_FATOR_CHAVE_ANTERIOR` | Opcional, vazio sem rotação (`Conta__ChaveSegundoFatorAnterior`, F20e): a chave anterior do segundo fator, que ainda decifra os segredos gravados antes da rotação. Presente e fora de 32 bytes em base64, o `deploy.yml` para |
| Secret | `API_OPERACAO_OPERADORES` | Opcional (F14k, ADR 0014): e-mails das contas que abrem a área de operação, separados por vírgula (`Operacao__Operadores`). A conta precisa existir no Acordu, com o e-mail confirmado e, desde o F20h, com o segundo fator ligado (Minha conta; guarde os códigos de recuperação). Sem ele, a área inteira responde `404` e o deploy só avisa no log; um item que não é e-mail para o deploy. Trocar o operador: mudar o secret e fazer um deploy. É secret (e não variável) para a lista de quem opera não ficar visível nos logs do Actions |
| Secret | `API_EMAIL_ENTRADA_TOKEN` | Opcional (F15d, design do F15, D5): `openssl rand -base64 48`. O mesmo valor vai à API (`EmailEntrada__Token`) e ao Worker `acordu-email-entrada` (`TOKEN_ENTRADA`), pelo `deploy.yml`. Sem ele, a rota de entrada responde `404`, o Worker não repassa nada (os servidores de origem recebem falha temporária) e o deploy avisa no log. **Criar antes do merge do F15d** (Parte D, passo 5). Trocar: mudar o secret e fazer um deploy (API e Worker mudam juntos) |
| Secret | `R2_ENDPOINT` | Endpoint S3 do R2 (C2) |
| Secret | `API_R2_CHAVE_ACESSO`, `API_R2_CHAVE_SECRETA` | Token `acordu-api-anexos` (C2) |
| Secret | `R2_BACKUP_CHAVE_ACESSO`, `R2_BACKUP_CHAVE_SECRETA` | Token `acordu-backup` (C2) |
| Secret | `CLOUDFLARE_API_TOKEN`, `CLOUDFLARE_ACCOUNT_ID` | Token do deploy e ID da conta (C3) |
| Secret | `DISCORD_ALERTAS`, `DISCORD_DEPLOY`, `DISCORD_SUGESTOES` | Webhooks de #alertas, #deploy e #sugestoes (E) |
| Variável | `OPERACAO_LINK_ERROS` | Opcional: link do Error Reporting nos avisos de erro (E) |

O `deploy.yml` recusa publicar se faltar algum obrigatório; sem `R2_ENDPOINT`, a API sobe sem anexos. Os valores aleatórios: `openssl rand -base64 48`.

---

## Restore

### Conferir o backup num Postgres local (antes do primeiro cliente; F8-31)

1. Baixar o dump do dia com o token `acordu-backup` (as mesmas variáveis do `backup.yml`):
   ```
   AWS_ACCESS_KEY_ID=... AWS_SECRET_ACCESS_KEY=... AWS_DEFAULT_REGION=auto \
   AWS_REQUEST_CHECKSUM_CALCULATION=when_required AWS_RESPONSE_CHECKSUM_VALIDATION=when_required \
   aws s3 cp s3://acordu-backups/db/AAAA-MM-DD.dump . --endpoint-url <R2_ENDPOINT>
   ```
2. Subir o Postgres 17 local (`docker compose -f docker-compose.dev.yml up -d`, porta 5434). Com o cliente 17 da imagem, sem instalar nada:
   ```
   docker run --rm --network host -e PGPASSWORD=acordu_dev -v "$PWD:/d" postgres:17 \
     createdb -h localhost -p 5434 -U acordu acordu_restore
   docker run --rm --network host -e PGPASSWORD=acordu_dev -v "$PWD:/d" postgres:17 \
     pg_restore -h localhost -p 5434 -U acordu -d acordu_restore --no-owner --no-privileges /d/AAAA-MM-DD.dump
   ```
3. Subir a API com `ConnectionStrings__Acordu` apontando para `acordu_restore` e conferir login e dados de uma empresa.

### Restore em produção (F22c; F22-66)

A cópia traz de volta os dados e o acesso de quem foi **anonimizado depois dela**. Por isso a API só aponta para o banco restaurado depois do passo 6: nunca antes, nem "só para conferir". Tudo é manual.

Os comandos com senha leem as variáveis do ambiente, para ela não ficar no histórico (`read -rs PGPASSWORD && export PGPASSWORD`).

1. **Cortar o acesso ao banco antigo.** Se ele não abre mais, não há o que cortar. No SQL Editor do Neon, banco antigo, como `acordu_migrator`:
   ```sql
   REVOKE ALL ON ALL TABLES IN SCHEMA public FROM acordu_app;
   ```
   Vale no comando seguinte de cada conexão, inclusive das já abertas (trocar a senha não: só barra conexão nova). Escapa só o que já estava em andamento: um comando que já tinha começado, e o `COMMIT` de uma transação que já tinha gravado. O `/api/health` continua verde, porque não consulta o banco.
   - Conferir: entrar no Acordu e salvar alguma coisa **têm de falhar**. Se passar, não siga.
   - Provado num Postgres 17 local, direto e por um PgBouncer em modo de transação. O pooler do próprio Neon não foi testado: a conferência acima é que garante.
   - Se o incidente atravessar as 04:00, ponha `BACKUP_ATIVO=false`: o backup guardaria o banco antigo como a cópia do dia.
2. **Restaurar num banco novo**, que a API ainda não conhece, no mesmo projeto do Neon ou em outro. Criar o banco com dono `acordu_migrator` e rodar nele o SQL da Parte B, passo 3, com o nome do banco novo (sem o `CREATE ROLE`, se o projeto é o mesmo). Baixar o dump (passo 1 da seção acima) e restaurar pelo endpoint **direto**; os `GRANT` da Parte B antes do `pg_restore` é que dão acesso às tabelas:
   ```
   docker run --rm -e PGPASSWORD -e PGSSLMODE=require -v "$PWD:/d" postgres:17 \
     pg_restore -h <host-direto> -U acordu_migrator -d <banco-novo> --no-owner --no-privileges --exit-on-error /d/AAAA-MM-DD.dump
   ```
3. **Migrations**, no checkout do commit que será publicado (o comando do passo 5 recusa um banco sem elas), com `ACORDU_CONNECTION` igual à connection string direta do banco novo, com `acordu_migrator`:
   ```
   scripts/bundle-migrations.sh ./efbundle && ./efbundle
   ```
4. **Buscar no log as anonimizações desde a cópia.** Esperar uns minutos depois do corte, para o log chegar. O horário é em UTC; use o começo do dia da cópia, porque sobrar linha não faz mal (a que já está na cópia não muda nada) e faltar deixa os dados de volta:
   ```
   gcloud logging read \
     'resource.type="cloud_run_revision" AND jsonPayload.eventId=700
      AND jsonPayload.categoria="Acordu.Infrastructure.Persistence.Clientes.RegistroDeAnonimizacao"
      AND timestamp>="AAAA-MM-DDT00:00:00Z"' \
     --project=acordu-prod --order=asc --format='value(jsonPayload.message)' > anonimizacoes.txt
   ```
   Cada linha é `Contato anonimizado: empresa=… cliente=… contato=… autor=… numero=… em=…`, sem dado pessoal.
   - **Se o banco antigo ainda abre, completar com ele.** A linha de log sai logo depois do commit: se o processo caiu entre os dois, ela falta. No SQL Editor, banco antigo, role `acordu_migrator` (o `acordu_app` perdeu o acesso no passo 1), trocando só a data, que é a mesma do log:
     ```sql
     SELECT format('Contato anonimizado: empresa=%s cliente=%s contato=%s autor=%s numero=%s em=%s',
                   c.tenant_id, c.id, k.id, coalesce(a.usuario_id::text, 'SEM-TRILHA'), k.numero_anonimizacao,
                   to_char(k.anonimizado_em AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US') || '0+00:00') AS linha
     FROM contatos k
     JOIN clientes c ON c.id = k.cliente_id
     LEFT JOIN LATERAL (
       SELECT usuario_id FROM auditoria
       WHERE tenant_id = c.tenant_id AND acao = 'contato.anonimizacao' AND alvo_id = k.id
       ORDER BY ocorrido_em DESC LIMIT 1) a ON true
     WHERE k.anonimizado_em >= 'AAAA-MM-DDT00:00:00Z'
     ORDER BY k.anonimizado_em;
     ```
     Sai a linha pronta, uma por anonimização. Acrescente todas ao fim do `anonimizacoes.txt`, uma por linha, sem o cabeçalho `linha` e sem aspas: a repetida não faz mal, o comando responde `já estava`. Não monte a data à mão nem a copie de outra consulta: o comando só aceita este formato (`2026-12-30T12:34:56.1234560+00:00`).
     - `autor=SEM-TRILHA`: o registro da trilha não foi achado. O comando recusa a linha (`falhou`) até o autor ser trocado pelo Id de um usuário, e é esse Id que vai para a trilha.
   - Cópia mais antiga que a retenção do log (abaixo) e banco antigo que não abre: as anonimizações do intervalo se perderam. Pare e trate como incidente de dado pessoal.
   - Arquivo vazio, também depois da consulta ao banco antigo: nada a refazer; vá ao passo 6.
5. **Refazer**, com a imagem construída do mesmo commit:
   ```
   docker build --platform linux/amd64 -f docker/api.Dockerfile -t acordu-api .
   read -rs ConnectionStrings__Acordu && export ConnectionStrings__Acordu   # a do banco NOVO, com acordu_app
   read -r Operacao__Operadores && export Operacao__Operadores              # os e-mails reais, separados por vírgula
   docker run --rm -i -e ConnectionStrings__Acordu -e Operacao__Operadores \
     acordu-api refazer-anonimizacoes < anonimizacoes.txt
   ```
   - O `-i` é o que entrega o arquivo ao comando.
   - O aviso `Cannot load library libgssapi_krb5.so.2` é do driver do Postgres numa imagem sem Kerberos, e não atrapalha.
   - A lista é a do secret `API_OPERACAO_OPERADORES`, que o GitHub não deixa ler de volta: sem um e-mail nela, a conta desse operador pode ser apagada se ele também for contato de um cliente. Só se não houver nenhum operador, `--sem-operadores` no fim do comando.
   - Sai uma linha por anonimização, só com identificadores, e o total. `refeita` e `já estava` estão certas; `não existe` é de quem foi cadastrado depois da cópia, e não há o que apagar; `refeita com outro número` só acontece se alguém anonimizou no banco novo antes. Vale também para as empresas só leitura.
   - Código de saída: `0`, tudo certo; `1`, alguma `falhou`; `2`, uso ou configuração errados, sem mudar nada. Com `1`, resolva e rode de novo com o mesmo arquivo: as já feitas não mudam. **Não reabra com `falhou` pendente.**
6. **Reabrir:** pôr as connection strings do banco novo nos secrets `API_CONNECTION_STRING` (a pooled, com `acordu_app`) e `NEON_MIGRATOR` (a direta, com `acordu_migrator`; deploy e backup a usam), fazer o deploy, conferir login e dados de uma empresa, e voltar `BACKUP_ATIVO=true` se mudou. Apagar o `anonimizacoes.txt` e o dump da máquina. O banco antigo fica cortado até ser apagado.

**Retenção do log (F22-67).** O log é a única fonte do passo 4 e precisa durar mais que os 14 dias do backup. Conferido pelo Daniel no console em 30/12/2026: o bucket `_Default` guarda **30 dias**. Onde conferir: console do Google Cloud, projeto `acordu-prod`, Logging → Log Storage (Armazenamento de registros) → bucket `_Default`. Quem mudar esse valor ou criar filtro de exclusão no Log Router não pode descartar os registros `INFO` do Cloud Run: a linha da anonimização é um deles.

---

## Zerar o banco (ADR 0017)

Antes do primeiro cliente, para recomeçar os testes: Actions → **Resetar banco** → Run workflow, na `main`, digitando `APAGAR acordu-prod`. Deixe marcada a opção dos anexos para não sobrar arquivo órfão no R2. O workflow faz o backup antes (`db/reset/` no `acordu-backups`), recria o schema com as permissões da Parte B, aplica as migrations e manda o convite de empresa a cada e-mail de `API_OPERACAO_OPERADORES` sem conta (deploy-ci §8a). Depois:

1. Abrir o e-mail "Seu convite para o Acordu" e se cadastrar pelo link (confirma o e-mail na hora).
2. Ligar o segundo fator em Minha conta e guardar os códigos de recuperação: sem ele, a área de operação não abre.
3. Entrar em `/operacao` com a mesma conta e ativar a empresa (senão ela vence com o teste e é expurgada com a conta).
4. Recriar o que for preciso: a demonstração (`/operacao/demonstracao`) e os convites de quem estava testando.

Voltar atrás: o restore acima, com o dump de `db/reset/`. Requer as variáveis e os secrets do deploy, mais `R2_BACKUP_CHAVE_*`, `API_R2_CHAVE_*`, `R2_ENDPOINT` e `API_JOBS_TOKEN`.

---

## Operador sem o segundo fator (F20, D16; ADR 0021)

Só para o operador que perdeu o aplicativo **e** os códigos de recuperação: sem o código ele não abre a área de operação, que é onde se desliga o segundo fator dos outros. Quem ainda tem um código de recuperação o usa e, em Minha conta, desliga e liga de novo. Outra pessoa que perdeu os dois: a área de operação resolve, sem tocar no banco. Com outro operador na lista, ele também resolve pela área.

1. Console do Neon → SQL Editor, banco `acordu`, role `acordu_migrator`.
2. Trocar `operador@exemplo.com.br` pelo e-mail da conta (três lugares neste bloco e um na conferência do passo 3) e rodar o bloco inteiro de uma vez:
   ```sql
   BEGIN;

   -- A conta (trava a linha primeiro, como o Acordu faz) e o carimbo, que invalida as etapas do código já começadas.
   UPDATE usuarios
      SET security_stamp = upper(replace(gen_random_uuid()::text, '-', '')),
          concurrency_stamp = gen_random_uuid()::text
    WHERE normalized_email = upper('operador@exemplo.com.br');

   DELETE FROM codigos_recuperacao
    WHERE usuario_id = (SELECT id FROM usuarios WHERE normalized_email = upper('operador@exemplo.com.br'));

   DELETE FROM segundos_fatores
    WHERE usuario_id = (SELECT id FROM usuarios WHERE normalized_email = upper('operador@exemplo.com.br'));

   COMMIT;
   ```
   O `UPDATE` precisa dizer 1 linha e o último `DELETE` também. Com 0, o e-mail está errado ou o segundo fator já estava desligado: nada a fazer além de conferir o e-mail.
3. Conferir (`segundo_fator_ligado` falso e `codigos` 0):
   ```sql
   SELECT u.email, u.lockout_end, f.ligado_em IS NOT NULL AS segundo_fator_ligado,
          (SELECT count(*) FROM codigos_recuperacao c WHERE c.usuario_id = u.id) AS codigos
     FROM usuarios u LEFT JOIN segundos_fatores f ON f.usuario_id = u.id
    WHERE u.normalized_email = upper('operador@exemplo.com.br');
   ```
4. Registrar em **#deploy**: a data, quem fez e o motivo, sem o e-mail nem os códigos. O sistema não grava esta ação na trilha nem manda e-mail.
5. O operador entra só com a senha (se `lockout_end` está no futuro, espera até lá), liga o segundo fator de novo em Minha conta e guarda os códigos. Só então a área volta a abrir.

---

## Ordem resumida

```
0.  MFA nas contas + acordu-billing
A1. acordu-prod + APIs + alerta de orçamento
A2. Artifact Registry (acordu, us-east4) + limpeza
A3. Service accounts
A4. WIF (pool github, provider acordu-repo)
B.  Neon: projeto, banco, roles → secrets do GitHub
C1. Domínios → Cloudflare
C2. R2: buckets + tokens → secrets do GitHub
D.  Resend (SPF/DKIM/DMARC) + Email Routing de contato@acordu.app.br + subdomínio entrada (D5, antes do F15d)
C3. Token do Cloudflare
C5. Widget do Turnstile → TURNSTILE_CHAVE_SITE e API_TURNSTILE_SEGREDO
→ Segredos do GitHub: todos os da tabela (gerar API_JWT_CHAVE, API_JOBS_TOKEN e API_TOKEN_ORIGEM), menos BORDA_ATIVA e BACKUP_ATIVO
→ primeiro deploy (cria o serviço Cloud Run, o Worker e o Pages)
C3/C4. Domínios do Pages e do Worker; ORIGEM e TOKEN_ORIGEM (= API_TOKEN_ORIGEM) → BORDA_ATIVA=true
A6. Cloud Scheduler (tick e diário) + alerta de falha
D5. Catch-all de entrada.acordu.app.br → Worker acordu-email-entrada (depois do deploy do F15d) + e-mail real de teste
E.  Discord (três webhooks; a vigia sobe com o deploy)
→ cadastro de teste em acordu.app.br (Turnstile, confirmação do e-mail, convite)
→ BACKUP_ATIVO=true; primeiro backup
→ restore testado
```

---

## Checklist de "pronto"

- [ ] MFA com recuperação em todas as contas.
- [ ] `acordu-prod` na `acordu-billing`; alerta de orçamento ativo.
- [ ] Artifact Registry com política de limpeza.
- [ ] Service accounts com papéis mínimos; nenhuma chave JSON; WIF restrito a `dansantxs/acordu` / `main`.
- [ ] Neon: Postgres 17, `aws-us-east-1`, autoscaling até 1 CU; `acordu_app` sem DDL; strings direta e pooled separadas.
- [ ] R2: buckets privados, lifecycle no de backups, tokens separados por bucket.
- [ ] Cloud Run com `max-instances=2`; `/api/health` respondendo pela borda.
- [ ] Requisição direta à URL `*.run.app` responde 404 (token de origem).
- [ ] Login e refresh funcionando de `acordu.app.br` para `api.acordu.app.br`.
- [ ] `acordu-tick` e `acordu-diario` no Scheduler, com alerta de falha.
- [ ] Resend verificado + DMARC.
- [ ] Email Routing: `contato@acordu.app.br` encaminhando para a caixa verificada (teste de fora recebido); MX, SPF e DKIM no raiz.
- [ ] Entrada por e-mail: subdomínio `entrada.acordu.app.br` no Email Routing (MX e SPF só nele), catch-all → `acordu-email-entrada`, `API_EMAIL_ENTRADA_TOKEN` criado; e-mail de Gmail e de Outlook com `repassada (202); carimbo presente` no log do Worker.
- [ ] Webhooks do Discord: #deploy recebendo deploy e backup; #alertas recebendo a vigia (teste: parar o serviço por 10 min) e os erros; #sugestoes recebendo uma sugestão de teste.
- [ ] Turnstile no cadastro: conta de teste criada; sem o token, cadastro recusado.
- [ ] Backup diário rodando e restore testado.
- [x] Retenção do bucket `_Default` do Cloud Logging conferida: 30 dias em 30/12/2026, maior que os 14 do backup ("Restore em produção").

---

## Estado provisionado

_(preencher conforme executar)_

| Recurso | Valor |
|---|---|
| Conta de faturamento | `acordu-billing` — criada (04/11) |
| Projeto Google | `acordu-prod` — criado, na `acordu-billing`, alerta de orçamento de R$ 10 (04/11) |
| Artifact Registry | `us-east4/acordu` — criado em 04/11, com a política de limpeza |
| WIF | pool `github` / provider `acordu-repo` — criado (04/11); variáveis `GCP_WIF_PROVIDER` e `GCP_PROJECT_ID` no GitHub |
| Neon | projeto `acordu` (PG 17, `aws-us-east-1`) — criado (04/11), roles e secrets `NEON_MIGRATOR`/`API_CONNECTION_STRING`; conferir o autoscaling até 1 CU |
| R2 | `acordu-anexos`, `acordu-backups` — _pendente_ |
| Worker | `acordu-api-borda` — _pendente_ |
| Pages | `acordu-web` — _pendente_ |
| Domínios | `acordu.app.br`, `acordu.com.br` — _registrar_ |
| Resend | domínio verificado? _pendente_ |
| Vigia | `acordu-vigia` — _pendente_ (sobe com o deploy) |
| Entrada por e-mail | `acordu-email-entrada` + subdomínio `entrada` no Email Routing — _pendente_ (Parte D, passo 5) |

> Regra de segurança: IDs numéricos, chaves, senhas e connection strings **não** entram neste documento nem no repositório.

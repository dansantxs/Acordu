# Acordu — Estado

Visão geral curta, atualizada por cada PR (`docs/processo.md` §1). O histórico está no git, nos PRs e no registro dos designs. Atualizado em 02/12/2026 (fornecedor no aceite dos textos legais, em revisão).

## Em revisão

- **Fábrica como plugin** (ADR 0018, #211 passo 4; branch `feat/fabrica-plugin`): agentes e comandos saem de `.claude/` e vêm do plugin `fabrica` (`dansantxs/fabrica-agentica` v1.0.0, preso pela tag no `.claude/settings.json`); o Acordu guarda o `.claude/fabrica.json` e o `docs/processo.md` reduzido. Comandos passam a `/fabrica:*`. Cada máquina instala o plugin uma vez; na nuvem, pela conta.

- **F15i — resposta por e-mail na conversa** (#183, branch `feat/F15i-resposta-por-email`; F15-23, F15-30, F15-31, F15-32, F15-37, F15-40, F15-41, F15-42, F15-43, F15-44, F15-45, F15-56, F15-86): a resposta do contato a um aviso, que chega ao endereço da conversa (`{código}+{token}@…`), deixa de ser só registrada e **entra na conversa** como uma resposta pelo portal: mensagem EXTERNA do contato da solicitação, canal E-mail, com os anexos válidos; AGUARDANDO_CLIENTE volta a EM_ANDAMENTO, RESOLVIDA continua RESOLVIDA com o prazo do fechamento contado da resolução, o responsável e os seguidores são avisados e o próprio contato não. O núcleo da resposta é um só para o portal e o e-mail (`RespostaPeloContato`; o portal não muda de comportamento). O token só vale na empresa do código: adulterado, de outra empresa ou de conversa que não existe mais segue como e-mail novo ou triagem; o "#N" do assunto nunca conta. Só leitura, desligado e resposta automática: nada gravado, como antes. A mesma resposta entregue de novo entra uma vez. Registro `MENSAGEM` com o Id da solicitação; desfecho `Respondida` no log. Até o F15j ficam só no registro (`IGNORADO`): resposta a FECHADA/CANCELADA, a de quem não é o contato da solicitação, a resposta sem texto nem anexo válido e os anexos recusados da resposta; a citação do e-mail anterior ainda fica no texto. Sem migration, sem rota nem DTO novo, sem variável nova; fluxo BPMN com "Responder no portal ou por e-mail".

- **Zerar o banco por workflow** (ADR 0017; #250 na `main`): `resetar-banco.yml` (Actions → Resetar banco, com `APAGAR acordu-prod`) faz o backup em `db/reset/`, recria o schema com as permissões do `acordu_app`, aplica as migrations, esvazia o `acordu-anexos` (opcional) e chama `POST /internal/jobs/convite-operadores`, que manda o convite de empresa aos operadores sem conta. **Primeiro uso:** depois do deploy da `main` com a rota; o passo a passo do depois está no setup-infra ("Zerar o banco"). O `deploy.yml` passa a conferir as variáveis antes das migrations (no deploy de 30/11, a falta de `EMAIL_ENTRADA_DOMINIO` parou o deploy depois de aplicar as migrations). Fechado pelo Daniel em 30/11: variáveis do fornecedor criadas, `CONTATO_NEBRYS` e `API_NEBRYS_OPERADORES` apagadas, conta de faturamento renomeada para `acordu-billing`.

## Marco em andamento

- **F15 — Omnichannel A** (#183; [spec](specs/F15-omnichannel-email/spec.md), [design](specs/F15-omnichannel-email/design.md)): G2 aprovado (PR #234, recomendações de todas as D e das 11 perguntas; ADR 0016 aceito). 15 PRs em série (F15a a F15o). Entregues: F15a (canal de cada mensagem, #235), F15b (endereço de entrada e recebimento por e-mail, #236), F15c (avisos pelo canal de origem, #237; no primeiro deploy, conferir num e-mail real o Reply-To, o `Auto-Submitted` e a marcadora), F15d (rota de entrada por e-mail e Worker `acordu-email-entrada`, #239; provisionamento manual do Daniel: subdomínio de entrada no Email Routing, secret `API_EMAIL_ENTRADA_TOKEN`, regra catch-all → Worker, setup-infra, Parte D, passo 5), F15e (automáticos, laço, filtro e expurgo do registro de entrada, #240), F15f (abertura por e-mail, #241; no primeiro deploy, o fio no Gmail e no Outlook e um redirecionamento real, F15-16, F15-50, F15-27) F15g (anexos da abertura por e-mail e nota do sistema, #242) e F15h (chegada à triagem, #243; no primeiro deploy, um e-mail forjado e um legítimo do mesmo domínio, F15-26). Em revisão: F15i.

## Marco concluído

- **F14 — situação da empresa e cadastro controlado** (#182; [spec](specs/F14-lancamento-controlado/spec.md), [design](specs/F14-lancamento-controlado/design.md)): G2 com o PR #186; ADRs 0014 e 0015 aceitos. 113 cenários em 19 PRs (F14a a F14s), todos com teste; fechado pelo F14s (#220). Primeiro marco conduzido pelo `/marco`.

## Onde o produto está

- Backend do v1 completo; frontend F1–F7 e marcos F8–F13 na `main`; F14 inteiro na `main`.
- **Deploy do F14** em 24/11 (`ae5f5e7`). Em 25/11 o Daniel zerou o banco de produção (schema `public` recriado e migrations aplicadas por um novo deploy) para recomeçar os testes: a migration do F14a pôs as empresas antigas em CANCELADA, e o expurgo apagaria as contas, inclusive a de operação. **Cadastro por convite aberto** (`CADASTRO_MODO=convite`); `TEXTOS_LEGAIS_PUBLICADOS` ausente (desligada). Conferidos pelo Daniel em 25/11: entrada na área de operação, lista de empresas, `/cadastro` mostrando a lista de espera e a entrada chegando à área.
- **Deploy do pacote de melhorias** em 25/11 (`d6cb193`): fix #222 (link do convite sem sessão), #191 (só leitura nos controles), #213 (expurgo dos convites), #224 (convite para e-mail descartável recusado), #225 (marca de demonstração na área), #226 (redefinição de senha não sai para conta fictícia) e #208 ("Falar no WhatsApp"). Sem migration nem variável nova. O passo `expurgo-convites` roda no primeiro diário depois do deploy.
- **Produção no ar** desde o primeiro deploy (12/11). Conferidos pelo Daniel em 12 e 13/11: F8-22, F8-26, F8-32 (fumaça de ponta a ponta), F9-47 (Turnstile no cadastro), F13-31 (avisos do deploy), WIF restrito, tokens do R2 separados, Resend verificado, MFA nas cinco contas, alerta de orçamento (R$ 10/mês, 50/90/100%), token de origem (404 direto, 200 pela borda), CORS só para `acordu.app.br` e `TempoReal__Sse=false`.

## Próximos passos

1. Escolher o próximo marco (`/fabrica:roadmap`, G1). Na área de operação, **ativar a empresa do próprio fornecedor** (está em TESTE até 25/12; se vencer, a conta de operação é expurgada com ela). Fumaça que falta do modo convite: convidar da lista de espera e cadastrar pelo link. Demonstração: criar em `/operacao/demonstracao` e indicar a própria conta. Ligar `TEXTOS_LEGAIS_PUBLICADOS` só depois da #194, num deploy fora do horário de uso (deploy-ci §7).
2. Conferências que faltam da produção:
   - deploy: F8-27 e F8-28 (rollback por migration e por health), F8-29 (jobs do Scheduler), hostname do Turnstile;
   - backup: F8-30 e F13-32 na primeira madrugada com o `BACKUP_ATIVO`; F8-31 (restore) antes do primeiro cliente;
   - monitoramento: F13-02 (Error Reporting), trace do F13a, pilhas do Firefox e do Safari (F13d), vigia e KV (F13h);
   - riscos (deploy-ci §10): `max-instances`, limpeza do Artifact Registry e lifecycle do bucket, `acordu_app` sem DDL e autoscaling do Neon;
   - arquivos órfãos no storage se o processo cair entre o commit do expurgo e a remoção (F14i): limpeza por prefixo `{tenantId}/` como melhoria.
3. Política de privacidade e termos de uso: rascunho na `main` (F14f, #193); marcadores para depois do registro da empresa (#194; o nome do fornecedor nos textos já vem de `NOME_FORNECEDOR`, ADR 0017, mas trocá-lo num texto publicado é versão nova), que também acrescenta a retenção dos convites ("Convites: o e-mail fica até 90 dias depois de usado, revogado ou vencido", #213).

## Para o Daniel confirmar

- F14s: há uma demonstração só; as contas fictícias nascem sem senha (ninguém entra com elas), e a pessoa indicada é Dona com todas as permissões na demonstração (pode mudar e apagar dados, mas nada sai por e-mail; restaurar volta tudo). A restauração mantém as sessões abertas nela e as pessoas indicadas; uma pessoa indicada que se removeu da equipe da demonstração deixa de ser indicada. Duas criações ao mesmo tempo: a segunda falha (transação serializável), sem segunda demonstração. Se preferir outro comportamento em algum desses pontos, é ajuste pequeno.
- F14s, escolha fora do design: a demonstração nasce com o envio liberado (sem isso as telas desabilitam convites com "confirme o e-mail"); o bloqueio olha a marca antes da liberação, então nada sai. Recomendação: manter.
- F14s, escolha fora do design: a criação e a restauração recusam com 422 se houver conta com senha num dos e-mails fictícios (senão essa pessoa entraria como da equipe). Recomendação: manter.
- F14s, fora dos cenários: `DELETE /operacao/demonstracao/indicacoes/{usuarioId}` e a ação "Tirar" na tela, para desfazer uma indicação. Recomendação: manter; alternativa: tirar.

- F14r: "sem dado" para oferecer os exemplos é a regra do expurgo de cadastro, então convidar alguém para a equipe (vínculo de outra pessoa) já tira a oferta. O expurgo do cadastro abandonado continua contando os exemplos como dado (uma empresa só com exemplos não sai em 7 dias; sai pelo expurgo das só leitura). Se preferir, os dois passam a ignorar os exemplos.

- P1-06 e P1-21 com o "então" mudado no P1b (#178).
- Conferências manuais do P1 no primeiro uso de cada comando (hoje `/fabrica:*`, ADR 0018): `/roadmap` (P1-26, P1-27: usado em 12/11 para escolher o F14), `/marco` no F14 (P1-11 a P1-19, P1-23 a P1-25), `/fabrica:deploy` no próximo deploy (P1-28, P1-29; o primeiro não foi pelo comando), `/fabrica:triagem` no primeiro aviso e na primeira sugestão (P1-30 a P1-32). Registrar no design do P1 quando acontecer.
- Desvios registrados nos PRs: F12c sem `BroadcastChannel` (D6), F12e sem a coluna `AvisadoEsquecidoEm` (D5).
- Apagar a branch remota velha `feat/f12f-app-instalavel`.

## Limitações conhecidas do ambiente

- Sessão na nuvem: sem SDK .NET e com nuget.org bloqueado; Infrastructure e Api só compilam na CI. Validar abrindo o PR como rascunho (a CI só roda com PR aberto).
- PR em rascunho não roda E2E nem imagem (deploy-ci §3): a CI completa só roda quando o PR é marcado como pronto, e a sessão na nuvem não consegue marcar (a API REST não converte rascunho). Quem marca é o Daniel.
- Antes do push, `scripts/ci-local.sh` roda o que a CI rodaria (deploy-ci §3.1); na nuvem, sem `dotnet`, o backend fica para a CI.
- Sessão na nuvem: `gh pr create` não funciona (GraphQL bloqueado); usar `gh api repos/dansantxs/acordu/pulls`. O token não aciona workflows nem rerun (403).
- Migrations e capturas do manual são geradas por bot: commitar `.github/migration-request` ou `.github/ajuda-request` na branch; commit do bot não dispara a CI (`git commit --allow-empty`).
- Logs da CI só pelas annotations do check run (`gh api .../check-runs/<id>/annotations`).
- Depois de force push do Claude, atualizar a branch local com `git fetch` + `git reset --hard origin/<branch>`.

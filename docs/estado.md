# Acordu — Estado

Visão geral curta, atualizada por cada PR (`docs/processo.md` §1). O histórico está no git, nos PRs e no registro dos designs. Atualizado em 25/12/2026 (F20h: segundo fator na área de operação; F20 concluído).

## Em revisão

- **Zerar o banco por workflow** (ADR 0017; #250 na `main`): `resetar-banco.yml` (Actions → Resetar banco, com `APAGAR acordu-prod`) faz o backup em `db/reset/`, recria o schema com as permissões do `acordu_app`, aplica as migrations, esvazia o `acordu-anexos` (opcional) e chama `POST /internal/jobs/convite-operadores`, que manda o convite de empresa aos operadores sem conta. **Primeiro uso:** depois do deploy da `main` com a rota; o passo a passo do depois está no setup-infra ("Zerar o banco"). O `deploy.yml` passa a conferir as variáveis antes das migrations (no deploy de 30/11, a falta de `EMAIL_ENTRADA_DOMINIO` parou o deploy depois de aplicar as migrations). Fechado pelo Daniel em 30/11: variáveis do fornecedor criadas, `CONTATO_NEBRYS` e `API_NEBRYS_OPERADORES` apagadas, conta de faturamento renomeada para `acordu-billing`.

## Marco em andamento

Nenhum. Último PR do F20 em revisão: F20h (branch `feat/F20h-operacao-segundo-fator`).

## Marco concluído

- **F20 — segurança da conta: senha, e-mail, sessões e segundo fator** (#317; [spec](specs/F20-seguranca-conta/spec.md), [design](specs/F20-seguranca-conta/design.md)): G1 no chat em 23/12; G2 com o PR #370; ADRs 0020 (sessão no servidor) e 0021 (segundo fator, que emenda o 0014) aceitos. 75 cenários em 8 PRs (F20a a F20h, #371 a #373, #376 e #381 a #383), todos com teste; fechado pelo F20h. **Ainda não está no ar; ordem do deploy:** (1) criar o secret `API_SEGUNDO_FATOR_CHAVE`, com cópia fora do GitHub (setup-infra); (2) publicar a `main` até o F20g (`57ce0b6`) e ligar o segundo fator na conta de cada operador, guardando os códigos; (3) só então publicar com o F20h, que fecha a área de operação a quem não o ligou (deploy-ci §10). Quem perder o aplicativo e os códigos entre (2) e (3) só volta a entrar depois do (3) (decidido no chat em 25/12, "deixa para todos"). Seguimentos: #384 (envio duplicado com Enter em outros formulários), #385 ("Ciente" dos textos não renova o token) e #386 (testes que falham perto da meia-noite).
- **F19 — listagens com ordenação, filtro, colunas e exportação; Panorama e contrato em gráficos** (#185; [spec](specs/F19-primereact/spec.md), [design](specs/F19-primereact/design.md)): G1 no chat em 17/12; G2 com o PR #296. Plano B (React Aria na tabela, Chart.js nos gráficos; ADR 0019) decidido no chat em 17/12. 104 cenários em 14 PRs (F19a a F19n, #297 a #312), todos com teste ou conferência manual registrada; fechado pelo F19n. No ar desde o deploy de 22/12. Conferências à mão (nota do F19n): M1 Firefox e Safari, M2 cores lado a lado, M3 NVDA e VoiceOver, M4 CSV no Excel e no LibreOffice. Seguimentos: abas do portal corrigidas pela #359 e pela #353; issues #295, #300 e #302 corrigidas em PRs próprios (#314, #315 e #333).
- **F18 — recorrência aplicada a todos os clientes com uma etiqueta** (#210; [spec](specs/F18-recorrencia-etiqueta/spec.md), [design](specs/F18-recorrencia-etiqueta/design.md)): G1 no chat em 12/12; G2 com o PR #285. 75 cenários em 9 PRs (F18a a F18i, #286 a #294), todos com teste; fechado pelo F18i. Conferências à mão: aplicar a migration do F18a num banco com dados; a agenda e o Panorama com uma por etiqueta (F18g); criar uma por etiqueta pela tela, com e sem `cliente.ver`, e editar (F18h); rodar o tick e ver o histórico no detalhe e o extrato no portal de um cliente (F18i). Se o primeiro tick em produção com recorrência por etiqueta passar de uns 30 s no log do Cloud Run, medir de novo contra o Neon (F18c).
- **F17 — entrega formal de documento com confirmação de leitura** (#207; [spec](specs/F17-entrega-formal/spec.md), [design](specs/F17-entrega-formal/design.md)): G1 no chat em 09/12; G2 com o PR #274. 53 cenários em 8 PRs (F17a a F17h, #275 a #281 e #282), todos com teste; fechado pelo F17h. Conferências à mão: o download de uma entrega pela conta e pelo link com a CSP de produção (F17d), marcar, desmarcar, "Leituras" e o filtro no navegador (F17g), a frase do portal com e sem nome do portal (F17h) e a captura do bot.
- **F16 — relatório de horas por pessoa, cliente e contrato** (#209; [spec](specs/F16-relatorio-horas/spec.md), [design](specs/F16-relatorio-horas/design.md)): G1 no chat em 07/12; G2 com o PR #266. 59 cenários em 6 PRs (F16a a F16f, #267 a #271 e #273), todos com teste; fechado pelo F16f. Conferências à mão: o CSV no Excel em português e no LibreOffice (F16-47, F16-48), o download nos navegadores com a CSP de produção e, quando quiser repetir, a medição de desempenho (`ACORDU_DESEMPENHO=1`; p95 de 35 a 286 ms em 200 mil apontamentos em 08/12).
- **F15 — Omnichannel A** (#183; [spec](specs/F15-omnichannel-email/spec.md), [design](specs/F15-omnichannel-email/design.md)): G2 com o PR #234; ADR 0016 aceito. 97 cenários em 15 PRs (F15a a F15o, #235 a #265), todos com teste; fechado pelo F15o. Conferências do primeiro deploy: provisionamento do Email Routing e do Worker (setup-infra, Parte D, passo 5), Reply-To, `Auto-Submitted` e marcadora num e-mail real (F15c), o fio no Gmail e no Outlook e um redirecionamento real (F15f), um e-mail forjado e um legítimo do mesmo domínio (F15h), uma conversão com anexo no R2 (F15l) e os limites (`EmailEntrada__*`, F15n).
- **F14 — situação da empresa e cadastro controlado** (#182; [spec](specs/F14-lancamento-controlado/spec.md), [design](specs/F14-lancamento-controlado/design.md)): G2 com o PR #186; ADRs 0014 e 0015 aceitos. 113 cenários em 19 PRs (F14a a F14s), todos com teste; fechado pelo F14s (#220). Primeiro marco conduzido pelo `/marco`.

## Onde o produto está

- Backend do v1 completo; frontend F1–F7 e marcos F8–F13 na `main`; F14 a F20 inteiros na `main`.
- **Deploy do F14** em 24/11 (`ae5f5e7`). Em 25/11 o Daniel zerou o banco de produção (schema `public` recriado e migrations aplicadas por um novo deploy) para recomeçar os testes: a migration do F14a pôs as empresas antigas em CANCELADA, e o expurgo apagaria as contas, inclusive a de operação. **Cadastro por convite aberto** (`CADASTRO_MODO=convite`); `TEXTOS_LEGAIS_PUBLICADOS` ausente (desligada). Conferidos pelo Daniel em 25/11: entrada na área de operação, lista de empresas, `/cadastro` mostrando a lista de espera e a entrada chegando à área.
- **Deploy do pacote de melhorias** em 25/11 (`d6cb193`): fix #222 (link do convite sem sessão), #191 (só leitura nos controles), #213 (expurgo dos convites), #224 (convite para e-mail descartável recusado), #225 (marca de demonstração na área), #226 (redefinição de senha não sai para conta fictícia) e #208 ("Falar no WhatsApp"). Sem migration nem variável nova. O passo `expurgo-convites` roda no primeiro diário depois do deploy.
- **Produção no ar** desde o primeiro deploy (12/11). Conferidos pelo Daniel em 12 e 13/11: F8-22, F8-26, F8-32 (fumaça de ponta a ponta), F9-47 (Turnstile no cadastro), F13-31 (avisos do deploy), WIF restrito, tokens do R2 separados, Resend verificado, MFA nas cinco contas, alerta de orçamento (R$ 10/mês, 50/90/100%), token de origem (404 direto, 200 pela borda), CORS só para `acordu.app.br` e `TempoReal__Sse=false`.

## Próximos passos

1. Conferências do F15 ao F19 em "Marco concluído" (F15 a F17 foram ao ar no deploy de 12/12, `ae383cb`; F18 e F19 no de 22/12, `d191d41`, pelo `/fabrica:deploy`, com a migration `RecorrenciaPorEtiqueta`). As do F19 ficam no roteiro da nota do F19n: M1 Firefox e Safari, M2 cores lado a lado, M3 NVDA e VoiceOver, M4 CSV no Excel e no LibreOffice. A empresa do próprio fornecedor já está ATIVA (ativada por você na área de operação em 23/12). Fumaça que falta do modo convite: convidar da lista de espera e cadastrar pelo link. Demonstração: criar em `/operacao/demonstracao` e indicar a própria conta. Ligar `TEXTOS_LEGAIS_PUBLICADOS` só depois da #194, num deploy fora do horário de uso (deploy-ci §7).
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

- Sessão na nuvem: o SDK .NET não vem instalado, mas em 24/12 entrou por `apt-get install dotnet-sdk-10.0`, com nuget.org liberado e o `dockerd` iniciado à mão: build, unidade, arquitetura, funcionais e integração rodam ali (menos os do s3mock e do mailpit, se o Docker Hub recusar as imagens). Sem isso, Infrastructure e Api só compilam na CI, com o PR aberto como rascunho.
- PR em rascunho não roda E2E nem imagem (deploy-ci §3): a CI completa só roda quando o PR é marcado como pronto, e a sessão na nuvem não consegue marcar (a API REST não converte rascunho). Quem marca é o Daniel.
- Antes do push, `scripts/ci-local.sh` roda o que a CI rodaria (deploy-ci §3.1); na nuvem, sem o `dotnet` instalado, o backend fica para a CI.
- Sessão na nuvem: `gh pr create` não funciona (GraphQL bloqueado); usar `gh api repos/dansantxs/acordu/pulls`. O token não aciona workflows nem rerun (403).
- Migrations e capturas do manual são geradas por bot: commitar `.github/migration-request` ou `.github/ajuda-request` na branch; commit do bot não dispara a CI (`git commit --allow-empty`).
- Logs da CI só pelas annotations do check run (`gh api .../check-runs/<id>/annotations`).
- Depois de force push do Claude, atualizar a branch local com `git fetch` + `git reset --hard origin/<branch>`.

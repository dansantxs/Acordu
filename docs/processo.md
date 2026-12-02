# Acordu — Processo de desenvolvimento (fábrica agêntica semi-autônoma)

O Acordu é construído pela fábrica agêntica do plugin **`fabrica`** (repositório `dansantxs/fabrica-agentica`, versão presa no `.claude/settings.json`; ADR 0013 e ADR 0018). O **processo genérico** está na skill `fabrica:processo` do plugin: papéis (§2), etapas (§3), portões (§4), contrato entre orquestrador e subagente (§5), devoluções, limites e estado (§6) e garantias (§8). A numeração é a mesma deste documento, então "processo §5" vale nos dois.

Este documento guarda só o que é do Acordu. A configuração que os agentes e comandos leem está em **`.claude/fabrica.json`** (caminhos, quem decide, testes, casos obrigatórios, regras de revisão, deploy e produção).

Um **orquestrador** (`/fabrica:marco`) conduz o trabalho e aciona **subagentes** (`fabrica:analista`, `fabrica:arquiteto`, `fabrica:desenvolvedor`, `fabrica:testador`, `fabrica:revisor-spec`), um por papel e um de cada vez. O Daniel decide nos **portões**. Entre um portão e outro, o orquestrador segue sem perguntar.

> `/fabrica:spec`, `/fabrica:design`, `/fabrica:plano`, `/fabrica:tarefas` e `/fabrica:pr` continuam valendo para rodar uma etapa à mão, fora do orquestrador. `/fabrica:roadmap` é a etapa 1, `/fabrica:deploy` a 6 e `/fabrica:triagem` a 7.

**Instalar o plugin** (uma vez por máquina): `claude plugin install fabrica@fabrica-agentica --scope project` na raiz do repositório. Nas sessões na nuvem, o marketplace do repositório não é carregado: adicione o plugin à conta em claude.ai/customize/plugins. Atualizar a fábrica é mudar a tag (`ref`) do marketplace no `.claude/settings.json`, num PR.

## 1. Onde fica cada coisa

Cada informação tem um lugar só. Na dúvida, siga esta tabela.

| O quê | Onde | Muda quando |
|---|---|---|
| Ideia, bug, sugestão, erro de produção | GitHub Issues, com rótulo (§7) | chega algo novo (etapas 1 e 7) |
| Requisito do produto (vale para sempre) | `docs/ers/ERS-acordu-v1.md` | uma spec cria ou muda um RF/RNF |
| **O quê** um marco entrega: objetivo, cenários, fora de escopo | `docs/specs/<marco>/spec.md` | etapa 2; viva até o fim do marco |
| **Como** o marco é feito: decisões D, impacto nos documentos, divisão em PRs, registro | `docs/specs/<marco>/design.md` | etapa 3; o registro cresce a cada PR |
| Onde o trabalho do marco parou (máquina) | `docs/specs/<marco>/estado.json` | só o orquestrador escreve, a cada passo |
| Anotações de trabalho dos agentes | `docs/specs/<marco>/notas/` | durante o marco; nunca na raiz |
| Decisão de arquitetura que vale **além** do marco | `docs/adr/NNNN-*.md` | o design promove uma D a ADR |
| Regra de código que vale para todo o repositório | `docs/convencoes-codigo-acordu.md` | um PR cria a regra |
| Formato de commit e de PR | `docs/convencoes-commit-acordu.md`, `docs/convencoes-pr-acordu.md` | raramente |
| Interface da API | contrato + `openapi/*.json` | a API muda |
| Fluxo do sistema em BPMN (quem faz o quê, da entrada da empresa ao fechamento da solicitação) | `docs/fluxo-acordu.bpmn` e o `.svg` do README, gerados por `scripts/gerar-fluxo-bpmn.py` (a CI confere a sincronia) | um PR muda um passo, um papel ou um status do fluxo |
| Retrato do produto para quem chega: Status e Roadmap | `README.md` | um marco começa (PR de spec e design) ou termina (último PR da divisão) |
| Visão geral: em revisão, marco atual, próximos passos | `docs/estado.md` | a cada PR |
| Como a fábrica trabalha no Acordu | `.claude/fabrica.json` e este documento; o genérico no plugin | o processo muda (num PR, com o teste `conferir-fabrica`) |
| Histórico do que já foi feito | git, PRs e o registro dos designs | sozinho |

Regra de promoção: uma decisão D que só faz sentido dentro do marco fica no `design.md`. Se outro marco vai ter de segui-la, ela vira ADR ou convenção no mesmo PR, e o design só aponta para ela.

Templates do Acordu em `docs/specs/_template/` (o `fabrica.json` aponta para eles). Specs dos marcos F8 a F13 continuam num arquivo só (`spec.md` com tudo, `marcosLegados`): o formato em dois arquivos vale a partir do P1.

## 2. Papéis

Na skill. No Acordu, o decisor é o Daniel; testador e revisor usam o Sonnet, e os demais o modelo da sessão (use o Opus na sessão do `/fabrica:marco`).

## 3. Etapas

Na skill (§3 e §3.1 a §3.5). A verificação de cada etapa é o `conferir-specs` do plugin; a CI roda a cópia do Acordu (`scripts/conferir-specs.mjs`, com os marcos legados), que não depende do plugin. Os comandos de teste e build estão em `testes` do `.claude/fabrica.json` (os mesmos do `CLAUDE.md`).

### 3.6 Implantação
`/fabrica:deploy` confere o `CI ok` da `main`, mostra o que entra desde o último deploy (migrations em `src/Acordu.Infrastructure/**/Migrations/`, variáveis novas do `deploy.yml`) e, só com o "pode" do Daniel, dispara o `deploy.yml`, acompanha e roda as conferências pendentes das specs (verificações marcadas "no primeiro deploy"). Falha: o workflow já faz rollback; o comando relata e abre issue `bug`. Detalhes do deploy em `docs/deploy-ci-acordu-v1.md`.

### 3.7 Manutenção
`/fabrica:triagem` recebe um aviso colado do Discord (#alertas, #sugestoes), um id do Error Reporting (`gcloud beta error-reporting events list --service=acordu-api`, quando logado) ou um relato, e:
- procura issue igual antes de criar outra (repetição vira comentário);
- bug: issue `bug` com o cenário de regressão (dado / quando / então); o PR de correção cita `Closes #N`, cobre o cenário com teste e não precisa de spec;
- sugestão ou melhoria pequena: issue `sugestao` ou `melhoria`, sem dado pessoal;
- algo do tamanho de um marco: issue `marco`, que vai para o G1.

## 4. Portões

Na skill. O Daniel decide G1 a G4.

## 5. Contrato entre orquestrador e subagente

Na skill.

## 6. Devoluções, limites e estado

Na skill. Modelo do `estado.json` em `docs/specs/_template/estado.json`.

## 7. Backlog (GitHub Issues)

Rótulos (`bash scripts/rotulos.sh` cria ou atualiza):

| Rótulo | Uso |
|---|---|
| `marco` | trabalho que pede spec; entra no G1 |
| `bug` | comportamento errado; leva cenário de regressão |
| `melhoria` | mudança pequena sem spec (um PR) |
| `sugestao` | veio de #sugestoes ou de quem usa |
| `producao` | veio de #alertas ou do Error Reporting |
| `triagem` | ainda não classificado |

Issue de marco fechada pelo último PR do marco. Issue de bug fechada pelo PR da correção.

## 8. Garantias pela ferramenta, não só pelo prompt

O genérico está na skill: `tools:` de cada agente e o hook do plugin, que nega para todos merge de PR, push forçado, push na `main`, `git reset --hard`, `git rebase` e apagar branch, e dentro de um subagente também commit, push, troca de branch e o `gh`.

No Acordu, o **`.claude/settings.json`** repete as negações como segunda camada (plugin não declara permissões): merge de PR (`gh pr merge` e a rota da API), `git push --force`/`-f`/`--force-with-lease`, push na `main`, `git reset --hard`, `git rebase`, apagar branch (`git branch -D`, `push --delete`). Pedem confirmação (`ask`): disparar o `deploy.yml` e o `backup.yml`. O `scripts/conferir-fabrica.test.mjs` confere essas regras (inclusive que nenhuma mistura `*` no meio com o sufixo `:*`, que o Claude Code lê como prefixo literal), o plugin preso numa tag e o `.claude/fabrica.json`.

## 9. Rastreabilidade

Issue → RF/RNF (ERS) → cenário (`spec.md`) → decisão (`design.md` / ADR) → PR (descrição cita cenários e issue) → teste (coluna Teste) → deploy (registro do design e aviso no #deploy).

Cenário conta como feito quando um teste automatizado verifica o "então" ou, se a verificação é manual, quando a coluna Teste diz como e quando foi conferido.

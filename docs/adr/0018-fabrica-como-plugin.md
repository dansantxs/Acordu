# ADR 0018 — A fábrica agêntica como plugin do Claude Code

- **Status:** Aceito (pedido do Daniel em 02/12/2026, issue #211)
- **Data:** 02/12/2026
- **Contexto do projeto:** Acordu (fábrica do ADR 0013)
- **Emenda:** ADR 0013, itens 1 e 4 (onde ficam os agentes e comandos e a fonte do procedimento). O resto do 0013 continua valendo.

## Contexto

Os agentes (`.claude/agents/`), os comandos (`.claude/commands/`) e o procedimento (`docs/processo.md`) da fábrica estavam dentro do Acordu. Quase todo o texto é genérico: estados do `estado.json`, portões, contrato de handoff e status, devoluções, foto antes e depois. Só os caminhos e alguns detalhes são do Acordu. Para usar a mesma fábrica em outro projeto, seria preciso copiar tudo e manter as cópias em sincronia.

## Decisão

1. **A parte genérica vira o plugin `fabrica`**, no repositório `dansantxs/fabrica-agentica` (marketplace com um plugin): a skill `processo` (papéis, etapas, portões, contrato, devoluções, estado, garantias, com a mesma numeração do `docs/processo.md`), os comandos `/fabrica:*`, os agentes `fabrica:*`, os templates, o `conferir-specs` e um **hook de garantias** (`guard.mjs`, antes de cada `Bash` e `PowerShell`).
2. **O Acordu consome o plugin preso numa tag de versão:** `extraKnownMarketplaces` com a `ref` da tag (`v1.0.0`) e `enabledPlugins` no `.claude/settings.json`. Atualizar a fábrica é um PR que muda a tag. Prender por `sha` foi a primeira ideia, mas o `claude plugin install` reescreve o `settings.json` e tira o `sha`; a tag sobrevive e o `plugin.json` dela traz a mesma versão.
3. **O que é do Acordu fica no Acordu:** `.claude/fabrica.json` (caminhos, decisor, testes, casos obrigatórios, regras de revisão, deploy, produção), o `docs/processo.md` reduzido (onde fica cada coisa, implantação, manutenção, rótulos, permissões locais), os templates em `docs/specs/_template/`, o `CLAUDE.md` e os scripts da CI.
4. **Duas camadas de garantia:** o hook do plugin nega para todos merge de PR, push forçado, push na `main`, `reset --hard`, `rebase` e apagar branch, e dentro de um subagente também commit, push, troca de branch e o `gh` (o hook recebe `agent_type`; antes isso só a foto do §5 pegava). O `.claude/settings.json` repete as negações como segunda camada, porque plugin não declara permissões, e mantém os `ask` do deploy e do backup.
5. **A CI do Acordu não depende do plugin:** continua com a própria cópia do `scripts/conferir-specs.mjs` (com os marcos legados F8–F13) e com o `scripts/rotulos.sh`. O `conferir-fabrica.test.mjs` passa a conferir o plugin preso numa tag, a ausência dos agentes e comandos locais e os caminhos do `.claude/fabrica.json`.

## Consequências

- Cada máquina instala o plugin uma vez (`claude plugin install fabrica@fabrica-agentica --scope project`). Sessões na nuvem não carregam o marketplace declarado no repositório: o plugin é adicionado à conta em claude.ai/customize/plugins.
- Os comandos ganham o prefixo: `/marco` vira `/fabrica:marco`, e assim por diante.
- Mudar a fábrica exige dois PRs (no plugin, com nova versão e tag; depois a tag no Acordu). Tag não se move: versão nova é tag nova. Em troca, outro projeto recebe a mesma fábrica só com o próprio `fabrica.json`.
- O `conferir-specs` existe em dois lugares (plugin e CI do Acordu), com a mesma regra.
- Conferido com o Claude Code 2.1.334: os agentes são acionados como `fabrica:<papel>`, o `agent_type` chega ao hook com o prefixo, e o hook nega push forçado na sessão e `gh` e `git switch` dentro do subagente.

## Alternativas consideradas

- **Manter a fábrica dentro do Acordu:** sem instalação e sem dois PRs, mas cada projeto novo teria uma cópia.
- **Copiar para cada projeto com um instalador** (como o kit da faculdade): sem dependência externa, mas as melhorias não chegam às cópias.
- **Global no `~/.claude`:** não fica versionado com o projeto nem chega às sessões na nuvem.

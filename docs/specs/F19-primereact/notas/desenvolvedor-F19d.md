# F19d — notas do desenvolvedor (etapa 4, 18/12/2026)

A frase da trilha nasce na API (design D5, opção (a)): `FraseAuditoria` na Application, `frase` no `RegistroAuditoriaDto`, a tela da auditoria mostra `r.frase` e o `fraseAuditoria` do SPA saiu. Sem cenário: refatoração do D5, provada pela *fixture* de paridade.

## Paridade provada antes da troca

Na ordem do handoff:

1. `tests/fixtures/frases-auditoria.json` escrita à mão a partir do `fraseAuditoria` do SPA: 55 casos, ao menos um por ação da trilha do tenant (as 34 de `AcoesAuditoria` fora `login.falha` e as `operacao.*`, que não chegam ao `GET /auditoria`), com variações (com e sem campo opcional, cada tipo de contrato, os motivos da triagem, ação desconhecida) e nomes de quem está na equipe (`nomes`) e de quem saiu (Id fora de `nomes`), mais o alvo nulo ("ninguém").
2. Teste do Vitest (`src/features/auditoria/frases.test.ts`, temporário) conferindo cada caso contra o `fraseAuditoria` de então: **55 de 55 passaram** (`pnpm vitest run src/features/auditoria/`, 18/12, antes de qualquer mudança na tela). Para o Vitest ler a fixture fora de `apps/web`, o `server.fs.allow` do `vite.config.ts` ganhou a pasta durante a prova.
3. `FraseAuditoria` e `FraseAuditoriaTests` (xUnit) contra a mesma fixture: 55 de 55.
4. Só então a tela trocou para `r.frase`, o `fraseAuditoria` (e os auxiliares dele) saiu de `features/auditoria/acoes.ts`, e o teste temporário do Vitest e o `fs.allow` saíram junto (nada mais no SPA lê a fixture). Os testes de frase que estavam no `acoes.test.ts` e no `auditoria.test.tsx` viraram casos da fixture (todos já estavam lá ou entraram antes da prova: descarte com `DESCONHECIDO`, capacidade de 40h para 30h); o `acoes.test.ts` ficou com os rótulos do filtro, e o teste da tela passa a dar a `frase` no registro e conferir que ela aparece.

## Premissas (decisões técnicas sem portão)

1. **Nomes só de quem está na equipe deste tenant.** O SPA usava o `GET /equipe` (vínculos sem cliente do tenant). A consulta da auditoria faz o mesmo numa segunda leitura, só dos Ids citados na página (`FraseAuditoria.PessoasCitadas`: o alvo de `equipe.papel.troca`, `equipe.capacidade` e `equipe.remocao` e o `para` de `solicitacao.responsavel`), e só quando a página cita alguém. Pelo filtro global do tenant, quem saiu desta empresa e continua em outra vira "pessoa que saiu da equipe" (teste funcional `Frase_PessoaQueSaiuDoTenant_SemONomeDeOutroTenant`).
2. **`FraseAuditoria` pura, sem `IPessoasDaEquipe`.** Recebe os nomes de quem chama: o mesmo método serve à lista e ao CSV do F19f, que lê as linhas numa consulta só e monta as frases depois.
3. **Rótulos dentro da `FraseAuditoria`.** Status, tipo de contrato e motivo da triagem estão como dicionários privados, com as chaves do JSON (`EM_ANDAMENTO`…), iguais aos do SPA. O F19e cria `Common/Csv/Rotulos` (convenções §3); se os rótulos do CSV forem os mesmos, a `FraseAuditoria` pode passar a usá-los lá, sem mudar frase (a fixture confere).
4. **Semântica do JS reproduzida onde dá frase diferente:** campo ausente é `undefined` (`Campo` devolve nulo); "verdadeiro" como no JS (texto não vazio, número diferente de zero, `true`, objeto ou lista); `texto` só de string; `numero` de número ou de texto numérico, e zero no resto. Fora do que a API grava: número não inteiro em duração sai como "1.5min" (o SPA lançava erro e a tela quebrava); sem caso na fixture.
5. **`frase` depois de `acao` no DTO** e obrigatória no OpenAPI (`string`, nunca nula): ação sem frase própria sai com o código, como o `rotuloAcao` fazia (todas as ações que o filtro conhece têm frase).
6. **Teste de cobertura da fixture.** `Fixture_AcoesDaTrilhaDoTenant_TodasTemCaso` lê as constantes de `AcoesAuditoria` e falha se uma ação do tenant não tiver caso: cumpre "ação auditada nova ganha o caso na fixture no mesmo PR" (convenções §3).
7. **Contrato §11a** ganhou o `frase` no exemplo e um parágrafo com a regra dos nomes; OpenAPI e `interno.d.ts` regerados. O read side não mudou de forma: a lista continua numa leitura paginada, mais a leitura dos nomes citados na página.

## Medida da auditoria de novo (read side §9: mudou a consulta de uma das listas)

`ACORDU_DESEMPENHO=1 dotnet test tests/Acordu.Infrastructure.IntegrationTests --filter "FullyQualifiedName~DesempenhoOrdemListagensTests"`, 18/12/2026, a mesma máquina do F19c: auditoria padrão 22 / 15 ms (sem / com filtro), `ocorridoEm` 23 / 14, `-ocorridoEm` 21 / 16; as outras listas não mudaram de consulta. A semeadura da medição não grava ações que citam pessoas (`solicitacao.edicao`, `solicitacao.status`, `cliente.edicao`, `contrato.edicao`, `login.sucesso`), então a leitura dos nomes não roda nela; quando roda, é uma consulta por página, com no máximo 50 Ids, pela chave dos vínculos.

## `ci-local.sh --rapido`

Sai 1 só pela conferência dos tipos do OpenAPI (`git diff --quiet -- src/shared/api`): o `interno.d.ts` regerado (o `frase`) ainda não está commitado, e o passo para a Web ali. Backend e Specs ok; os passos da Web rodados à parte (`pnpm test`, `lint`, `format:check`, `build`, `csp:conferir`, `tamanho:conferir`) saem 0. Depois do commit do orquestrador, o mesmo comando deve sair 0.

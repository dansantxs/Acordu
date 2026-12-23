# Notas do desenvolvedor — F20a (sessões no servidor)

Cenários: F20-26, F20-27, F20-28, F20-30, F20-31, F20-34 e F20-71. Nasce também o teste parametrizado das rotas da conta (`RotasDaContaTests`; F20-35 a F20-38, que contam no F20e). Sem tela (é o F20b).

## O que entrou

- **Sessão da conta** (`Infrastructure/Seguranca/SessaoConta`, tabela global `sessoes_conta`, sem `TenantId` nem filtro): usuário, tenant atual, navegador, sistema, abertura, último uso, validade (a do refresh vigente) e fim com o motivo (`MotivosFimSessao`, Application). `refresh_tokens.sessao_id` com FK em cascata: apagar a sessão leva os refresh dela.
- **Abertura e continuação** (`ServicoAutenticacao`): login, cadastro e aceites de convite abrem; renovar e trocar de empresa continuam (último uso, navegador, validade e, na troca, o tenant). O access token leva `sid`.
- **Conferência por requisição** (`Api/Seguranca/SessaoDaConta`, depois da barreira da operação e antes do contexto): `EXISTS` pela chave, com `usuario_id`, `tenant_atual_id`, fim nulo e validade futura; falhou → `401 nao-autenticado` "Sua sessão foi encerrada. Entre novamente.".
- **Fins**: sair, encerrar uma, encerrar as outras, reuso do refresh, redefinição de senha (todas), remoção da equipe e acesso ao portal revogado (as do tenant, por `IVinculos.RevogarSessoesAsync`), retirada da demonstração, sem vínculo na renovação. Todos por `FimDeSessoes` (encerra e revoga os refresh ativos da sessão, na mesma transação do chamador).
- **Rotas** `/auth/conta/sessoes` (GET, POST `{id}/encerramento`, POST `encerramento`), política `Usuario` sem permissão de papel; trilha `conta.sessao.encerramento` (alvo `sessao`) e `conta.sessao.encerramento-outras` (`quantas`), com as frases no `FraseAuditoria` e os casos em `tests/fixtures/frases-auditoria.json`.
- **Expurgo** (`ExpurgoSessoes`): passo `expurgo-sessoes` do diário, depois de `expurgo-notificacoes`, e a rota avulsa `/internal/jobs/expurgo-sessoes`.
- **Migration `SessoesDaConta`** (aditiva): cria a tabela, a coluna anulável e, por `ScriptsDeDados.SessoesDosRefreshAtivos`, uma sessão para cada refresh ativo sem sessão (idempotente).
- **Analisador próprio** (`NavegadorDaSessao`, D3): Edge, Opera, Samsung Internet, Firefox, Chrome, Safari (nessa ordem, porque os UAs se sobrepõem) e iPadOS, iOS, Android, Windows, macOS, ChromeOS, Linux; só os primeiros 512 caracteres; o texto do cabeçalho nunca é gravado.
- **Política de privacidade versão 2** (F20-34): dados da sessão e prazo, segundo fator e troca de e-mail (design §1.2). Constante da API, `versoes.ts`, OpenAPI e tipos do SPA atualizados. **O texto precisa da revisão do Daniel antes do merge (RNF-PRIV-03).**

## Premissas

1. **Id da sessão migrada = id do refresh.** A migration cria a sessão com o mesmo id do refresh ativo, navegador "Navegador desconhecido", sistema vazio, abertura e último uso na criação do refresh. Assim o `UPDATE` que liga o refresh à sessão é por igualdade de id e o script pode rodar de novo sem duplicar (teste em `MigrationsTests`). Os access tokens emitidos antes do deploy não têm `sid` e recebem `401` na primeira requisição; a SPA renova sozinha (o refresh migrado continua a sessão).
2. **A conferência pula** rotas `[AllowAnonymous]`, a sessão de link (`LINK_SOLICITACAO`) e a de operação (`OPERACAO`), que não são sessões da conta, e o token sem `sub` ou `tenant_id`. Rota pública com um `Bearer` vencido junto continua respondendo (teste).
3. **A conferência inclui o tenant** (D2): depois da troca de empresa, o access token da empresa anterior recebe `401`. Isso fecha a janela de 60 min de quem foi removido de uma empresa onde a sessão já não estava, mas muda o comportamento de quem guarda dois tokens: testes funcionais antigos que trocavam a empresa da sessão do Dono e seguiam usando o token anterior (`SomenteLeituraTests`, `RecebimentoEmailTests`, `DemonstracaoTests`, `JobDiarioTests`) passaram a abrir outra sessão (`Equipe.OutraSessaoDoDonoAsync`) ou a voltar de empresa antes de ler. A SPA usa sempre o token da última troca, então nada muda para quem usa.
4. **Reuso do refresh** encerra a sessão do token reapresentado e todas as do usuário no tenant dele (o que o ADR 0007 já revogava), com o motivo `reuso`.
5. **Sessão em tenant sem vínculo na renovação**: encerrada com o motivo `sem-vinculo` (antes o refresh só falhava).
6. **"Encerrar as outras" registra na trilha mesmo com zero** (frase "encerrou as outras sessões da própria conta (não havia nenhuma aberta)"): a pessoa agiu, e o registro diz que não havia o que encerrar. As frases distinguem 0, 1 e n.
7. **Trilha sem o navegador nem o IP da sessão encerrada** (só o alvo `sessao` com o id): o IP de quem agiu já vai na linha, como em toda ação.
8. **Expurgo**: apaga a sessão encerrada há mais de 30 dias ou vencida (sem fim) há mais de 30 dias, com os refresh dela (cascata), e depois os refresh soltos consumidos, revogados ou vencidos há mais de 30 dias (inclusive os de antes do F20a, que ficavam para sempre). O diário conta as sessões em `sessoesRemovidas` e os refresh soltos em `refreshTokensRemovidos`; o resumo do Discord leva só "sessões". Uma transação, global (não é por empresa).
9. **Expurgo da empresa** (`ApagadorDeEmpresa`): a conta apagada leva as sessões dela; depois, as sessões de outras contas cujo tenant atual é a empresa apagada saem também (o refresh delas já saía; F14-32 mantido).
10. **Sem limite de requisições novo** nas rotas da conta: o limite próprio das ações da conta (D15) é do F20c.
11. **Lista**: a empresa da sessão no portal é o `nome_portal` da empresa (ou o nome); a sessão num tenant em que a conta já não tem vínculo não aparece (o fim já a encerrou). Ordem pelo último uso, depois o Id.
12. **Encerrar a sessão atual** → `422 transicao-invalida` "Para sair desta sessão, use Sair no menu." (D4; a tela do F20b não oferece o botão nela). Sessão de outra conta, inexistente ou já terminada → `404`, sem distinguir.
13. **Web além do texto legal**: o filtro da auditoria (`features/auditoria/acoes.ts`) ganhou os rótulos das duas ações novas e do alvo `sessao`, para quem tem `auditoria.ver` conseguir filtrar por elas (o filtro só lista ações com rótulo). É só rótulo, sem tela nova. `aceite.test.tsx` passou a esperar a versão 2 da privacidade.
14. **Sessão SSE aberta**: a conexão já aberta não é cortada no meio (a conferência é por requisição); a reconexão recebe o `401`. Registrado na segurança §5.1.

## Medida da latência da conferência (design, risco da conferência por requisição)

Medida em 23/12/2026 num teste funcional temporário (apagado depois), na nuvem (4 vCPU, Postgres 17 em Testcontainers, a API em memória pelo `TestServer`, log do EF ligado como nos testes), uma empresa com 20 clientes, 300 requisições depois de 30 de aquecimento por rota, com a conferência ligada:

| O quê | p50 | p95 |
|---|---|---|
| `GET /auth/eu` (requisição inteira) | 11,6 ms | 13,6 ms |
| `GET /solicitacoes` (requisição inteira) | 8,7 ms | 11,5 ms |
| `GET /clientes` (requisição inteira) | 5,2 ms | 6,3 ms |
| `ISessoesDaConta.ConferirAsync` sozinha (1.000 chamadas, cada uma num escopo novo, como na requisição) | 1,3 ms | 1,7 ms |

O custo da conferência é a última linha: cerca de 1,3 ms (p95 1,7 ms) por requisição, bem abaixo dos 10 ms do critério do risco; não pede decisão do Daniel. Em produção o Neon fica noutra máquina (ida e volta maior que a do contêiner local), então o número real deve ser alguns milissegundos maior, e a consulta é pela chave primária (sem *seq scan*). Sem cache, como manda o D2.

## Rodada 1 (devolução do revisor)

1. **Corrida na troca de empresa** (só no SPA; D2 mantido: o servidor segue recusando o token anterior). `trocarEmpresa` passa por `trocarSessao` (`shared/sessao/sessao.ts`): renova antes, fora do lock, se o token está vencendo, e faz a troca sob o Web Lock `acordu-refresh`. O `renovar` espera a troca em andamento na aba (vale também sem Web Locks) e, ao entrar no lock, usa o token que mudou (agora compara o `accessToken`, não a validade) em vez de chamar o refresh. O `tenant-ativo` saiu das rotas que renovam e repetem no cliente HTTP (renovaria dentro do próprio lock). **Premissa:** o cliente HTTP guarda a conta e a empresa (`sub` e `tenant_id` do JWT) com que a requisição saiu; se, no `401`, a sessão já está noutra empresa ou volta da renovação noutra, a requisição não se repete e falha com `ErroApi` 409 `empresa-trocada` ("A empresa ativa mudou antes de esta ação terminar. Confira os dados e, se precisar, faça de novo."). Vale para leitura e escrita: a leitura da empresa anterior não serve na nova (o cache é limpo na troca). Token que não é JWT legível (só nos testes) segue o comportamento anterior. Testes em `shared/api/trocaDeEmpresa.test.ts`.
2. **`IgnoreQueryFilters` da lista de sessões**: ponto acrescentado às convenções de código (§1) e o desvio da §1.2 registrado no §4 do design.
3. **Latência**: levada ao §4 Registro do design (o "antes" não foi medido; custo estimado pela conferência isolada, 1,3 ms p50 e 1,7 ms p95); a segurança §5.1 passa a citar o número e o design.
4. **Encerrar todas as outras** revoga também os refresh ativos da conta sem `SessaoId` (janela do deploy); o `quantas` da trilha continua contando só as sessões da lista. Teste `EncerramentoOutras_RefreshSemSessaoDaJanelaDoDeploy_RevogadoERenovacaoRecusada`.
5. **Privacidade**: "apagados cerca de 30 dias depois do fim dela (a limpeza roda uma vez por dia)", e "cerca de 30 dias" também na troca de e-mail; versão 2 e data mantidas; `prazos.test.ts` (teste meu, do F20-34) acompanha.
6. **ADR 0021**: Aceito (G2, PR #370), como o 0020.

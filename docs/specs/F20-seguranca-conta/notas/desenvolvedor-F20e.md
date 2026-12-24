# Notas do desenvolvedor — F20e (segundo fator na conta, API)

Cenários: F20-33, F20-35, F20-36, F20-37, F20-38, F20-42, F20-43, F20-44, F20-45, F20-53, F20-54, F20-55, F20-59. As quatro rotas novas entraram em `RotasDaContaTests.RotasDeQuemTemConta`. Com elas, a lista das rotas da conta com sessão está completa, e F20-35 a F20-38 contam aqui (design §3). A parte de tela do F20-36 já tem o teste de apoio do F20b (`link.test.tsx`), e o F20g acrescenta o da `TelaLink`. O login em duas etapas (F20f) e as telas (F20g) ficaram fora.

## O que entrou

- **Application** (`Autenticacao/SegundoFatorDaConta.cs`): `ISegundoFatorDaConta` (ativar, confirmar, desligar, gerar códigos), os DTOs, os pedidos e `MensagensDoSegundoFator`. Em `ContaDoUsuario.cs`, `ContaDto` ganha `SegundoFator` (`{ ligado, codigosRestantes }`), e as trocas de senha e de e-mail ganham `codigo?`. Também entraram os três e-mails novos em `MensagensDeConta`, as quatro ações em `AcoesAuditoria` e as frases em `FraseAuditoria`, com os casos em `tests/fixtures/frases-auditoria.json`.
- **Infrastructure** (`Seguranca/`):
  - `Totp`: RFC 6238 próprio, conferido com os vetores dos RFC 4226 e 6238.
  - `CifraSegundoFator`: AES-256-GCM no formato `[id da chave][nonce 12][tag 16][cifrado]`, com a conta como dado associado e a chave anterior para a rotação.
  - `SegundoFator` e `CodigoRecuperacao`: tabelas globais `segundos_fatores` (chave `usuario_id`) e `codigos_recuperacao` (índice único `(usuario_id, hash)`), no padrão do `TokenConta`, sem `TenantId` nem filtro.
  - `CodigosDeRecuperacao`: geração, normalização, classificação do campo e hash.
  - `ConferenciaDoSegundoFator`: a conferência compartilhada entre as ações do fator e as trocas.
  - `ServicoSegundoFator`; ajustes em `ServicoConta` (resumo e código nas trocas).
  - Migration aditiva `20261224105312_SegundoFator`.
  - O expurgo com a conta (`ApagadorDeEmpresa`) e a ativação vencida (`ExpurgoSessoes`).
- **Api**: as quatro rotas em `/auth/conta/segundo-fator/*`, que herdam a política `Usuario` e o limite da D15. O `codigo` passa às trocas. `CifraSegundoFator` é singleton, criado da configuração (`Conta:ChaveSegundoFator`, `Conta:ChaveSegundoFatorAnterior`). Há chave fixa em `appsettings.Development.json`, no `ApiFixture` e no teste de fumaça da imagem (`ci.yml`).
- **Web**: só os tipos gerados (`pnpm api:tipos`) e os quatro rótulos da trilha (`features/auditoria/acoes.ts`, com o teste).
- **Documentos**:
  - contrato §2 (tabela, `GET /auth/conta`, código nas trocas, as quatro rotas, ordem e corridas) e §11a; OpenAPI `interno.json`;
  - segurança §4, §6 e §8; deploy-ci §7; setup-infra (os dois secrets);
  - `deploy.yml` (variáveis, obrigatória, formato da atual e da anterior);
  - `README.md` e `CLAUDE.md` (ADR 0021, 0001–0021); estrutura (Seguranca);
  - coluna Teste da spec; registro do design.

## Premissas

1. **Nome da configuração**: `Conta__ChaveSegundoFator` e `Conta__ChaveSegundoFatorAnterior` (32 bytes em base64), secrets `API_SEGUNDO_FATOR_CHAVE` e `API_SEGUNDO_FATOR_CHAVE_ANTERIOR`. A chave é obrigatória em todo ambiente, como a `Documentos__ChaveHmac`: a API não sobe sem ela, com ela inválida, ou com a anterior presente e inválida. A mensagem de erro cita a variável, nunca o valor.
2. **Id da chave**: o primeiro byte do SHA-256 dela, para saber qual das duas decifra sem tentar as duas. Numa colisão entre a atual e a anterior (1 em 256), a decifração tenta a outra se a tag não confere.
3. **Rotação**: quando o código aceito veio de um segredo cifrado com a anterior, a mesma atualização condicional que grava o último passo regrava o segredo com a atual. Não há aviso de "ainda há segredos na chave anterior": quem gira remove a anterior quando quiser, e quem não usar o fator até lá perde o segredo (entra pela recuperação). Registrado em deploy-ci §7 e setup-infra.
4. **422 `transicao-invalida`** em quatro casos: ativar com o fator já ligado; confirmar sem ativação pendente (nunca pedida, vencida em 15 min ou substituída) ou com o fator já ligado; desligar ou gerar códigos sem o fator ligado. A spec não fixa o status. O 422 é o das transições do projeto (D14).
5. **Confirmação só com o código do aplicativo** ("Use os 6 dígitos que o aplicativo autenticador mostra."): ainda não há códigos de recuperação. O código errado na confirmação não conta para o bloqueio (design §1.2), e o passo aceito vira o `ultimo_passo`.
6. **Trilha e e-mail**: a trilha `conta.segundo-fator.ativacao` é gravada na confirmação, que é o que liga. Pedir a ativação não grava nada nem manda e-mail. Gerar códigos novos vai à trilha, sem e-mail (o design lista só ligado, desligado e código usado).
7. **Código de recuperação nas trocas de senha e de e-mail**: é usado sob a trava. Vai à trilha (`conta.segundo-fator.recuperacao`, `restantes`), e a conta recebe o e-mail "código de recuperação usado" com quantos restam. No desligamento e na geração, o código usado é apagado logo em seguida com os outros, sem trilha nem e-mail próprios: a ação já está na trilha e no aviso de desligado.
8. **Formato do código** (F20-59): o `codigo` não vazio fora do formato é `400` antes de qualquer consulta, mesmo com o fator desligado (a regra do campo não depende da conta). Com o fator desligado, o código no formato é ignorado nas trocas.
9. **Ordem das conferências** (contrato §2): formatos (sem contar) → bloqueio → senha (conta) → regra da ação (422) → código (conta). Nas trocas, o código vem logo depois da senha atual, antes de "igual à atual" e de "o mesmo e-mail".
10. **Bloqueio** (ADR 0021, item 4): com o fator ligado, a senha certa não zera a contagem; só o código certo zera. Com ele desligado, nada muda em relação ao F20c e ao F20d.
11. **Corridas** (convenções, "Trava da conta"): toda ação do fator e as trocas com código travam a conta, relêem a conta e conferem a senha de novo no hash relido.
    - O fator e o código também são relidos sob a trava. O consumo é uma atualização condicional: recuperação com `usado_em IS NULL`; aplicativo com o segredo lido igual e `ultimo_passo` menor que o passo.
    - Quem perde recebe "Código incorreto." (ou "Senha incorreta."), sem contar e sem gravar.
    - O fator ligado no meio de uma troca que veio sem código dá "Informe o código…". Desligado no meio de uma troca, o código deixa de ser preciso. Desligado no meio de um desligamento ou de uma geração dá 422.
    - Duas ativações: a última vale. Duas confirmações: a primeira liga, e a outra recebe 422 (a pendente lida é comparada byte a byte depois da trava).
12. **A ativação nunca confirmada** sai no passo `expurgo-sessoes` do diário depois de vencer, sem entrar na contagem da resposta (o formato do diário não muda), como os pedidos de troca de e-mail do F20d.
13. **Expurgo da conta** (F20-33): o `ApagadorDeEmpresa`, que apaga as contas do cadastro abandonado e da empresa expurgada, apaga também as linhas das duas tabelas pela conta.
14. **Carimbo de segurança**: muda ao ligar e ao desligar (ADR 0021). Com a sessão no servidor (ADR 0020), as sessões abertas continuam: ligar ou desligar não as encerra (a spec não pede).
15. **URI**: `otpauth://totp/Acordu:{email}?secret=…&issuer=Acordu&algorithm=SHA1&digits=6&period=30`, com o e-mail escapado. O emissor é o produto (D8), nunca o fornecedor. O login não muda até o F20f, então "a próxima entrada continua só com a senha" (F20-44, F20-54) vale de imediato; os testes conferem o `200` do login.
16. **Chave que não abre o segredo** (perdida, ou a anterior retirada antes do próximo código da conta): o código do aplicativo conta como errado (`400`, conta para o bloqueio), e o código de recuperação ainda vale, inclusive para desligar. A ativação pendente que não abre volta como vencida (`422`, "Comece de novo"). Nunca `500` (teste `Codigo_NenhumaChaveAbreOSegredo_…`).
17. **`IgnoreQueryFilters`**: nenhum ponto novo. As duas tabelas são globais e toda consulta filtra pela conta de quem pede.

## Riscos

- **Perda da chave**: sem a cópia fora do GitHub, todo segredo fica ilegível, e quem ligou o fator só entra pelo código de recuperação (no F20f). O setup-infra pede a cópia.
- **Relógio do servidor**: a janela de ±30 s cobre o relógio do aparelho, não um desvio do Cloud Run (que é sincronizado).
- **HMAC-SHA1**: exigido pelos aplicativos (RFC 6238). O analisador marca CA5350, e a supressão está justificada no código. O SHA-1 é seguro no HMAC.

## Testes

- `Acordu.Api.FunctionalTests/SegundoFatorTests`: os 13 cenários, as trocas com código, as corridas e a rotação.
  - As corridas usam um interceptor no `FOR UPDATE`, como `TravaDaContaTests`: o mesmo código de recuperação em duas ações, o mesmo passo do aplicativo, a redefinição antes da trava e duas requisições simultâneas sem interceptar.
  - O isolamento cobre outra conta da mesma empresa e o código de outra conta de outra empresa.
  - Também conferem a subida sem a chave ou com ela inválida e o nome do fornecedor configurado.
  - Conferido que os três testes de corrida falham com o consumo sob a trava desligado.
- `RotasDaContaTests`: as quatro rotas novas na lista das rotas da conta.
- `TrocaDeSenhaTests.Consulta_…`: o resumo ganha `segundoFator`.
- `Acordu.Infrastructure.IntegrationTests`: `TotpTests` (vetores dos RFC 4226 e 6238, janela, passo já aceito, base32, URI), `CifraSegundoFatorTests` (formato, dado associado, rotação, configuração inválida) e `CodigosDeRecuperacaoTests` (geração, normalização, classificação).

## Rodada 1

Ressalvas do revisor, corrigidas sem mudar o resto.

1. **Carimbo de segurança sob a trava.** Cada ação guarda o `SecurityStamp` logo antes da transação, depois das conferências de senha e código (o `CheckPasswordAsync` que regrava o hash também muda o carimbo). Depois da trava e das releituras, a ação recusa se o carimbo relido for outro. A ordem é: a regra do fator (já ligado, não ligado), o código, e só então o carimbo. Assim, ligar ou desligar no meio, que também mudam o carimbo, continuam com a resposta de antes. O que sobra é a redefinição ou a troca de senha que fez commit antes da trava. Isso inclui a redefinição para a mesma senha, que a conferência no hash relido não pegava.
   - **Confirmação:** `422 transicao-invalida`, "A ativação do segundo fator venceu ou não foi pedida. Comece de novo.", sem ligar nem gravar nada. A confirmação não tem senha. A senha nova encerra as sessões e vale como o fim da ativação pedida antes dela, como a troca de e-mail pendente (F20-75). Essa é a resposta da ativação que não vale mais, coerente com as outras recusas da confirmação. O `401` foi descartado: a troca de senha mantém a sessão que a fez, e a confirmação não sabe qual sessão pede.
   - **Ativação, desligamento e códigos novos:** `400` em `senha`, "Senha incorreta.". É a resposta que elas já davam para a senha mudada no meio.
   - **Trocas de senha e de e-mail:** `400` em `senhaAtual` ou `senha`, a mesma da rodada 4 e da rodada 5 do F20d, sem contar e sem gastar o código. O fator desligado no meio de uma troca que veio com código continua passando sem o código (premissa 11): nesse caso o carimbo mudou por isso, e a troca não recusa (`ConferenciaDoSegundoFator.CarimboMudouPorOutraAcao`). Limite aceito: a redefinição com a mesma senha *e* o desligamento no mesmo intervalo deixam a troca passar.
   - Testes: `Confirmacao_RedefinicaoAntesDaTrava_…`, `DesligarOuGerar_RedefinicaoComAMesmaSenhaAntesDaTrava_…` e `TrocaComCodigo_RedefinicaoComAMesmaSenhaAntesDaTrava_…`, com o interceptor `OutraAcaoAntesDaTrava`. Conferido que os cinco falham sem a comparação.
   - A ativação não ganhou teste próprio: a redefinição para outra senha já era recusada pelo hash, e a regra é a mesma do desligamento.
2. **Login e contagem de falhas.** O login não mudou (é do F20f): com o fator ligado, a senha certa no login ainda zera a contagem. Contrato §2 e segurança §4 agora dizem que, até o F20f, a regra "só o código certo zera" vale nas ações da conta, e que o login ainda zera com a senha. A premissa 10 vale só para essas ações.
3. **Log da chave que não abre.** Vale para o código do aplicativo nas ações e nas trocas (`ConferenciaDoSegundoFator.ConferirCodigoAsync`) e para a ativação pendente na confirmação. O log é de erro, evento 305, "Segundo fator: nenhuma chave da configuração abre o segredo da conta {UsuarioId}; confira Conta__ChaveSegundoFator e a anterior.". Só leva o id da conta: nem segredo, nem código, nem e-mail. A categoria é a do serviço que chamou. Teste: `Codigo_NenhumaChaveAbreOSegredo_LogDeErroSoComAContaSemSegredoCodigoNemEmail`, com o `LogsCapturados`, como `LogDoErroTests`. A resposta não muda (premissa 16).
4. **Setup de infra:** o secret `API_SEGUNDO_FATOR_CHAVE` precisa existir antes do primeiro deploy depois do merge. Sem ele, o `deploy.yml` para.
5. **`TravaDaConta`:** o comentário passou a listar as quatro ações do fator, as trocas com código e as duas tabelas novas na ordem, e a citar a comparação do carimbo.

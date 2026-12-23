# ADR 0020 — Sessão da conta registrada no servidor e conferida a cada requisição

- **Status:** Proposto (design do F20, D1 e D2; vale com o merge do G2 do F20 e entra no código pelo F20a, que registra este ADR na lista do `README.md` e do `CLAUDE.md`)
- **Data:** 23/12/2026
- **Contexto do projeto:** Acordu (marco F20, issue #317; RF-AUT-12, RF-AUT-14)
- **Complementa:** [ADR 0001](0001-decisoes-de-engenharia-base.md) (JWT curto + refresh revogável) e [ADR 0007](0007-transporte-da-sessao.md) (transporte). O transporte não muda: access token em memória e no `Bearer`, refresh só no cookie. Muda uma consequência do ADR 0007: a API deixa de ser "stateless para as rotas de negócio" (abaixo).

## Contexto

Até o F19 a sessão é só a cadeia de refresh tokens: cada renovação consome o token e emite outro, e a troca de empresa revoga o atual e emite outro no tenant novo (ADR 0007, itens 3 e 4). Não existe um "id da sessão" que sobreviva à rotação nem à troca de empresa, nem dado que diga de que navegador ela é. Revogar o refresh também não corta o access token, que vale até 60 min.

O F20 pede (decisões 2 e 3 do Daniel, 23/12/2026): listar as sessões abertas da conta, com navegador e sistema, empresa ou portal, abertura e último uso; encerrar uma ou todas as outras; e a sessão encerrada (também pela troca e pela redefinição de senha e pela remoção da equipe) **cair na requisição seguinte**, sem esperar o access token vencer. O portal já confere o vínculo no banco a cada requisição (segurança §5.1) e a área de operação confere a lista de operadores; a equipe não confere nada.

## Decisão

1. **A sessão é uma linha própria** (`sessoes_conta`), global como a conta (sem `TenantId` e sem filtro; isolamento pelo `UsuarioId` em toda consulta): `Id` (v7), `UsuarioId`, `TenantAtualId` (a empresa ou o portal em que está agora), `Navegador`, `Sistema`, `AbertaEm`, `UltimoUsoEm`, `ExpiraEm` (a do refresh vigente), `EncerradaEm` e `Motivo`. Abre no login, no cadastro e no aceite de convite. Cada refresh token ganha `SessaoId`: a renovação e a troca de empresa emitem o token novo **na mesma sessão** e atualizam `UltimoUsoEm`, `ExpiraEm`, `TenantAtualId` e o navegador. Logout, encerramento, troca e redefinição de senha, reuso de refresh (ADR 0007, item 3, que continua revogando as sessões do usuário naquele tenant), remoção da equipe, acesso ao portal revogado e retirada da demonstração **encerram a sessão** e revogam os refresh dela.
2. **O access token leva `sid`**, o id da sessão. Um middleware logo depois da barreira da área de operação (e antes do contexto de tenant) confere, a cada requisição autenticada da equipe ou do contato com conta, numa leitura pela chave: a sessão existe, é da conta do `sub`, não terminou, não venceu e está no tenant do token. Qualquer falha → `401 nao-autenticado` ("Sua sessão foi encerrada. Entre novamente."), a mesma resposta do token vencido; o SPA tenta o refresh, que também falha, e volta à tela de entrar. Rotas públicas, a sessão de link e a de operação não passam por ela (não são sessões da conta). Sem cache: com mais de uma instância, um cache local atrasaria o corte.
3. **Só nome e versão principal do navegador e do sistema**, tirados do `User-Agent` na abertura e a cada renovação por um analisador próprio e pequeno; o texto do `User-Agent` nunca é gravado nem vai para o log. Sem IP e sem local (o IP do login já fica na trilha, ADR 0008).
4. **Retenção:** a sessão terminada (encerrada ou vencida) e os refresh tokens dela são apagados pelo diário 30 dias depois do fim; a conta apagada no expurgo leva as sessões dela, e a empresa apagada leva as sessões cujo tenant atual é ela (a sessão cai). A política de privacidade diz isso.
5. **Transição:** a migration cria uma sessão para cada refresh token ativo (navegador desconhecido, abertura na emissão do token). Access token emitido antes, sem `sid`, recebe `401` e o SPA renova sozinho (uma renovação a mais por aba aberta no deploy).

## Consequências

**Positivas**
- "Encerrar" corta na hora em toda a superfície com conta, com uma leitura pela chave por requisição, a mesma ordem de custo da conferência que o portal já faz.
- A lista de sessões sai de uma tabela pequena, sem agrupar refresh tokens.
- Os refresh tokens antigos passam a ter limpeza (hoje a tabela só cresce).

**Negativas / riscos**
- A API passa a ter estado de sessão no servidor para todas as rotas com sessão: a consequência positiva "a API continua stateless para as rotas de negócio" do ADR 0007 deixa de valer. Uma leitura a mais por requisição (medida no F20a).
- Mudança de papel continua valendo só no próximo refresh (até 60 min; ADR 0007), porque as permissões seguem no token; a conferência é da sessão, não do papel.
- Uma conexão SSE aberta (`/eventos`, ADR 0009) não é cortada no meio; só a próxima conexão recebe o `401`. Aceito: o canal só leva sinais, sem dado, e está desligado no nível 0.
- O analisador próprio do `User-Agent` erra navegadores raros, que aparecem como "Navegador desconhecido".

## Alternativas consideradas

- **Sessão como a cadeia de refresh tokens** (id = o primeiro token da cadeia, sem tabela nova): a lista e o corte teriam de achar a cadeia a cada requisição, e o navegador e a abertura iriam repetidos em cada token. Rejeitado.
- **Cache da conferência por instância** (alguns segundos): menos leituras, mas com duas instâncias do Cloud Run a sessão encerrada seguiria viva na outra. Rejeitado; reavaliar com medida.
- **Access token de 5 a 10 min** (pergunta 2 da spec do F20, opção b): a janela continua e as renovações se multiplicam. Rejeitado pelo Daniel.
- **BFF com cookie de sessão** (ADR 0007, alternativas): resolveria o corte, mas troca o transporte inteiro. Rejeitado.
- **Biblioteca de `User-Agent`** (porte do ua-parser): centenas de expressões para dar nome e versão a meia dúzia de navegadores. Rejeitado.

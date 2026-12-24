# Notas do testador — F20d (troca de e-mail)

Cenários F20-10 a F20-24 e F20-72: os testes do desenvolvedor verificam o "então" de todos. Sem defeito.

## Acrescentado

- `TrocaDeEmailTests`: só o SHA-256 dos dois tokens no banco; token de um link recusado na rota do outro; "não fui eu" substituído ou vencido; revogação do link de confirmação do e-mail antigo (o `POST /auth/confirmacao-email` aceita token válido de conta já confirmada, então sem a revogação dá `204`); duas contas disputando o mesmo endereço; e-mail de outra conta sem token de confirmação gravado; nada a `.invalid`; limite D15 no pedido e no cancelamento; limite de `/auth` nas duas rotas públicas; avisos com o fornecedor da configuração.
- `e2e/fumaca.e2e.ts`: as duas páginas dos links (token fora da URL, clique, recusa, CSP e axe). Rodado local contra a API real, com "cria a conta" e "Minha conta" (esta passa o axe em `/conta` já com a seção do e-mail).

## Observações (não reprovam)

1. **Tempo de resposta do F20-20** sem teste automatizado (seria instável). Conferido no código: os dois caminhos fazem as mesmas consultas, a mesma gravação e o mesmo número de e-mails; só muda o texto de um deles.
2. **Trocar ou redefinir a senha não cancela a troca de e-mail pendente.** A spec não pede. Quem recebe o aviso, redefine a senha e não clica em "não fui eu" continua exposto: o link do endereço novo ainda confirma. O aviso manda cancelar primeiro. Para o Daniel avaliar.
3. **Dois pedidos simultâneos da mesma conta** dão `500` num deles (premissa 4 do desenvolvedor).

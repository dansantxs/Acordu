# F22b — notas do testador

- F22-30/31: o colega com acesso a "todas do cliente" responde, mas não recebe aviso das solicitações do anonimizado (RF-NOT-01: o aviso vai ao contato). É o que a pergunta 8 diz.
- F22-25 não é deste PR: o teste da conta usada em outra empresa cobre só o corte do acesso. O F22c repete com a conta apagável.
- Mutações feitas e desfeitas: a ordem antiga em `ControleVersao.Esperar`; sem a revogação, sem o retorno do já anonimizado, log antes do commit e índice do número não reconhecido. Todas derrubaram testes. Sem a revogação, F22-21 e F22-22 continuam passando, porque o contato inativo já recusa link e convite.

## Segunda passada: releitura da ficha no `409`

- Salvar de novo grava o formulário inteiro com os valores de quando a janela abriu: desfaz também o que outra pessoa mudou em campos não tocados, e a mensagem não diz isso claramente.
- Se a própria releitura falhar, a ficha vai para "Esta página não carregou" e o digitado se perde (`ficha.isError` lança; vale para qualquer releitura, já era assim). Conferido com um teste temporário, não mantido.
- `PortalContato` (revogar) não relê no `409`, embora o contrato §4.2 diga "a tela relê". Não manda `If-Match`, então repetir funciona.
- Mutações em `conflito.ts`, desfeitas: sem `invalidateQueries` (13 falhas), todo erro tratado como conflito (9) e sem o `await` (3).

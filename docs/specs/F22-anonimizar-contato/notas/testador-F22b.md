# F22b — notas do testador

- F22-30/31: o colega com acesso a "todas do cliente" responde, mas não recebe aviso das solicitações do anonimizado (RF-NOT-01: o aviso vai ao contato). É o que a pergunta 8 diz.
- F22-25 não é deste PR: o teste da conta usada em outra empresa cobre só o corte do acesso. O F22c repete com a conta apagável.
- Mutações feitas e desfeitas: a ordem antiga em `ControleVersao.Esperar`; sem a revogação, sem o retorno do já anonimizado, log antes do commit e índice do número não reconhecido. Todas derrubaram testes. Sem a revogação, F22-21 e F22-22 continuam passando, porque o contato inativo já recusa link e convite.

# F22a — notas do desenvolvedor

30/12/2026. Só o que não está no design, na convenção "Nome de autor" (convenções §1) nem no read side §8c.

## Premissas

- **Feed e trilha com papel desconhecido, sempre.** O `autorEhCliente` do feed não basta nos dois sentidos: a aprovação feita pelo contato é gravada como mudança de status da equipe, e a conversão de um e-mail pela equipe, como abertura do cliente. Por isso o feed olha os convites do portal e os da equipe.
- **`pessoaId` do feed com o Id do contato não traz nada.** O filtro é de autor da equipe (contrato §11f); só o período anonimizado sai do filtro da conta.
- **Mensagem do cliente olha só os convites do portal.** Quem falou como cliente não falou pela equipe, mesmo que a conta tenha entrado nela antes.
- **Conta ligada ao contato sem convite aceito** (só na demonstração, R6 do design): continua com o nome da conta.
- **Número já usado ou menor que 1** é erro de programação (`ArgumentException`), não resposta ao usuário.
- **Aviso "Entrega lida":** o e-mail continua com o nome de quem leu (já saiu, F22-17 é do sino). O título gravado é "Entrega lida em #N: arquivo", para um rollback da API mostrar algo que se leia. Sem o contato no cadastro, o título diz "um contato do cliente".
- **Versão anterior da API no ar durante o deploy:** ainda grava o título com o nome. A leitura nova ignora o gravado, então a tela sai certa; na tabela, o nome dura no máximo os 90 dias do expurgo do sino. Ver o F22b abaixo.

## Testes que mudaram por causa da D6

`AvisosDeEntregaTests` (unidade, F17-34; funcional, F17-35 e F17-36) liam o título gravado. O de unidade passou a esperar o título sem o nome; os funcionais leem o sino por `GET /notificacoes`, com o mesmo resultado esperado para a pessoa.

## Medição

`DesempenhoNomeDeAutorTests` (à mão, `ACORDU_DESEMPENHO=1`), 11 empresas com 1.000 contatos e 4.000 convites aceitos cada, 50.000 registros de trilha e 50.000 de feed numa delas, metade dos contatos anonimizada. p95 de 20 medições: trilha de 100 linhas 32,3 ms; pela conta 17,1 ms; pelo contato 42,2 ms; feed de 50 linhas 20,9 ms; só os autores de 100 registros 16,4 ms. Longe dos 800 ms: **sem índice por `usuario_id`** em `convites_portal`. No máximo quatro consultas por página, conferido por teste no CI.

## Para os próximos PRs

- **F22b**
  - Revogar o acesso antes de `AnonimizarContato`: ele zera o `UsuarioId`, de que a `RevogacaoAcessoPortal` precisa. O `AnonimizarAsync` dos testes daqui tira o vínculo à mão; troque pela rota.
  - Dois contatos do mesmo cliente anonimizados ao mesmo tempo: o segundo cai no índice `ix_contatos_cliente_id_numero_anonimizacao` e hoje sairia `500`. Tratar (versão do cliente ou o nome do índice, como no `IContatosSimultaneos`).
  - Refazer o `UPDATE` de `TirarContatoDoAvisoDeEntrega` só para as entregas que o contato leu cobriria os títulos gravados pela versão anterior durante o deploy. A decidir.
- **F22c:** ao refazer com o número do log, um número já usado por outro contato lança `ArgumentException`; o comando precisa conferir antes e dizer qual.
- **F22d:** o contato anonimizado sai com `email` vazio (texto, não nulo) e `anonimizadoEm` preenchido; a tela decide pelo segundo.
- **Rota de leitura nova:** a varredura do `HistoricoDoContatoAnonimizadoTests` a inclui sozinha e falha se não souber que Id pôr nela.

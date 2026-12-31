# F23a — premissas e o que o testador e o F23b precisam saber

## Premissas

- **A trava devolve a solicitação.** `ITravaDaSolicitacao.TravarAsync` trava, esquece a instância que o EF já tinha e lê de novo; sem isso, o EF devolveria os valores de antes da espera. Se a solicitação já tiver mudança pendente no contexto, lança, em vez de perdê-la. Nula = não existe para o tenant (e, no portal, para o cliente).
- **Aviso que cruza com a troca:** relê o contato depois da trava e vai ao novo. Se o cliente lido antes ainda não tinha o novo ativo, o aviso falha antes de enviar e a outbox o repete. O aviso de anexos recusados não leva link nem trava: vai a quem respondeu.
- **Conversa por e-mail antes da trava:** criá-la salva, e salvar solta a trava. Se só o salvamento do link falhar, a conversa já existe e a repetição a reaproveita. Por isso, em `AvisosAoContatoConversaTests`, a falha ao criar a conversa passou do segundo salvamento para o primeiro, e então nenhum link nasce.
- **Sino:** a categoria desconhecida também não é marcada como lida, nem uma (`404`) nem no "marcar todas". Ela volta como não lida.
- **Preferências:** a leitura ignora a desconhecida, mas salvar regrava a lista sem ela. É o F23-125, resolvido pela coluna própria do F23g.
- **Evento da troca:** `SolicitacaoContatoAlterado` já vai à outbox e ninguém o trata depois do commit até o F23c.
- **Rótulo da auditoria:** "Contato da solicitação" entrou no filtro da tela de auditoria, que lista as ações da API. É o único toque no front além dos tipos.

## Para o testador

- `Apoio/PausaAntesDoCommit`: para o primeiro pedido depois de gravar e antes do commit, numa segunda Api sobre o mesmo banco, roda o segundo e confere em `pg_blocking_pids` se ele esperou (`espera: false` = tem de terminar sem esperar).
- `Apoio/TrocaDeContato`: contatos, links, anexos e a troca. `Anonimizacao.FotoAsync` compara todas as linhas da empresa, com a versão, para "nada muda".
- **F23-77 tem dois resultados quando a troca grava antes.** Em AGUARDANDO_CLIENTE, a resposta também muda o status, espera a troca e recebe `409`, sem mensagem nem anexo. Nos outros, só inclui a mensagem: não espera e entra, mesmo com a troca pronta segundos depois.
- **F23-79:** a troca não grava o cliente, então as duas ações passam em qualquer ordem quando se cruzam; o contato fica inativo e sem link que funcione.
- **F23-83 e F23-81:** o link revogado dá `401`; a conta que perdeu o acesso, `404`.
- **Prazo do F23-87:** a troca do dia 4 é gravada pelo domínio, porque o token de acesso venceria com o relógio adiantado.

## Para o F23b

- `IAcessosDoPortal.LinksNaoRevogadosAsync(solicitacaoId, contatoId)` dá os links do par; é o que a troca, o aviso e a emissão à mão usam.
- No `AvisosAoContato`, `LinkAsync` já roda com a trava presa e não salva; o `SalvarAsync` logo depois grava o link e solta a trava, antes do envio. Substituir em vez de revogar entra ali.
- A troca revoga os links do par com `Revogar`. Com o substituído, precisa alcançar também os substituídos cuja sessão ainda vale.
- Emitir e revogar à mão (`ComandosLinkPortal`) já travam a solicitação.

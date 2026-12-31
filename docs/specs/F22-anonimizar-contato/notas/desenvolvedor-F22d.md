# F22d — premissas e conferências

## Premissas

- **Contagem da triagem para quem não a vê.** A prévia devolve o número a quem tem `cliente.gerenciar`; só o link "Abrir a triagem" depende de `solicitacao.criar`. Base: D7 do design e F22-57 ("diz quantos são, e leva à triagem quem pode vê-la").
- **"Em aberto"** são os quatro status da fila (aberta, em andamento, aguardando cliente, aguardando terceiro). Resolvida não conta.
- **Itens da triagem:** os da empresa com o remetente igual ao e-mail normalizado do contato, com qualquer motivo, a mesma noção do F22b.
- **Prévia que falha ou demora bloqueia a confirmação.** O botão só libera com o nome certo e a prévia carregada. Falhou: a janela diz por quê e oferece "Tentar de novo". Ela é lida de novo a cada abertura e depois de um `409`.
- **Nome digitado:** ignora maiúsculas, acentos, espaços repetidos ou nas pontas, caracteres invisíveis e a diferença entre apóstrofo reto e curvo. Vazio nunca confere.
- **Sem resposta do servidor (rede ou 5xx):** a janela diz que não dá para saber se foi anonimizado, e a ficha é relida. Repetir é seguro.
- **Outra pessoa anonimizou antes:** a janela diz que já está anonimizado, sem aviso de sucesso.
- **Quem é o contato:** a janela mostra o e-mail, o cargo e, se for o caso, "contato inativo" logo abaixo do título, no começo da descrição que o leitor de tela diz ao abrir. Ativo sem e-mail nem cargo não tem linha. Na lista, os botões de dois contatos com o mesmo nome continuam com o mesmo nome acessível: "Editar" e "Inativar" também só usam o nome, e não há padrão para diferenciar.
- **Janela e "Voltar" do navegador:** seguir o link para outro cliente e voltar não a reabre, porque a rota (`routes/_app/clientes/$id.tsx`) já dá `key={id}` à ficha. Há teste, que falha sem a `key`.
- **Cache do navegador:** ao anonimizar, ou ao descobrir que o contato já estava anonimizado, o que está na tela é lido de novo e o que ficou guardado de telas fechadas é removido (menos a sessão e o que está sendo lido naquele momento, que é só marcado para reler).
- **Prévia e e-mail:** o e-mail faz parte da chave da prévia. Se ele mudar com a janela aberta, ela é conferida de novo e o botão fica bloqueado até chegar. Outras mudanças do contato não mexem no que a prévia busca.
- **Sem foco automático no campo:** o foco entra na janela, para o leitor de tela dizer o texto antes.
- **Rótulo de "Convidar para o portal"** passou a "Convidar para o portal: {nome}": o nome acessível não continha o texto visível e o axe acusava na lista (F22-63). Ajustados `portal.test.tsx` e `controlesSomenteLeitura.test.tsx`, só no nome procurado.
- **Versão 3 da política:** pelo repositório (`docs/estado.md` e `deploy.yml`), `TEXTOS_LEGAIS_PUBLICADOS` não está ligada em produção e só deve ser depois da #194. Então a versão nova não pede "ciente" a ninguém agora. Quando publicar, quem não tem aceite recebe o "ciente" de qualquer forma. O contato do portal nunca recebe. O valor em produção não foi conferido no GitHub.

## Conferências à mão que faltam

- Leitor de tela de verdade (NVDA ou VoiceOver): abertura da janela, avisos da prévia e resultado. Os testes conferem só descrição, papéis e foco.
- Firefox e Safari: o E2E roda só no Chromium.
- No E2E, os 2 itens da triagem são acrescentados à resposta da API, porque chegariam pelo Worker de e-mail. A contagem de verdade é conferida em `PreviaDaAnonimizacaoTests`.
- Revisão jurídica da política na #194.

## Pontos para o Daniel

- A política (§11) diz que quem tem conta verá um aviso quando ela mudar, mas o contato do portal não vê. Já era assim antes deste PR.
- A política não diz como pedir a exclusão da conta do portal que ficou por ter outro uso, nem quem é o controlador dela. Nada foi prometido.

# Notas do desenvolvedor — F19i (fila de solicitações na Tabela)

Cenários: F19-05, F19-12, F19-16, F19-17, F19-49, F19-50, F19-51, F19-52, F19-53; e o F19-13 testado também na tela (a fila é a primeira listagem com filtro numa coluna que se esconde). Só web, ajuda e documentos; nada de API (a `ordem` da fila e o `/solicitacoes.csv` vieram antes).

## O que entrou

- `FilaSolicitacoes` na `Tabela`: colunas de hoje (`numero` #, **`titulo` Solicitação** fixa, `status` md, `prioridade` lg, `responsavel` lg, `prazo`, `abertaEm` xl); ordena por #, Prioridade, Prazo e Aberta; filtros de Responsável ("Comigo", "Sem responsável" e a equipe), Prioridade e Prazo ("Em risco", "Violado") no cabeçalho, com o `CampoSelecao` de hoje num *popover*; visões, busca, cliente, categoria e "Entrega não lida" acima. O campo "Ordem" de cima saiu. "Colunas", "Restaurar colunas" e "Exportar CSV" (`exportarFila`, com `filtrosNaApi` comum à lista e ao `.csv`).
- `ORDENS_FILA` (coluna → campo da API) no lugar do `ORDENS` com rótulos; o `validateSearch` lê a ordem com `lerOrdem`.
- `Tabela`: largura `xl` (80rem), para a Aberta continuar só a partir de 80rem como hoje.
- `PAUSADO` e `SEM_RESPONSAVEL` em `solicitacoes/rotulos.ts`, conferidos contra a fixture (`rotulosListas.test.ts`, "Pausado" prometido no F19h).
- Painel: o Esc devolve o foco à linha da grade (premissa 3).
- `LISTAGENS_TROCADAS` com a fila (todos os testes parametrizados valem nela) e dois testes novos no `describe.each`: F19-12 (endereço com filtro, ao abrir e ao recarregar) e F19-16 (`it.runIf` nas três com o cliente no cabeçalho).
- Fumaça: a fila no passeio da tabela (ordena por #, abre "Filtrar Responsável" e "Colunas", com a CSP e o axe) e a 375 px.
- Ajuda da fila (ordem, filtros no cabeçalho, endereços salvos, filtro em coluna escondida, painel, tempo real e as dicas comuns da tabela); a dica comum de "Colunas" deixou de dizer que a coluna fixa é "a primeira" (na fila é a segunda). Pedido de captura `solicitacoes` em `.github/ajuda-request`.
- Convenções §4 ("tabela de listagem", parte do F19i): `xl`; filtros de cima dentro do `TabPanel` quando a tela tem abas e filtros; foco do painel volta à linha.

## Premissas

1. **F19-05 e `?ordem=prioridade`.** "As ordens que a fila já aceitava" são as cinco do `ORDENS` de antes (`-abertaEm`, `abertaEm`, `prazoResolucao`, `-prioridade`, `-numero`): todas continuam valendo, vão à API iguais e marcam o cabeçalho. `?ordem=prioridade` (crescente), que o exemplo do cenário cita, antes era descartado pelo `validateSearch` (vinha na ordem padrão); agora é uma ordem válida da tabela (Prioridade crescente) e vai à API. Ninguém salvou esse endereço pela tela de antes (o campo só gerava `-prioridade`). `?ordem=-abertaEm` dá a mesma ordem da padrão, com Aberta marcada como decrescente.
2. **Issue #300 não escondida.** A ordem por prioridade é a da API, que hoje segue o nome do enum (ALTA, BAIXA, MEDIA, URGENTE), não a gravidade. A tela só repassa o valor; não reordena no navegador nem muda o rótulo. Comentário em `ORDENS_FILA` e no teste do F19-05; a correção é da #300, fora do F19.
3. **Foco de volta à linha (F19-51).** Com o painel aberto, depois de ordenar ou filtrar pelo cabeçalho, focar o link da linha pelo teclado (Esc) não muda a célula focada da grade (o React Aria só a troca quando o foco num filho vem do ponteiro), e a grade levava o foco de volta ao último cabeçalho usado. O `PainelSolicitacao` passou a focar a linha (`closest('[role="row"]')`), que é o que o cenário pede ("devolve o foco à linha"); o teste antigo do `detalhe.test.tsx` passou a esperar a linha. Destaque: `data-atual` da `Row` (o `Row` não repassa `aria-current`, premissa 10 do F19g).
4. **Filtros de cima no `TabPanel`.** Como nas abas de projetos, contratos e recorrências, tabela e paginação ficam no painel da aba; os filtros de cima também, para o Tab seguir visões → busca → cliente → categoria → "Entrega não lida" → "Colunas" → "Exportar CSV" → tabela (F19-87; o teste parametrizado ganhou `ultimoDeCima`). Texto das abas não escolhidas `text-tinta/80` (axe, como no F19g).
5. **Resumo dos filtros no cabeçalho.** Responsável: "Comigo", "Sem responsável", o nome da pessoa ou "pessoa escolhida" enquanto a equipe carrega; Prioridade e Prazo pelo rótulo. "Limpar filtros" (da tabela) tira os de coluna e os de cima e mantém a visão e a ordem, como antes; a busca passou a usar a guarda do F19h (`buscaAnterior`) para "Limpar filtros" não trazer de volta a busca atrasada.
6. **Tempo real (F19-52).** Nada mudou no mecanismo: o sinal invalida `['solicitacoes']`, e ordem, filtros e página vêm do endereço, as colunas do navegador. O teste abre a conexão de `/api/v1/eventos` na API simulada e manda o sinal.
7. **F19-16 nas outras listas.** Projetos, contratos e recorrências já escondiam o filtro de cliente sem `cliente.ver` desde o F19g/F19h; o F19i acrescentou o teste parametrizado (o filtro não aparece e a aba continua filtrando). Na fila, o cliente fica acima da tabela, e o teste é o da tela.
8. **Fumaça ordena a fila por #.** Clicar no meio do cabeçalho Prazo, que é estreito e tem o funil, acerta o botão do filtro e não ordena; # não tem filtro. O comportamento é o mesmo do cabeçalho Projeto (ordenável e com funil) e está coberto pelo Vitest.

## Fica para depois

- Os painéis de projetos (`PainelProjeto`) e de recorrências (`PainelRecorrencia`) ainda focam o link da linha ao fechar; depois de ordenar ou filtrar pelo cabeçalho com o painel aberto, o foco pode voltar ao cabeçalho (premissa 3). Correção de duas linhas cada, fora do escopo do F19i; sugiro uma issue `melhoria` ou o F19n.
- Novidades: nenhum item (o design deixa a nota da equipe para o F19n).

## Tamanho

Entrada 92,31 kB gzip (92,34 no F19h; teto 97,13): a rota da fila deixou de levar os rótulos do `ORDENS`. `tabela` 23,66 kB gzip.

## Verificado localmente

- `pnpm test` (1140 passaram, 2 pulados: o F19-16 parametrizado não vale em clientes e na fila), `pnpm lint`, `pnpm format:check`, `pnpm build`, `pnpm csp:conferir`, `pnpm tamanho:conferir` e `node scripts/conferir-specs.mjs`.
- Bancada (`bancada`, 10 passaram) e fumaça (`chromium`, 3 passaram) com o Chromium de `/opt/pw-browsers` (config temporária, apagada), API em Release na 5080 e o `docker-compose.dev.yml`, tudo parado no fim.
- A captura `solicitacoes` não foi gerada aqui: o bot gera o arquivo.

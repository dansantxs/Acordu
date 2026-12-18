# F19c — notas do desenvolvedor (etapa 4, 18/12/2026)

API de `ordem` nas cinco listas novas, desempate da fila, `400` em `errors.ordem` e a medição do D9. Cenários F19-06, F19-08, F19-09 e F19-44.

## Premissas (decisões técnicas sem portão)

1. **Onde a ordem é lida.** `OrdemDaLista.Ler(valor, aceitas)` (Application, `Common`) devolve o campo e a direção, ou nula sem valor (a ordem padrão); fora da lista, `ErroDeCampo` em `ordem` (o `400 validacao` de sempre). As listas aceitas ficam em `OrdensDasListagens`, uma por listagem, na ordem das colunas da tela. As interfaces das consultas recebem o texto (`string? ordem`), como a fila já recebia no `FiltroSolicitacoes`, e a consulta lê a ordem antes de qualquer acesso ao banco: assim as rotas `.csv` do F19e e do F19f, que reusam a mesma consulta, recusam do mesmo jeito sem repetir a conferência no endpoint. A mensagem da fila não mudou ("A ordem aceita abertaEm, numero, prioridade ou prazoResolucao (com - para decrescente).").
2. **Comparação exata.** `Nome`, `NOME` ou `--nome` são recusados (`400`), como a fila fazia; só os espaços em volta são ignorados.
3. **Desempate da fila.** Só a `prioridade` (nos dois sentidos) não tinha o número no fim: agora `prioridade, aberta_em DESC, numero DESC`. As outras ordens da fila já terminavam no número (único na empresa) e ficaram como estavam, inclusive os nulos do `prazoResolucao` (no fim no crescente e no começo no decrescente), para os endereços salvos não mudarem de resultado (design §1.2; F19-05).
4. **Direção do Id no desempate.** A spec diz "o empate segue a ordem padrão e, por fim, o Id", sem a direção. Usei o Id crescente em clientes, contratos, projetos e recorrências (nos dois sentidos da ordem), e na auditoria o espelho da padrão: `ocorridoEm` com Id crescente, `-ocorridoEm` (a padrão) com Id decrescente, como era. O cenário pede só que nenhuma linha repita nem suma; o teste confere também o Id crescente no empate total das quatro listas.
5. **Empate de uma ordem pedida pela ordem padrão.** Contratos por `inicio`: depois o nome do cliente e o Id; recorrências por `proximaData`: depois a situação e o Id (a padrão começa pela situação); projetos por `prazo`: depois o nome e o Id.
6. **Auditoria.** A ordem passou a ser aplicada depois da junção com `usuarios` (o `orderby` estava dentro da consulta de junção); o SQL é o mesmo `ORDER BY ocorrido_em DESC, id DESC` na padrão.
7. **Medição (F19-09) na consulta da lista, não pelo HTTP**, como as medições do F16, do F17 e do F18: o que o RNF mede é a leitura no banco, e a pilha HTTP é a mesma em todas as rotas. Primeira página de 50 (o padrão) em cada ordem; páginas fundas (`OFFSET` grande na fila e na auditoria) não foram medidas: o cenário pede cada ordem com e sem filtro, e a navegação da tela é página a página a partir da primeira.
8. **Massa da medição.** "Proporcionais" da spec, escolhidos por mim: 600 clientes (o número do RNF-DES-01 usado no F18), um contrato por cliente (com SLA, vigências e situações variadas), 1.000 projetos, 150 recorrências (por cliente e por etiqueta, uma em cada dez pausadas ou encerradas) e 200 mil registros de auditoria em 12 meses (a retenção da trilha), mais duas empresas com metade e um décimo de tudo. O filtro de cada lista é o de coluna do catálogo (§1.2): fila, status em aberto e prioridade; clientes, etiqueta e responsável; contratos, projetos e recorrências, o cliente; auditoria, período, ação e pessoa.
9. **Sem índice e sem teste de plano.** Nenhuma ordem passou do limite (pior p95: 51 ms), então pelo D9 não entra índice; o teste de plano do `EXPLAIN` só viria junto de um índice.
10. **`openapi/interno.json` e `interno.d.ts`** regerados aqui (o `ordem` como `string` nas cinco rotas, como na fila); o front ainda não usa o parâmetro (F19g).

## Medição (F19-09)

`ACORDU_DESEMPENHO=1 dotnet test tests/Acordu.Infrastructure.IntegrationTests --filter "FullyQualifiedName~DesempenhoOrdemListagensTests"`, 18/12/2026, sessão na nuvem (Linux, 4 vCPU Intel Xeon 2,1 GHz, 15 GB, Postgres 17 em Testcontainers), semeadura em 16 s, 20 medições depois de 2 de aquecimento. p95 em ms, sem filtro / com filtro:

| Lista | padrão | ordens pedidas |
|---|---|---|
| Solicitações (50.000; 2.500 com filtro) | 45 / 17 | `abertaEm` 41 / 15 · `-abertaEm` 44 / 13 · `numero` 9 / 9 · `-numero` 9 / 10 · `prioridade` 43 / 16 · `-prioridade` 51 / 14 · `prazoResolucao` 41 / 14 · `-prazoResolucao` 41 / 13 |
| Clientes (600; 30) | 4 / 3 | `nome` 3 / 3 · `-nome` 3 / 4 |
| Contratos (600; 1) | 4 / 3 | `clienteNome` 5 / 3 · `-clienteNome` 5 / 3 · `inicio` 6 / 3 · `-inicio` 6 / 4 |
| Projetos (1.000; 2) | 6 / 3 | `nome` 5 / 3 · `-nome` 6 / 4 · `prazo` 6 / 3 · `-prazo` 5 / 3 |
| Recorrências (150; 4) | 7 / 5 | `proximaData` 6 / 5 · `-proximaData` 6 / 5 |
| Auditoria (200.000; 2.494) | 21 / 12 | `ocorridoEm` 23 / 14 · `-ocorridoEm` 21 / 17 |

Todas as 56 abaixo de 800 ms. Fica para o orquestrador anotar no registro do design (§4).

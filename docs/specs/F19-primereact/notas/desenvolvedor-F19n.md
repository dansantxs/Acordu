# Notas do desenvolvedor — F19n (conferências do conjunto)

Cenários: F19-83, F19-85, F19-86, F19-89, F19-92, F19-93, F19-94, F19-96, F19-97, F19-98, F19-100 e F19-101. Não troca tela: só web (correções pequenas de acessibilidade, um token, dica do gráfico), CI (tamanho), ajuda e Novidades. Backend intocado.

## O que entrou

- **Passeio da fumaça com dados de verdade** (`e2e/fumaca.e2e.ts`, quatro testes novos, depois dos de hoje e na mesma conta):
  - `e2e/dadosDaFumaca.ts` semeia pela API (login, cliente "Padaria Bom Grão", contato, contrato de banco de horas desde três meses atrás, solicitação, projeto, tarefa com 13h lançadas hoje, recorrência mensal).
  - `Passeio_…`: as seis listagens com linhas (troca de aba, `tabpanel` à vista, "Exportar CSV" baixa `<listagem>-AAAA-MM-DD.csv`); as abas e escolhas das outras telas (Tarefas "Concluídas", Agenda "Por cliente" e "Plano da semana", Relatório "Contrato", ficha do cliente "Contratos", "Tipo de mensagem" da conversa, janela "Nova recorrência"); a página do contrato (o `<canvas>` "Evolução do consumo", só o teclado até "Ver os números" e o link do mês, janela "Ajustar saldo"); o Panorama com os três gráficos e as alternativas, e só o teclado até o link do cliente na alternativa, que abre a ficha. `conferirTela` (CSP + axe) em cada estado.
  - `TemasECouros_…`: com `reducedMotion: 'reduce'` (sem a transição de cor, o axe mede as cores finais). Troca tema e couro pelo menu do usuário; o desenho do gráfico do contrato muda a cada troca, sem recarregar (marca em `window`). Depois, nas seis combinações: as seis listagens, o menu de filtro "Prioridade" e "Colunas" abertos na fila, o Panorama e o contrato com as alternativas abertas, sempre com CSP e axe.
  - `Tamanho_…` (F19-96 a 98, no navegador): navegando pela lateral, Hoje e Tarefas não pedem `tabela-*.js` nem `graficos-*.js`; as seis listagens pedem `tabela` uma vez só; o Panorama pede `graficos`; `/portal` e `/operacao` (contexto sem sessão) não pedem nenhum dos dois.
  - `AreaDeOperacao_…`: a área de operação com a API simulada (`page.route`, a fumaça não tem `Operacao__Operadores`), lista, troca de aba, axe, CSP, sem tabela nem gráficos.
  - `e2e/conferencias.ts`: a falha do axe passa a dizer a página e a mensagem (no contraste, as cores e a razão). Só a mensagem; o que é conferido não mudou.
- **O axe achou um contraste real**: o selo verde ("Ativo", "Resolvida", "Concluída"…, `bg-verde-suave text-verde`) no tema claro tinha 4,22:1. `--verde` claro foi de `#4e7a3a` para `#487236` (4,72:1 sobre `--verde-suave`, 5,30:1 sobre `--superficie`; nos gráficos é só marca). Escuro e couros não mudam (o verde não é do couro). Pedido de capturas em `.github/ajuda-request` (as que têm selo verde mudam de leve).
- **Contraste calculado pelos tokens** (`src/testes/tokensEContraste.test.ts`, F19-85 e F19-86): lê `tokens.css` e `estilos.css` do disco (o Vitest roda com `css: false`, e o `?raw` de CSS vem vazio), resolve as variáveis de cada uma das seis combinações como o navegador (`:root`, tema, couro, couro + tema escuro, na ordem do arquivo) e confere: todo papel de `shared/graficos/cores.ts` aponta para uma variável `#rrggbb`; texto e eixos ≥ 4,5:1 e marcas (séries, 80%, 100%, destaque, `atencao`, `passou`) ≥ 3:1 contra `--superficie`; a dica (superfície sobre tinta) e a alternativa em texto (`--acento-texto`, `--suave`, `--vermelho`, `--tinta`) ≥ 4,5:1; e cada selo `bg-<tom>-suave text-<tom>[-texto]` achado no código ≥ 4,5:1. Do lado F19-85: os invólucros `shared/tabela` e `shared/graficos` não escrevem cor (hex, `rgb`, `white`/`black`, `bg-[…]`), fonte nem raio fora dos tokens; a tabela usa as classes das listas não trocadas (cabeçalho, linha, borda) e o anel de foco e o *popover* de `shared/ui`.
  - Números do cálculo (contra `--superficie`), pior caso por papel: claro `ambar`/`atencao`/`serie3`/`marca80` 3,51; `eixo` 5,66; `serie1` 4,76 a 7,78; `verde` 5,30; `vermelho` (`passou`, `marca100`) 6,27; escuro, tudo ≥ 5,68. `grade` (1,29 a 1,45) fica fora da exigência: é só fio de fundo, a informação está nos rótulos do eixo. O risco R8 (âmbar abaixo de 3:1) não aconteceu, nenhum token do gráfico mudou.
- **Gráfico pelos tokens também na dica, na fonte e no raio** (F19-85): `lerMedidas()` em `cores.ts` (raio = metade de `--raio`; fonte = a do `<html>` a 0,75 rem). A dica do Chart.js deixou o preto e o branco padrão dele: fundo `--tinta`, texto `--superficie`, raio e fonte dos tokens; as barras têm o raio. Relidos com as cores (troca de tema ou couro).
- **Abas das outras telas** (pendência 1): o `text-suave` da aba não escolhida sobre o fundo da `TabList` não chegava a 4,5:1 → `text-tinta/80`, como nas listagens (Tarefas, Agenda, Relatório de horas, ficha do cliente, conversa, janela da recorrência, ajuste do contrato, área de operação). E cada `Tabs` ganhou o `TabPanel` com `key` em volta do que a aba troca (Tarefas, Agenda "Vista", Relatório, área de operação; a ficha já tinha).
- **Painéis de projetos e recorrências** (pendência 2): ao fechar, o foco volta à linha da grade (`closest('[role="row"]')`), depois da navegação, como o da fila. Testes `PainelProjeto_EscDepoisDeOrdenarPeloCabecalho_FocoVoltaALinhaDaGrade` e `PainelRecorrencia_…` (falham sem a correção).
- **`TabPanel` das listagens** (pendência 3): `key` no painel de projetos, contratos, recorrências e fila. Teste `Listagem_TrocarDeAba_AriaControlsDaAbaEscolhidaTemOPainel` em `listagensTrocadas.test.tsx` (falhava nas quatro antes).
- **Tamanho** (`scripts/conferir-tamanho.mjs`, F19-96 a 98): confere também que `tabela` e `graficos` saem num arquivo só cada, e que cada rota de `comTabela` (as seis listagens) alcança a tabela e cada uma de `comGraficos` (Panorama, página do contrato) os gráficos: a lista de "quem usa" deixa de poder ficar velha sem a CI ver. Testes novos em `conferir-tamanho.test.mjs`.
- **Ajuda** (F19-100): conferida contra as telas; as seções das seis listagens, do contrato e do Panorama já explicavam quase tudo. Faltava na auditoria (Configurações): "só neste navegador", "Restaurar colunas", o limite de 10.000 linhas e a dica do teclado; entraram. Teste `Ajuda_Secao_%s_…` por seção.
- **Novidades** (F19-101): item da equipe "Listas em tabela e gráficos" (22/12/2026), sem item no portal, sem nome do fornecedor. Teste `Novidades_DepoisDoF19_…`.
- Convenções §4 (abas em qualquer tela, painéis, dica do gráfico, tamanho) e §6 (o passeio com dados).

## Premissas

1. **"Agrupar por" da agenda virou `RadioGroup`.** Era um segundo `Tabs` sem painel: ele não troca um conteúdo, reagrupa o mesmo. Com `Tabs` precisaria de um painel por agrupamento dentro do painel da vista. Mesma aparência (mesmas classes), papel `radio`. O teste de hoje em `features/agenda/agenda.test.tsx` buscava `tab` "Por cliente" e passou a buscar `radio` (teste do desenvolvedor de outro marco, não de aceite).
2. **Relatório de horas**: o `Tabs` passou a envolver a linha de filtros (a `TabList` fica nela) e o resultado no `TabPanel`, para o `aria-controls` ter alvo sem mudar a tela.
3. **Portal fora**: `features/portal/ListaPortal` tem o mesmo `text-suave` na aba; o portal "fica como está" no F19 (spec, fora de escopo), e a fumaça não o percorre com dados. Fica como seguimento (um PR pequeno: a mesma troca de classe).
4. **Espessura das linhas e tracejado das marcas** do gráfico (2 e 6/4 unidades do `<canvas>`) ficam fixos: são medidas do desenho, não do tema, e não há token de espessura. O teste do F19-85 não olha `lineWidth` nem `setLineDash` (confere cor, fonte e raio escritos nos invólucros).
5. **`grade` sem exigência de contraste** (premissa do cálculo acima). Se o Daniel quiser a grade a 3:1, é um token novo (`--grade`), não esta.
6. **Fumaça encadeada**: os testes novos usam a conta do primeiro teste e os dados do `Passeio_` (variável do arquivo, como a `conta` de hoje; o arquivo já é serial). Rodá-los soltos com `-g` exige incluir o "cria a conta" e o `Passeio_`.
7. **O verde**: o menor escurecimento que passa com folga (4,72:1). O âmbar e o acento dos selos já usam o tom `-texto` e passam; o vermelho passa direto.

## Conferência manual do Daniel (não feita por agente; resultado não inventado)

| Roteiro | Cenários que dependem | Como |
|---|---|---|
| M1. NVDA no Firefox e VoiceOver no Safari, tabelas | F19-89 (e F19-90, F19-91 conferidos por teste; R1b da auditoria) | Abrir `/solicitacoes`; Tab até a tabela: ouvir "Solicitações, tabela" (ou grade) e os cabeçalhos como cabeçalhos de coluna. Ordenar por Prazo (Enter): ouvir "crescente", de novo "decrescente". Na auditoria, Enter em "Detalhes": ouvir "expandido" e, na linha de baixo, "Detalhes: …". |
| M2. NVDA e VoiceOver, gráficos | F19-92 | No Panorama e na página de um contrato de banco de horas: chegar ao gráfico e ouvir o nome ("Evolução do consumo", "Consumo dos contratos este mês"), não "imagem" sem nome; abrir "Ver os números" e ler a tabela com os números e o "passou do contratado". |
| M3. Firefox e Safari, console | F19-83 | Depois do deploy, com o console aberto: abrir as seis listagens, ordenar, abrir um filtro e "Colunas", exportar, abrir o Panorama e um contrato, trocar tema e couro. Nenhuma linha "Content-Security-Policy" no console e nenhum estilo faltando (tabela sem borda, *popover* sem fundo). |
| M4. Lado a lado | F19-85, F19-86 | Uma listagem trocada (Projetos) ao lado de uma não trocada (Tarefas) em cada combinação de tema e couro: mesma fonte, cor de cabeçalho, borda e raio; o anel de foco igual ao de um botão. O gráfico com as cores do couro. |
| M5. CSV no Excel em português e no LibreOffice | F19-29, F19-30 (do F19e/F19f; repetido aqui por ser a última passagem) | Exportar Clientes com um cliente "São João; Ltda" e uma etiqueta "=1+1": abrir no Excel (pt-BR) com duplo clique e no LibreOffice (UTF-8, `;`): acentos certos, cada campo na sua coluna, o "=1+1" como texto. |

## Tamanho (build deste PR)

- Entrada: 92,42 kB gzip (zlib; base 92,13, teto 97,13). `tabela`: 23,71 kB; `graficos`: 60,32 kB. `pnpm tamanho:conferir` ok, com as conferências novas.

## Fica para depois

- Abas do portal (`ListaPortal`) com `text-tinta/80` e painel: premissa 3.
- Capturas: o bot refaz as que têm selo verde, pelo `.github/ajuda-request`.

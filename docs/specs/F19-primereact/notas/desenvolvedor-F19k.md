# Notas do desenvolvedor — F19k (Panorama em gráficos)

Cenários: F19-65 a F19-72. Só web, ajuda e documentos; a API não muda (os gráficos usam o que o `GET /dashboard` já devolve).

## O que entrou

- `TelaPanorama`: "Horas no período" com dois gráficos de barras horizontais (faturável × não faturável; horas faturáveis por cliente, na ordem da API) e "Contratos este mês" com o consumo de cada contrato (percentual, na ordem da API: maior primeiro, sem franquia no fim). A frase do total ("X apontadas: Y faturáveis e Z não faturáveis") continua acima dos gráficos. Fila, SLA e Tarefas não mudaram (F19-72). As barras desenhadas à mão (`Barra`, `role="meter"`) saíram; o comentário da decisão 6 do F6 passou a citar o ADR 0019.
- O `Grafico` é carregado com `lazy()` (convenções §4, "Gráficos"), com "Carregando o gráfico…" enquanto o arquivo `graficos` baixa; sem horas (total zero) ou sem contrato, nenhum gráfico é montado e o arquivo nem é pedido (F19-69).
- Escolher um cliente na barra abre a ficha (`/clientes/$id`); na alternativa em texto, o nome do cliente é o link (F19-66). O mesmo no consumo: a barra e o link abrem o contrato.
- Abas do período: o erro do intervalo e os blocos ficam no `TabPanel` (como no F19g a F19j), e as abas sem o `text-suave` sobre `bg-trilho` (`text-tinta/80`). O `TabPanel` leva `key={modo}`: sem ela, trocar de aba deixava o painel com o `id` da aba anterior e o `aria-controls` da aba escolhida sem alvo (o axe acusou `aria-valid-attr-value` na fumaça). Convenção §4, "tabela de listagem", parte do F19k.
- `Grafico` (aditivo; a bancada e os testes do F19a continuam iguais): `tons` por barra (papéis novos `atencao` e `passou` em `cores.ts`, `--ambar` e `--vermelho`), valor `null` (item sem barra, "—" na alternativa), `subrotulos` (segunda linha do rótulo no eixo), `eixo` (`min` e `maxSugerido` do eixo dos valores), `nomeDosItens`, `rotuloNaAlternativa` e `colunas` na alternativa; cursor de mão sobre a barra clicável (pelo CSSOM); sem animação com `prefers-reduced-motion: reduce`; `marcas` padrão constante (um `[]` novo a cada render recriava o gráfico); chave da linha da alternativa pelo índice (dois contratos do mesmo cliente têm o mesmo rótulo).
- Testes: `src/testes/chartjsFalso.ts` (Chart.js falso que registra a configuração por nome do gráfico), ligado em todos os testes por `preparar.ts`; o `Grafico.test.tsx` continua com o seu `vi.mock` (o do arquivo vale sobre o do `preparar.ts`). Oito testes novos no `panorama.test.tsx` (um por cenário, dois no F19-70) e dois no `Grafico.test.tsx`. O teste antigo "mostra os blocos do período…" trocou a régua (`meter`) pelo gráfico.
- Fumaça: teste novo `Panorama_ContaNovaESimulada_GraficosEAlternativasSemViolacaoDeCspNemDeAxe`, separado do primeiro (que já passava de 25 s com o tempo padrão de 30 s; com o Panorama dentro, estourava o tempo às vezes no axe). A conta nova abre o Panorama sem gráfico ("Nenhum contrato ativo."); depois o `GET /dashboard` é simulado (`page.route`) com horas e três contratos (130%, 86% e um sem franquia), os três gráficos e as três alternativas abertas passam pela CSP e pelo axe, e de novo depois de trocar para "Mês passado".
- Ajuda do Panorama: passos dos dois blocos em gráfico, "Ver os números" e a dica do período sem horas. A receita da captura `panorama` espera o gráfico do consumo (baixa sob demanda); pedido em `.github/ajuda-request`, só dela.
- Convenções §4 ("Gráficos" e "tabela de listagem") e estrutura do repositório (F19k).

## Premissas

1. **Consumo em percentual, não em horas.** O `percentual` do dashboard é sobre o contratado (franquia + ajustes do mês, `CalculoConsumo`), não sobre `franquiaMinutos`. Um gráfico em horas com as marcas em 80% e 100% da franquia discordaria do percentual e da cor quando há ajuste. O eixo é o percentual (de 0 a pelo menos 100, para as marcas caberem), as marcas são traços globais em 80 e 100, e as horas vão na segunda linha do rótulo ("13h de 10h · 130% (passou do contratado)") e na alternativa (Consumido, Franquia, Consumo).
2. **Contrato sem franquia "só com o consumido".** Fica no eixo, sem barra (valor `null`), com o consumido na segunda linha do rótulo; na alternativa, Franquia "sem franquia" e Consumo "—". As marcas só aparecem se algum contrato tem percentual.
3. **"Passou" acima de 100, cor a partir de 100.** A cor segue a régua de hoje (vermelho a partir de 100%, âmbar a partir de 80%); o texto "(passou do contratado)" só acima de 100, como o cenário diz. "Contratado" em vez de "franquia" porque o percentual inclui os ajustes e vale também para o banco de horas.
4. **Gráficos de horas em horas.** Os valores vão ao Chart.js em horas (minutos / 60), para o eixo ter números redondos; a dica, o eixo e a alternativa voltam a minutos inteiros por `formatarDuracao(Math.round(h * 60))`, os mesmos números de hoje.
5. **Faturável × não faturável em duas barras de uma série**, com a mesma cor (o rótulo diz qual é qual); sem legenda.
6. **Teclado (F19-66).** A ação pelo teclado é o link do cliente na alternativa em texto (ADR 0019, item 7: toda ação do gráfico também por link na alternativa); o `<canvas>` não recebe foco.
7. **Altura do gráfico horizontal.** Cresce com os itens (em `rem`, pelo CSSOM, sem `px` em `style`), para muitos contratos não espremerem as barras; o vertical continua com 16 rem.
8. **Fumaça com o painel simulado.** Uma conta nova não tem horas nem contratos; criar cliente, contrato e apontamento pela tela só para isso alongaria a fumaça. A simulação vale só para a tela (`page.route`), e o primeiro carregamento, com a API de verdade, confere o caso sem dados.

## Tamanho

- Entrada `index-*.js`: 302,91 kB, **92,39 kB gzip** (zlib nível 6; base 92,13, teto 97,13; 92,41 num build anterior da mesma árvore, o nome do arquivo muda o gzip). O F19j deixou 92,34.
- `graficos` passa a existir no build de produção: **174,59 kB, 60,22 kB gzip** (zlib; o relatório do Vite mostra 60,87 kB). Baixado só pelo Panorama (sob demanda); `pnpm tamanho:conferir` ok (nenhuma das origens de `semTabelaNemGraficos` e `semGraficos` o alcança).
- `panorama-*.js`: 10,35 kB, 3,69 kB gzip (relatório do Vite).
- `pnpm csp:conferir`: `index.html` 1 script e 2 estilos; `bancada.html` 0 e 2 (o Chart.js não cria `<style>`).

## Fica para depois

- **Abas das outras telas com o mesmo `TabPanel` de `id` variável** (projetos, contratos, recorrências, a fila): pelo mesmo motivo do item das abas acima, trocar de aba deve deixar o `aria-controls` sem alvo. A fumaça não troca de aba nessas telas, por isso não acusou. Correção de uma linha em cada (`key={id}`); sugiro o F19n, que já passa o axe nas telas com abas.
- Comparação lado a lado nos dois temas e três couros, NVDA e VoiceOver no Panorama (F19-85, F19-86, F19-92, F19-93) e o teste de contraste dos papéis de `cores.ts` (inclusive `atencao` e `passou`): F19n.
- Novidades: nenhum item (o design deixa a nota da equipe para o F19n).

## Como rodei

- `pnpm test`, `pnpm lint`, `pnpm format:check`, `pnpm build`, `pnpm csp:conferir`, `pnpm tamanho:conferir` em `apps/web`; `node scripts/conferir-specs.mjs` na raiz.
- Bancada e fumaça com o Chromium de `/opt/pw-browsers` (config temporária, apagada), API em Release na 5080 e o `docker-compose.dev.yml`: 14 passaram, duas vezes seguidas (com a API reiniciada entre elas: o limite de cadastros por rede barra a terceira conta seguida). Tudo parado no fim.
- A captura `panorama` não foi gerada aqui: o bot gera o arquivo.

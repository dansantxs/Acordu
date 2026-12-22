# Notas do desenvolvedor — F19m (evolução do consumo na página do contrato)

Cenários: F19-73, F19-74, F19-75, F19-77, F19-78 e F19-79. Só web, ajuda e documentos; a API é a do F19l (`GET /contratos/{id}/evolucao?ate=yyyy-MM`), sem mudança. F19-76, F19-80 e F19-104 são da rota: a tela só desenha o que ela devolve (`meses: []` → "Nenhum mês da vigência até …", sem gráfico; `404` do contrato → a página de erro de hoje, antes de qualquer gráfico).

## O que entrou

- `features/contratos/EvolucaoConsumo.tsx` (export padrão, carregado com `lazy()` pela `PaginaContrato`, com "Carregando o gráfico…" no `Suspense`): seção "Evolução do consumo (12 meses até <mês aberto>)" entre a régua do mês e o SLA. Um gráfico vertical pelo `Grafico` de `shared/graficos`, cores só de `cores.ts` (séries `serie1`/`serie2` e o papel `passou`), alternativa em texto "Ver os números" do invólucro.
- `consultaEvolucao(id, ate)` em `consultas.ts`, chave `['contratos', id, 'evolucao', ate]` (design, linha "Gráficos"), `ate` = o mês aberto (`?mes=` ou o corrente no fuso da empresa), com `keepPreviousData` (trocar de mês não pisca).
- `Regua` (e a `Barra`) saíram para `features/contratos/Regua.tsx`; a ficha do cliente importa de lá. A ficha (`src/routes/_app/clientes/$id.tsx`) entrou em `semGraficos` do `tamanho.json`: o `conferir-tamanho` segue também as importações sob demanda das partes que não são a entrada, então, com a régua dentro da `PaginaContrato`, a ficha passaria a "alcançar" o arquivo `graficos` pela `lazy()` da página.
- F19-79: o `atualizar` de `features/apontamentos/Apontamentos.tsx` (lançar, editar, excluir) e o do cronômetro (parar, descartar) passam a invalidar `contratos`. Antes, só o ajuste de saldo e as ações do contrato invalidavam: editar ou excluir horas na própria página do contrato deixava a régua com o número velho (o texto da exclusão já dizia "saem das horas e do saldo do contrato"). Agora a régua e o gráfico mudam juntos.
- Ajuda: dois passos novos em "Contratos" (o que o gráfico mostra por tipo, o "passou", escolher o mês pelo gráfico ou pelo link de "Ver os números"); legenda da captura `contrato`. A receita da captura `contrato` espera o gráfico (`img` "Evolução do consumo"), que baixa sob demanda; pedido em `.github/ajuda-request`, só dela.
- Convenções §4 ("Gráficos", parte do F19m) e estrutura do repositório (F19m).

## Premissas

1. **Forma por tipo, pelo que a rota devolve.** `BANCO_HORAS` com saldo em algum mês → "Consumido no mês" e "Saldo no fim do mês" (o `saldoMinutos` de cada mês, que já é o acumulado até o fim dele ou até hoje). `MENSAL_FIXO` com franquia em algum mês → "Consumido" e "Contratado". O resto (avulso, mensal sem franquia) → só "Consumido". Nenhuma conta de consumo no front além da soma do contratado.
2. **Contratado = franquia + ajustes do mês**, como diz o F19-73 e como o percentual do `CalculoConsumo` (nota do F19k, premissa 3). O excedente do F19-77 é sobre esse contratado. A régua do mês continua dizendo "Excedente" sobre a franquia, como hoje (o mensal fixo não recebe ajuste pela tela: `POST .../ajustes` é só banco de horas, então os dois coincidem na prática).
3. **"Passou" em três lugares, nunca só pela cor:** a barra em vermelho (`tons: 'passou'`; no mensal a do consumido, no banco a do saldo), a segunda linha do rótulo do eixo ("passou") e a coluna "Situação" da alternativa: "passou do contratado em 2h30" ou "passou do contratado: saldo negativo de −3h15"; os outros meses dizem "dentro do contratado". Horas e minutos pelo `formatarDuracao` de sempre (minutos inteiros da API; o gráfico recebe horas e volta a minutos com `Math.round`, como no Panorama, premissa 4 do F19k). Não usei o `destaque` do invólucro: ele marca um índice só, e pode haver vários meses que passaram.
4. **Escolher um mês (F19-78)**: o clique ou toque na barra navega para `?mes=` daquele mês; pelo teclado, cada mês da alternativa é um `Link` para o mesmo endereço (ADR 0019, item 7; o `<canvas>` não recebe foco, como no Panorama, premissa 6 do F19k). O mês corrente fica fora do endereço, como já faziam as setas da régua (`paraMes`). Como o gráfico vai "até o mês aberto", escolher um mês também desloca a janela para terminar nele: é o que os cenários F19-73 e F19-78 pedem juntos.
5. **Rótulo do eixo curto** ("jan/26", pelo `Intl` em pt-BR); a alternativa usa o nome inteiro do mês (`nomeDoMes`), que é também o nome do link.
6. **F19-79 e o tempo real.** O que a pessoa faz na mesma aba (horas na página do contrato, cronômetro, ajuste de saldo, ações do contrato) atualiza o gráfico na hora. Horas lançadas por outra pessoa chegam pelo sinal `tarefa` (o apontamento sinaliza a tarefa, `ColetorSinais`), que não invalida `contratos`: nem a régua nem o gráfico mudam até a próxima busca (ao voltar à aba, depois de 30 s). Mantive assim, "como a régua": ligar o sinal `tarefa` a `contratos` refaria toda consulta de contrato aberta a cada mudança de tarefa de qualquer pessoa; se o Daniel quiser, é um PR pequeno com o sinal próprio no `ColetorSinais`.

## Testes

- `src/features/contratos/evolucao.test.tsx`: oito testes, um por cenário (F19-75 com `it.each` para avulso e mensal sem franquia; F19-77 com um para o mensal e um para o banco de horas). Conferem a configuração que o invólucro montou (`graficoNaTela`), as cores pelos tokens fixados, o `?ate=` pedido, as linhas da alternativa e o endereço depois do clique e do Enter no link. O F19-79 edita e exclui um apontamento nas horas do mês e registra um ajuste; conferi que ele falha sem a invalidação nova.
- `contratos.test.tsx`: a API simulada ganhou a rota da evolução (vazia), para as páginas dos testes de hoje não darem erro de rota.

## Tamanho

- Entrada `index-*.js`: 302,88 kB, **92,39 kB gzip** (zlib; base 92,13, teto 97,13), igual ao F19k.
- `graficos`: 174,60 kB, 60,22 kB gzip; `EvolucaoConsumo-*.js`: 2,86 kB, 1,37 kB gzip (relatório do Vite). `pnpm tamanho:conferir` ok, com a ficha em `semGraficos`.
- `pnpm csp:conferir`: `index.html` 1 script e 2 estilos; `bancada.html` 0 e 2.

## Fica para depois

- Fumaça e axe da página do contrato com o gráfico, leitor de tela e contraste: F19n (o passeio completo com os dois gráficos), como o design divide.
- Novidades: nenhum item (o design deixa a nota da equipe para o F19n).
- A captura `contrato` não foi gerada aqui: o bot gera o arquivo.

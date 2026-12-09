# Desenvolvedor — F16f (tela do relatório de horas)

## O que entrou

- Web: `features/relatorios` (`consultas.ts`, `TelaRelatorioHoras.tsx`) e a rota `src/routes/_app/relatorios/horas.tsx` (`validateSearch` com `de`, `ate`, `agrupamento`, `cliente`, `etiqueta`, `responsavel`). Chave `['relatorios', 'horas', parâmetros]`.
- Menu: "Relatório de horas" no grupo Acompanhamento, depois de Panorama, com `apontamento.ver` (`navegacao.ts`; `CaminhoNavegacao` ganhou `/relatorios/horas`).
- Panorama: "Ver relatório" no bloco "Horas no período", com o `de`/`ate` do `intervalo()` do Panorama, só com `apontamento.ver`.
- Exportação: `baixarRelatorioHorasCsv` (`parseAs: 'blob'`, Bearer do cliente, `<a download>` temporário, nome `horas-{de}-a-{ate}.csv` montado no front). Erro vai para `avisarErro`, sem arquivo.
- Ajuda: seção "Relatório de horas" (`relatorio-horas`, `apontamento.ver`, com a captura) e um passo na seção do Panorama sobre o atalho. Nota de Novidades da equipe de 09/12.
- Captura: `relatorio-horas` em `CAPTURAS`, receita em `ajuda/capturas.captura.ts` e o pedido `.github/ajuda-request`.
- Docs: estrutura do repositório (`features/relatorios`, §6), convenções §4 (onde está o download), coluna Teste da spec (F16-41, F16-52 a F16-58 e a parte da tela do F16-22).

## Premissas (decisões técnicas)

1. **Período sempre explícito na API.** A tela manda `de` e `ate` mesmo no padrão (mês corrente no fuso da empresa, como o `intervalo()` do Panorama; só um dos dois completa o outro com o mês corrente, como a API). Assim a chave da consulta, o contexto da página e o nome do arquivo usam as mesmas datas da resposta.
2. **Agrupamento no endereço em minúsculas** (`cliente`, `contrato`), `pessoa` omitido; vai para a API em maiúsculas. Valor desconhecido no endereço vira o padrão (não chega ao `400`).
3. **Filtros sem `cliente.ver` (F16-56).** Além de não aparecerem, os filtros que vierem no endereço não vão para a API: a pessoa não veria o filtro nem teria como tirá-lo. As consultas de etiquetas e da equipe também não saem sem `cliente.ver`.
4. **Período escolhido por dois campos de data** (De e Até, `<input type="date">`, como o intervalo do Panorama) e um "Este mês" quando o período não é o mês corrente. Erro de período (`errors.de`/`errors.ate`) aparece no campo (`aria-invalid` e `aria-describedby`).
5. **Tabela** com `caption` (só para leitor de tela), `th scope="col"` e `th scope="row"`, total no `tfoot`. Tempos por `formatarDuracao` (o saldo negativo sai como `−1h`).
6. **Comparação (D4).** Colunas extras só quando `comparacaoVisivel`: Comparação ("Mês de out/26" ou "Saldo até 06/10", o "é do mês" do F16-22), Contratado, Consumido, Saldo, Uso e Situação. Uma comparação fica na linha; com mais de uma, a linha diz "por mês, abaixo" e "Passou em set/26" (ou "Dentro"), e cada mês vem numa sublinha logo abaixo, com o mês no cabeçalho da linha e as colunas de horas vazias. Sem comparação (AVULSO, sem franquia, "Sem contrato"): "—".
7. **Destaque do que passou (F16-54) não só por cor:** borda vermelha à esquerda e fundo suave na linha (e na sublinha do mês que passou), o texto "Passou" na Situação e o saldo negativo em vermelho e negrito. `data-passou` marca a linha para os testes.
8. **Rótulos das linhas:** pessoa pelo nome; cliente pelo nome ou "Sem cliente"; contrato como "Cliente" + "Mensal fixo, desde 01/01" (tipo de `TIPO_CONTRATO` e início da vigência), "Cliente" + "Sem contrato", ou "Sem cliente".
9. **Estado vazio (F16-58):** "Nenhuma hora no período", com o período (e "com estes filtros" quando há filtro) e a frase de que a exportação continua disponível com os totais em zero; o botão "Exportar CSV" fica no cabeçalho da página e nunca é desabilitado por falta de linhas. Não é `grava` (só lê), então segue ativo na empresa só leitura (F16-42).
10. **Revogar a URL do blob** 1 s depois do clique, não no mesmo instante: o Firefox e o Safari ainda leem a URL logo depois do clique.
11. **Sem `apontamento.ver` pelo endereço:** a tela explica ("Sem acesso às horas") e não chama a API, como a tela Horas.
12. **Portal (F16-41):** nada muda no portal. O teste do front confere a navegação do portal sem relatório, o extrato só com o que a API manda e o contato que abre `/relatorios/horas` voltando para `/portal` sem chamar a rota; o filtro dos três tipos de apontamento é da API e já tem teste (`PortalTests.ContratosEExtrato_TotalConferivelLinhaALinha`, `ConsultaExtratoPortalTests`), citado na coluna Teste.
13. **Receita da captura:** agrupada por contrato, nos últimos 40 dias (as horas da demonstração caem no mês corrente e no anterior, conforme o dia), pronta quando a tabela aparece.

## Pendências

- Captura `public/ajuda/relatorio-horas.webp`: só o bot gera (workflow Ajuda, precisa da API, do Postgres, do Mailpit e do Chromium). Até o bot commitar o arquivo, o teste `capturas.test.ts › toda captura listada tem o arquivo gerado pelo bot` falha (como no F14q).
- Conferência manual do download no Chrome, no Firefox e no Safari do celular, com a CSP de produção (design §3).

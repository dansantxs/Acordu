# Notas do testador — F15k (etapa 5)

Cenários F15-71, F15-72, F15-76, F15-77, F15-79, F15-107 (design D10, D16).

## Conferido (verifica o "então")
- F15-71: Api (ordem do mais novo, motivo, resumo, paginação, detalhe, anexo), Application e web (item na capa com a contagem e o nome acessível, zero sem número, releitura no foco sem polling, lista com o motivo, vazio).
- F15-72: Api (as cinco rotas 403 `sem-permissao` ao Leitor, nada muda; `/auth/eu` sem a permissão), Application (permissão antes da consulta e antes do item) e web (sem a permissão o item some e o resumo não é pedido; 403 da lista vira alerta).
- F15-76: Api (204, item, anexos no banco e no storage, outro item intacto, nada ao remetente, trilha só com o motivo), Application, integração (versão), 409 mapeado, 404 depois em detalhe, anexo e descarte, 422 na empresa só leitura.
- F15-77, F15-107: Api pelo diário (30 dias ±1 min, VENCIDA e CANCELADA), integração do expurgo, arquitetura.
- F15-79: Api (conta e sessão de link, 403 nas cinco rotas), integração (contexto do contato vazio).
- Casos obrigatórios: 403 (Leitor e contato), 404 de outro tenant (lista, resumo, detalhe, anexo, descarte, sem tocar o item de B), 409 na corrida (Api concorrente, integração determinística, mapeamento) e 404 depois, `If-Match` não se aplica (D10).

## Acrescentado (Api `RotasTriagemEmailTests`)
- `Listar_PaginacaoInvalida_NormalizadaOuRecusada` (dado inválido: 0, 1000, negativos normalizados; texto dá 400).
- `ContratoDoPortal_SemRotaNemSchemaDaTriagem` (portal sem item interno).
- `Diario_ItemsCom29E31Dias_SaiSoOQueTem31` e `Diario_EmpresaSoLeituraComItemDe29Dias_Fica` (bordas do expurgo, 29 × 30 dias).

## Observações para o PR
- O 409 pela rota é provado de forma determinística só na integração e no mapeamento; no Api a corrida é real (quatro DELETE) e aceita 409 ou 404 para quem chega depois.
- A coluna Teste dos demais cenários da triagem (F15-73 a F15-75, F15-78, F15-80 a F15-84, F15-99 a F15-106) fica para o F15l e o F15m.

## Rodada 1
- Mudou só o comentário XML do diário e o texto da nota "Triagem dos e-mails" (`notas.ts`). Nenhum cenário perdeu cobertura, a coluna Teste segue certa; nenhum teste confere o texto da nota. `pnpm test` (795 verdes), `conferir-specs.mjs` ok e `RotasTriagemEmailTests` (27) verdes.

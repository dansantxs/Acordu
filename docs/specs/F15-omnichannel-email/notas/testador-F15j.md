# Notas do testador — F15j (etapa 5)

Cenários F15-33 a F15-36, F15-38, F15-39, F15-46 (design D3, D10, D13, D14, D15).

## Conferido (verifica o "então")
- Api `RespostaPorEmailTests`: colega (autor, canal, avisos só ao C1, PROPRIAS sem ver), triagem com a solicitação respondida (outro cliente, desconhecido, contato e cliente inativos, fail), encerrada cancelada/fechada/colega (nada entra, nova em continuação, contato e aviso de quem respondeu), empresa não liberada, anexos recusados (nota INTERNA, aviso sem link, só a quem respondeu), citação Gmail/Outlook/HTML com assinatura, só citação.
- Application: ordem quem responde, vazia, encerrada, entra; citação; recusados; colega. Domínio, integração (relido por tenant, recusados só na empresa do contexto) e `CitacaoDaRespostaTests`.
- Removidos do F15i (colega, outro cliente, fail, contato inativo, cliente inativo, cancelada/fechada, corpo vazio, From múltiplo, recusados): todos têm teste do comportamento novo. Faltava, e foi escrito, o cruzamento entre ordens (não contato com resposta vazia ou em encerrada) e o From múltiplo no Api.

## Acrescentado
- Api `Responder_NaoContatoComRespostaVaziaEncerradaOuVariosFrom_TriagemSemAbrirOutraNemIgnorar` (vazia, encerrada, dois endereços no From: triagem com a solicitação respondida, sem mensagem, sem outra solicitação, nada respondido).
- Api `Portal_RespostaComAnexoRecusado_NotaDoSistemaECitacaoNuncaAparecem` (portal sem item interno: só a mensagem com o texto novo, sem a nota nem a citação).
- Application `ReceberAsync_RespostaVaziaOuAEncerradaDeQuemNaoEContato_TriagemSemIgnorarNemAbrirOutra`.

## Resultado
`dotnet test` da suíte inteira e `node scripts/conferir-specs.mjs`: ver o bloco de status.

## Observações para o PR
- Resposta intercalada perde o que vem depois da primeira citação (limitação aceita, D13).
- Sem rota nova: 403/404/409 de API não se aplicam; isolamento por tenant está na integração (`RecusadosAsync`, item de triagem) e por cliente na triagem do outro cliente.

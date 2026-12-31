# F23a — testador

Parecer: aprovado com ressalvas. Nenhum defeito encontrado; `src/` não mudou (`git diff --stat -- src` vazio antes e depois).

## Conferido

Os 28 cenários da linha F23a do design §3 têm teste que verifica o "então". Acrescentado (`TrocaDeContatoAceiteTests`):

- F23-64: a linha da solicitação inteira no banco, menos contato e data da troca, com responsável e contrato, nos cinco status.
- F23-68 e F23-73: corpo da resposta inteiro (menos `traceId`) igual ao do inexistente.
- F23-81 e F23-83: link aberto e não aberto, todas as leituras da sessão, e entrega sem leitura registrada (link e conta).
- F23-85: anexo de nota interna dá 404 ao novo; a lista dele não fala da troca.
- Link gerado à mão com a troca gravando antes: espera e vale.
- Troca contra inativar contato, anonimizar e inativar cliente (do antigo, com link), nas duas ordens: sem 500 nem impasse, sem link que abra.
- F23-77 sem anexo (parâmetro novo em `ResponderETrocar_TrocaGravaAntesEmEspera...`).

## Mutações (todas desfeitas)

Cada uma derrubou ao menos um teste das classes da troca e de `ValorDeVersaoMaisNovaTests`: troca sem revogar links; trava sem `FOR NO KEY UPDATE`; aviso sem reler o contato; decidir sem reler o acesso; "mesmo contato" sem sair antes; aceitar contato inativo; sem recusa de cliente inativo; sem `If-Match`; trava devolvendo a leitura antiga; sem recusa de encerrada na Application (só o teste da ordem das recusas cai, porque o domínio também recusa); sino, feed e preferências sem o filtro de valor conhecido.

## Sem teste e por quê

- Aviso em andamento contra anonimização ou inativação: não é cenário deste PR; o link de contato inativo não abre (coberto em F23-79).
- Caminho em que o contato muda entre a leitura e a trava e o novo não está no cliente lido (o aviso falha e a outbox repete): exige parar o aviso entre duas leituras, e não há ponto de parada antes da gravação.
- F23-124 no front: o sino, as preferências e o feed são filtrados na API.

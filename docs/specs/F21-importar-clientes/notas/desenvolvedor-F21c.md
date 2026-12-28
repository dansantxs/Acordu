# Notas do desenvolvedor — F21c (confirmação de clientes)

Cenários: F21-26, F21-38, F21-41, F21-42, F21-44, F21-45, F21-52 a F21-55 e F21-57. A parte de clientes do F21-40, F21-43, F21-47 a F21-49 e F21-71 já tem teste, e também a parte gravada do F21-24 e do F21-28.

## Premissas

1. **Campos a mais nas linhas recusadas.** O modelo não tem coluna para eles. Sem eles, a linha reenviada sem correção seria aceita, com os valores talvez trocados de coluna. Eles vão no fim da linha, depois de "Erros": o valor não se perde e a linha volta a ser recusada até alguém corrigir. O Excel completa o cabeçalho com títulos vazios ao salvar, então valor não vazio sob coluna sem título também é campo a mais, no reenvio e no arquivo original (devolução 1), e vai para o mesmo lugar. São duas mensagens: só na segunda dar um título à coluna resolve. Campos a mais todos vazios são erro no envio, mas deixam de ser depois que a planilha completa o cabeçalho: não há valor a perder. O teste do F21a que aceitava valor sob coluna sem título (`Ler_ColunasDesconhecidas_IgnoradasComoVieram`) passou a usar células vazias.
2. **"Erros"** junta os erros como `Coluna: mensagem`, separados por espaço, porque as mensagens já terminam em ponto. "Linha" é o número no arquivo que acabou de ser enviado, não o do primeiro envio.
3. **Linha repetida reenviada sozinha** passa a ser nova na prévia, porque a outra não está no arquivo das recusadas. Na confirmação ela sai "já existe", porque a primeira foi gravada.
4. **`SituacaoDaLinha` é um enum só** para as duas rotas: `GRAVADA` aparece no esquema da prévia, e `NOVA` no da confirmação. O contrato diz qual sai em cada uma.
5. **A resposta da confirmação não traz `colunasIgnoradas`** nem o Id dos clientes criados, como no design §1.4.
6. **Frase da trilha:** "importou 40 clientes (1 linha pulada e 2 recusadas)"; o parêntese só cita o que não é zero.
7. **Trava pelo `ConsultaSql`**, com a chave no SQL (`hashtextextended('importacao:' || tenant, 0)`). Uma colisão entre duas empresas só as faria esperar uma pela outra.
8. **Cadastro um a um:** não há limite de plano nem da demonstração na criação de clientes, evento de domínio ou outro interceptor que a importação pudesse pular. Ela usa o mesmo repositório e a mesma unidade de trabalho.
9. **Falha no meio (F21-41):** o teste faz o Postgres recusar um dos últimos clientes (nome maior que a coluna) e confere a resposta `500`, o banco vazio, o log sem os valores e o reenvio aceito.

## Tempo observado

Medida solta, com o `TestServer` e o Postgres locais (build de Debug), numa empresa com 10.000 clientes e um arquivo de 1.000 linhas novas, todas com endereço: prévia em 64 a 87 ms e confirmação em 0,7 a 1,0 s, em três rodadas. Longe dos 10 s do F21-58. A medida registrada, com massa e teste próprios, continua no F21e.

## Para os próximos PRs

- F21d: `LinhasRecusadas.Escrever` serve aos contatos com o `ColunasImportacao.Contatos`; "Exemplo" não sai lá porque o esquema não a conhece.
- F21e: a confirmação de contatos toma a mesma trava (`TravarAsync`), e a frase, os rótulos e o `dados.tipo` `CONTATOS` já existem. O `ContatoSimultaneo` do D8 entra na mesma porta.

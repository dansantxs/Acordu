# Notas do desenvolvedor — F21a (leitura do arquivo e rota da prévia)

Cenários: F21-01 a F21-03, F21-05 a F21-14, F21-75 e F21-76. A parte do F21a em F21-47 e F21-48 já tem teste.

## Premissas

1. **Campos que ficaram de fora da resposta.** `jaExistem`, `motivo`, `clienteExistente` e `arquivoRecusadas` do design §1.4 e a situação `JA_EXISTE` não saem no F21a: ainda não teriam significado. O contrato §4.4 diz isso; o F21b e o F21c os acrescentam (mudança aditiva).
2. **`erros[].coluna` é nulo** no erro da linha inteira (campos a mais), e o número de campos é comparado com o do cabeçalho, contando as colunas sem título.
3. **Aspas abertas já no cabeçalho** dão a recusa das aspas (linha 1), e não a de coluna que falta, embora a ordem do §1.4 ponha as colunas antes: as aspas escondem os títulos, e o F21-75 pede a linha em que abrem.
4. **Coluna desconhecida repetida é citada pela posição** ("A 2ª e a 4ª coluna têm o mesmo título"), porque o título é conteúdo do arquivo e a mensagem da exceção pode ir ao log. A conhecida é citada pelo nome do modelo.
5. **Primeira linha em branco:** o cabeçalho é sempre a linha 1 (spec §2), então cai em "falta a coluna Nome na primeira linha".
6. **Aspas fora do começo do campo são texto**, e o que vier entre o fecho das aspas e o separador é mantido, como as planilhas fazem.
7. **Linha só com espaços conta como em branco.** Linha em branco com campos a mais (`;;;;`) também é pulada, não vira erro.
8. **`413` do Kestrel** é traduzido no `EnvioDeImportacao`, não no `ManipuladorExcecoes`, que segue falando em anexos nas outras rotas. O teste sobe um Kestrel de verdade, porque o `TestServer` não aplica o teto.
9. **Sem `.Accepts(...)` na rota:** ele faz o roteamento responder `415` a um corpo JSON, antes da permissão e no lugar do `400` em `errors.arquivo`. O corpo entra no OpenAPI por um transformador.
10. **Multipart ilegível** (sem delimitador ou cortado) é tratado como envio sem arquivo.
11. **A mensagem de Nome vazio** está escrita na prévia, com um teste que a compara com a do `Cliente.Criar`. Quando a `ValidacaoDaLinha` do F21b chamar o domínio, a cópia sai.

## Para os próximos PRs

- F21b: trocar `PreviaImportacaoClientes.Conferir` e tirar o aviso "Prévia parcial" do contrato; conferir o valor de "Exemplo", que hoje passa sem erro.
- F21c a F21e: a confirmação usa o mesmo `EnvioDeImportacao.LerAsync` e a mesma `LeituraDoArquivo.LerAsync` (F21-71).

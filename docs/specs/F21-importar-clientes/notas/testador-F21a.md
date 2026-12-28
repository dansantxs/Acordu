# Notas do testador — F21a

Parecer: aprovado com ressalvas. Nenhum defeito.

## Testes acrescentados

- `LeituraDoArquivoTests`: campo entre aspas com CRLF, LF e CR, com `;` e vírgula; linha das aspas abertas depois de campo multilinha; cabeçalho repetido por acento e espaços; mil linhas com campo multilinha.
- `ImportacaoClientesTests`: XLSX, PNG, PDF, UTF-16 e binário com nome `.csv` pela rota; 2 MB exatos pela rota; empresa cancelada; log e banco nas demais recusas.

## Ressalvas

1. F21-47, F21-48 e F21-52 têm só a parte do F21a testada; a coluna Teste deles fica `—` até o PR que os fecha.
2. A prévia é parcial (F21b): valor de "Exemplo", já existe e validação das colunas passam como `NOVA`. O F21a não tem tela que a chame.
3. O `413` do teto do corpo só é exercitado num Kestrel montado pelo teste (`EnvioDeImportacaoTests`), porque o `TestServer` não aplica o limite.

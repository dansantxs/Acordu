# Notas do testador — F21b

Parecer: aprovado com ressalvas. Nenhum defeito.

## Testes acrescentados

- `ImportacaoClientesTests` (funcional): cliente de exemplo **com documento** pela rota (os da carga não têm documento, e o teste de ida e volta não exercitava a coincidência por documento); responsável removido da equipe; CSV com exemplos levado a outra empresa; CSV exportado só com a coluna Nome.
- `PreviaImportacaoClientesTests`: repetida sem documento depois de uma com documento; CNPJ alfanumérico em minúsculas de quem já existe.

## Ressalvas

1. F21-24: a prévia não devolve quem é o responsável; "com essa pessoa como responsável interno" só se confere na gravação (F21c). F21-28 ("entra ativo") também.
2. F21-27, por leitura do código, sem teste: o cadastro aceita caractere de controle (ou U+FFFE) no meio do nome, e o `DecodificadorCsv` recusa o arquivo inteiro que o tenha. O CSV exportado de uma empresa com um nome assim seria recusado como "não é CSV". Caso muito improvável pela tela.
3. F21-27: nome que começa por apóstrofo seguido de `=`, `+`, `-` ou `@` perde o apóstrofo na volta (limite aceito no D11).

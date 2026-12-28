# Notas do testador — F21b

Parecer: aprovado com ressalvas. Nenhum defeito.

## Testes acrescentados

- `ImportacaoClientesTests` (funcional): cliente de exemplo **com documento** pela rota (os da carga não têm documento, e o teste de ida e volta não exercitava a coincidência por documento); responsável removido da equipe; CSV com exemplos levado a outra empresa; CSV exportado só com a coluna Nome.
- `PreviaImportacaoClientesTests`: repetida sem documento depois de uma com documento; CNPJ alfanumérico em minúsculas de quem já existe.

## Ressalvas

1. F21-24: a prévia não devolve quem é o responsável; "com essa pessoa como responsável interno" só se confere na gravação (F21c). F21-28 ("entra ativo") também.
2. F21-27, por leitura do código, sem teste: o cadastro aceita caractere de controle (ou U+FFFE) no meio do nome, e o `DecodificadorCsv` recusa o arquivo inteiro que o tenha. O CSV exportado de uma empresa com um nome assim seria recusado como "não é CSV". Caso muito improvável pela tela.
3. F21-27: nome que começa por apóstrofo seguido de `=`, `+`, `-` ou `@` perde o apóstrofo na volta (limite aceito no D11).

## Segunda passada (devolução 1, `4149e3c..b28746d`)

Parecer: aprovado com ressalvas. Nenhum defeito. Medidas e comparações num rascunho fora do repositório.

- **`ChaveDeNome` contra a fórmula antiga:** todos os pontos de código, sozinhos e no meio de texto, e 500 mil sequências aleatórias. No BMP, nenhuma diferença caractere a caractere. Fora dele há 1.218 diferenças, porque a fórmula antiga olhava cada metade do par substituto: agora as marcas sem largura saem e as minúsculas viram maiúsculas, como a regra pede. Substituto solto, que antes lançava, vira U+FFFD. A chave não é gravada, e os dois lados da comparação usam a mesma função.
- Única diferença de ordem: duas marcas com largura de classes diferentes fora da ordem canônica (ex.: U+302E U+A953) não são mais reordenadas. Sem efeito prático; o comentário "a ordem delas não importa" não é exato só nesse caso.
- **`DefinirEtiquetas`:** 300 mil listas aleatórias contra a regra antiga; só a combinação anotada (etiqueta longa depois da 11ª distinta) muda a mensagem.
- **Célula enorme** (Release, 10.000 clientes em memória, sem o banco): cada coluna com cerca de 2 MB, o título, 270 mil títulos e 1.000 linhas dentro dos 2 MB ficaram todos abaixo de 0,5 s. A resposta chega a uns 6 MB quando o título ou o Nome é todo de caracteres que o JSON escapa.
- **Testes acrescentados:** formas do Unicode e substituto solto em `ChaveDeNomeTests`.

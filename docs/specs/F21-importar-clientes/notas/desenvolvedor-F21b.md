# Notas do desenvolvedor — F21b (conferência das linhas de clientes)

Cenários: F21-15 a F21-25, F21-27, F21-28, F21-51, F21-74, F21-77 e F21-78. A parte de clientes do F21-49 já tem teste.

## Premissas

1. **"Exemplo" com Sim vence o "já existe"** (decisão do handoff): a linha fica com erro, e `clienteExistente` não vem. Outro valor desconhecido ("talvez") é um erro de coluna comum, e o "já existe" o vence.
2. **Campos a mais também vencem o "já existe".** O termo da spec fala de erro em outra coluna; aqui os valores podem ter mudado de coluna, e a coincidência não é confiável. O F21-10 pede erro nessa linha.
3. **`motivo` só na `JA_EXISTE`.** Na `COM_ERRO`, o motivo são os `erros`; repeti-los num texto só duplicaria. Linha `JA_EXISTE` sai com `erros` vazio, mesmo que outra coluna seja inválida.
4. **Repetição:** o erro vai na coluna que coincidiu e se soma aos outros erros da linha. A linha com erro não conta como a primeira, então a mesma regra vale para quem repete uma linha que não entrou.
5. **Mais de um cadastrado com o mesmo dado:** a prévia mostra o ativo e, no empate, o primeiro pelo nome e pelo Id.
6. **Notação científica** é reconhecida com vírgula ou ponto. O valor nunca aparece na mensagem.
7. **Nome cadastrado com U+FFFE:** a API do cadastro o aceita, e a `ChaveDeNome` lançaria, o que daria `500` na prévia da empresa inteira. A `ChaveDeNome` agora troca o caractere; o arquivo com ele continua recusado.
8. **Limpeza da mensagem** ("(Parameter 'x')"): estava escrita em três lugares; virou `ErroDeCampo.Mensagem`, usado também pelo `ManipuladorExcecoes`, pelo `ComandosCliente` e pelo `ComandosRecorrencia`, sem mudar o texto.
9. **Observado, sem mudança:** a prévia mostra o nome do cliente que coincide a quem tem `cliente.gerenciar` (F21-20), sem exigir `cliente.ver`. Só faz diferença num papel personalizado com a primeira e sem a segunda: Dono e Membro têm as duas.
10. **Célula enorme** (devolução 1): `DefinirEtiquetas` para na 11ª etiqueta distinta, com o mesmo erro. Uma lista que também tem etiqueta longa demais depois da 11ª passa a dar o erro do máximo, e não o do tamanho. O mesmo custo quadrático existia na `ChaveDeNome` (títulos, Nome, Responsável e "Exemplo"): o `Normalize` do texto inteiro reordena as marcas de acento seguidas, e 200 mil delas levaram 13 s aqui; agora vai caractere a caractere (1 milhão em 0,25 s). O `Split(',')` de 2 MB só de vírgulas ou de etiquetas repetidas fica entre 0,1 e 0,3 s, com o laço junto. As outras colunas conferem o tamanho antes ou percorrem o texto uma vez.

## Para os próximos PRs

- F21c: a `ConferenciaDeClientes` serve à confirmação como está, com os clientes e a equipe lidos depois da trava; a criação usa `ValidacaoDaLinha.Etiquetas`, `DocumentoDaLinha` e `IndiceDaEquipe.Procurar`, que devolve o Id. A parte gravada do F21-24 e do F21-28 se confere lá.
- F21d: o `IndiceDeClientes` guarda só o primeiro de cada chave; o F21-32 (mais de um cliente com o dado) precisa saber que há outros.
- F21e: a porta `IImportacaoClientes` já existe e recebe o `ContatoSimultaneo` do D8.

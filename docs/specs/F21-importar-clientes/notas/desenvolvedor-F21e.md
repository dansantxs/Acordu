# Notas do desenvolvedor — F21e (confirmação de contatos)

Cenários: F21-39, F21-40, F21-43, F21-46 a F21-49, F21-58, F21-70 e F21-71. Repetidos na confirmação de contatos: F21-41, F21-42, F21-44, F21-45, F21-52 a F21-55 e F21-57.

## Premissas

1. **Parte comum das confirmações** em `GravacaoDaImportacao`: permissão, arquivo, só leitura e trava no começo; contagem, trilha e `SalvarAsync` no fim. A conferência e a gravação de cada linha ficam em cada confirmação.
2. **Uma leitura só dos contatos.** A confirmação não usa `ContatosAtivosAsync`, como a nota do F21d previa: carrega os clientes citados com os contatos e tira deles os ativos. Com duas consultas, um contato cadastrado à mão entre elas faria o domínio lançar `EmailDuplicadoException` (`422`, com o e-mail na mensagem) em vez de sair "já existe".
3. **Cliente que some entre a lista e o carregamento** dá o mesmo `409`. Hoje não acontece com cliente real: `DELETE /clientes/{id}` só inativa, e a exclusão é dos exemplos, que não entram, e da empresa inteira. Se a empresa inteira for apagada depois do carregamento, a chave estrangeira recusa e a resposta é `500`, pelo design ("outra `DbUpdateException` continua `500`").
4. **O `409` vale para qualquer gravação da ficha com o mesmo e-mail**: cadastrar, reativar o contato inativo ou trocar o e-mail de outro. É o mesmo índice.
5. **Edição da ficha no mesmo instante:** incluir contato não faz `UPDATE` em `clientes`, então não há conflito de versão em nenhum dos lados, e as duas gravações ficam. Cliente inativado no instante da gravação recebe o contato, como no design §1.4.
6. **O inverso do F21-70 não mudou:** quem cadastra o contato à mão e perde a corrida para a importação recebe o `500` que já recebia ao perder para outro cadastro à mão. Está fora dos cenários; cabe uma issue.

## Desempenho (F21-58)

A massa e os números estão no read side ("Desempenho da importação"). O pior tempo foi 0,4 s.

- **R1:** com a procura da raiz desligada, a mediana da confirmação caiu de 318 para 225 ms (clientes) e de 351 para 154 ms (contatos de 1.000 clientes). Não pesa contra os 10 s, e a guarda ficou como está.
- **Espera pela trava:** cada confirmação no limite segura a trava por uns 0,3 s; cinco juntas terminaram em 1,6 s. Os 30 s do comando pediriam por volta de 90 na fila da mesma empresa, nesta máquina. Nada mudou. Se acontecer, a resposta é `500` e nada é gravado.

## Para o F21f

- A resposta da confirmação de contatos é `ResultadoImportacaoContatosDto`, com `cliente` na linha. O `409` traz em `detail` a mensagem a mostrar, e basta confirmar de novo com o mesmo arquivo.

# Notas do testador — F21c

Parecer: aprovado com ressalvas. Nenhum defeito.

## Testes acrescentados

- `ImportacaoClientesTests.Aceite.cs` (funcional): importado igual ao de `POST /clientes`, coluna a coluna no banco; ida e volta das recusadas a partir de arquivo em Windows-1252 com vírgula; soma das três quantidades; quem importa removido depois da prévia; sem sessão; modelo e prévia em só leitura; trilha de outra empresa.
- `ImportacaoClientesTests` (integração): trava solta depois de cancelamento na fila e de abandono sem commit.

## Ressalvas

1. F21-42: quem só perde o papel (sem sair da equipe) depois da prévia ainda confirma com o token antigo, até a renovação. É a regra de sempre (ADR 0007 e 0020), igual no cadastro um a um.
2. F21-44 e F21-45, por leitura do código, sem teste: os campos a mais saem depois de "Erros". Se a planilha, ao salvar, completar o cabeçalho com colunas sem título, a linha reenviada sem correção deixa de ter "campos a mais" e pode ser aceita com os valores trocados de coluna.

## Segunda passada (devolução 1, `f009407..23a981d`)

Parecer: aprovado com ressalvas. Nenhum defeito. A ressalva 2 acima está resolvida.

Testes acrescentados:

- `ColunaSemTituloTests` (unidade): formas de título em branco (espaços, aspas vazias, espaço inquebrável; no começo, no meio, única, várias) e de célula em branco; as duas mensagens, também juntas; ordem dos erros; repetição e "já existe"; linha em branco completada; campos a mais vazios depois da planilha.
- `ImportacaoClientesTests.Aceite.cs` (funcional): CSV exportado e modelo completados com colunas vazias; valor sem título só no CSV das recusadas, fora do resto da resposta e do log.

Ressalva, por leitura do código: no limite aceito (campos a mais todos vazios passam depois da planilha), os valores das colunas do modelo são mantidos, mas nada garante que estejam na coluna certa. Se a troca de coluna empurrou um valor para uma coluna ignorada, ele fica fora das recusadas, como toda coluna ignorada. Só acontece em arquivo montado à mão, com separador sobrando.

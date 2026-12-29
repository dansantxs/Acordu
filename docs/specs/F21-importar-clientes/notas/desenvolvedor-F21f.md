# Notas do desenvolvedor — F21f (tela e fechamento)

Cenários: F21-56 e F21-59 a F21-69. Do F21-44, o botão de baixar.

## Premissas

1. **Trocar de arquivo com a prévia no ar não espera.** O design §1.4 previa que esperasse; o handoff pede descartar a resposta atrasada. A mutação guarda só o último pedido e o anterior é cancelado. Durante a **confirmação**, sim, o arquivo e o tipo ficam indisponíveis.
2. **Trocar o tipo descarta também o arquivo:** o de clientes não serve para contatos.
3. **A prévia sai sozinha ao escolher o arquivo.** Um botão "Conferir" seria um passo a mais sem decisão nenhuma.
4. **Confirmar não abre janela:** a prévia já é a conferência, e o botão diz quantos entram.
5. **Sem resposta da confirmação** (rede ou 5xx), a tela diz que não dá para saber se gravou, e que importar de novo é seguro: a API confere outra vez e pula o que entrou.
6. **Sair com a confirmação no ar:** não bloqueia. A tela avisa antes, a importação continua e um aviso diz como terminou; com recusadas, ele leva o "Baixar recusadas" e fica até a pessoa fechar. Fechar ou recarregar a aba pergunta antes em qualquer tela do app. Quem volta à importação vê que a anterior continua. Recarregada a aba, isso se perde: a lista e a auditoria mostram o que entrou.
7. **Sessão vencida:** o app vai ao login, e o aviso diz que nada foi importado (o `401` sai antes de a ação rodar). O arquivo se perde com a tela e é preciso escolhê-lo de novo.
8. **Arquivo alterado no disco:** a cópia em memória é feita ao escolher. Mudar depois da prévia não afeta a confirmação; se o navegador falhar ao ler, a mensagem pede para escolher de novo.
9. **Nome do arquivo:** vai sempre `importacao.csv`; o da pessoa só aparece na tela.
10. **"Já existe" sem link para a ficha:** abrir a ficha na mesma aba perderia a prévia. A linha mostra o nome cadastrado e se está inativo.
11. **Valor enorme** aparece cortado em três linhas; o CSV das recusadas leva o valor inteiro.
12. **Captura `importar-clientes`:** usa só nomes do `demonstracao.json` (os contatos das empresas entram como clientes novos), sem dado novo no arquivo nem no código.
13. **`tamanho.json`:** a rota entrou em `comTabela` e `semGraficos`, e o teste que fixa as listas mudou junto. O teto não mudou.
14. **Troca de empresa** (devolução da rodada 1), nesta aba ou em outra:
    - A tela recomeça na hora da troca, sem esperar o perfil da empresa nova. Só a `key` pela empresa deixaria a prévia de A, com o botão, até o perfil de B chegar.
    - O pedido confere o token na hora de sair. O cliente HTTP já não repete na empresa nova depois de um `401`, mas a renovação antes do envio pode voltar com o token da outra empresa, sem `401` nenhum; nesse caso o arquivo não sai. De `shared/api/cliente.ts` só passaram a ser exportadas `identidade` e `erroEmpresaTrocada`; o comportamento é o mesmo.
    - Confirmação que termina depois da troca: ela gravou em A. O aviso diz o nome de A e os totais, sem nomes de clientes nem o arquivo das recusadas, e o cache de B não é invalidado. Com a sessão encerrada, ou com outra pessoa, não há aviso.
    - O aviso com "Baixar recusadas" fecha quando a sessão muda. Enviar o arquivo de novo em A mostra outra vez as linhas com erro.
15. **Teste do testador ajustado:** `Previa_MesmoArquivoCorrigidoEscolhidoDeNovo_GeraPreviaNova` esperava "todas as linhas têm erro" com um arquivo de uma linha só; o item 3 da devolução pede o singular. Mudou só o texto esperado.

## Outras telas e a troca de empresa (só relato)

- `JanelaCliente` (novo cliente), conferido com um teste descartável: a janela aberta continua, com o que foi digitado em A, depois da troca feita em outra aba. Salvar cadastra em B.
- Mesmo desenho, só por leitura: `JanelaNovaTarefa`, `JanelaNovaSolicitacao`, `PainelRecorrencia` e `JanelaCadastroContrato` guardam o formulário no estado (alguns com ids de A).
- `JanelaLinkPortal` guarda o link recém-emitido no estado (também só por leitura).
- Configurações: Calendário trocou para os dados de B (conferido); Empresa e Portal usam a mesma montagem.

## Documentos

- ERS: saiu o "até o G2" dos RF-CLI-09 a 11, do RNF-DES-05 e do trecho do F21 no RNF-AUD-01, como o design §2 previa.
- Fluxo BPMN, contrato, segurança e modelo de domínio: nada mudou.

## Conferência no navegador

- Fumaça e bancada inteiras, locais, com a API e o Postgres de verdade e a CSP de produção: 22 testes passaram. O Playwright 1.56 pede o Chromium 1194, que não está na máquina; rodou no Chromium 1243 já instalado, por uma configuração fora do repositório que só troca o executável.
- Telas vistas nos dois temas, em 1280 e 375 px.
- `importar-clientes.webp` saiu do script do bot rodado aqui, para o teste das capturas passar antes do workflow. O `.github/ajuda-request` pede ao bot a definitiva; as outras capturas ficaram como estavam.
- Não conferido: leitor de tela de verdade (NVDA, VoiceOver), Firefox e Safari.

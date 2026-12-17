# Notas do desenvolvedor — F18i (detalhe, lista, encerrar; ajuda, Novidades e captura)

Cenários: F18-56, F18-64, F18-65, F18-66, F18-67. Só web e ajuda; nada de API.

Premissas técnicas (decididas aqui, sem mudar cenário):

- **Detalhe (`PainelRecorrencia`) da por etiqueta.** Abaixo do título, `Clientes com a etiqueta "condomínio"` no lugar do cliente. O bloco do modelo troca "Contrato" por "Tipo de contrato" (o tipo ou "Sem contrato (horas avulsas)", com a frase de que as horas consomem o contrato do tipo de cada cliente) e o "Responsável" diz que é o de cada cliente, com a pessoa da recorrência só para o cliente sem responsável (pergunta 2). A por etiqueta não pede `GET /contratos/{id}` (não tem contrato próprio). A por cliente fica como estava.
- **Clientes no alvo hoje** (F18-64): `GET /recorrencias/{id}/clientes`, chave com a `versao` da recorrência para vir de novo depois de editar etiqueta, tipo ou responsável. Cada linha: nome (ligação à ficha só com `cliente.ver`), contrato pela mesma função da janela (`descreverContratoNoAlvo`, movida para `consultas.ts`: "Mensal fixo desde 01/01" com `contrato.ver`; sem ela, "Tem contrato do tipo"; sem contrato, "Horas avulsas", F18-75) e responsável. Mostra 10 e "Ver todos os N" (etiqueta grande enche o painel); o botão tem `aria-expanded` e `aria-controls` para a lista (`clientes-alvo-lista`), como o "Ver os clientes" da janela. A seção aparece também na pausada e na encerrada.
- **Aviso de alvo vazio** (F18-56): no detalhe, `Alerta` de aviso (`role="status"`) com a etiqueta, dizendo que nenhuma tarefa é gerada e o que fazer; na encerrada, só "Nenhum cliente ativo tem esta etiqueta hoje." (encerrada já não gera nada, o aviso seria ruído). Na lista, a linha diz `Etiqueta "x" · 0 clientes` e, se não encerrada, "Nenhum cliente ativo tem a etiqueta: nenhuma tarefa é gerada." em âmbar. A contagem da lista é a `quantidadeClientes` da API (F18f).
- **Histórico** ("Tarefas geradas", só com `tarefa.ver`; sem ela a rota nem é chamada): `useInfiniteQuery` sobre `GET /recorrencias/{id}/tarefas`, 50 por página, "Ver mais" (a lista ao lado já usa a `Paginacao` numerada do endereço). Agrupado pela data de referência na ordem da API (mais recente primeiro); cada linha: cliente, tarefa com ligação para `/tarefas/{id}` e o selo da situação (mesmos rótulos das tarefas). **O filtro por cliente fica no estado do painel, não no endereço**: o `cliente` e a `pagina` do endereço já são os filtros da lista ao lado (convenções §4, "detalhe em painel sobre a lista"), e o histórico é uma seção do detalhe. As opções do filtro são os clientes no alvo hoje, os já vistos no histórico (quem perdeu a etiqueta continua filtrável) e o escolhido. Os já vistos ficam num estado do painel que só cresce, acumulado a cada resposta nova durante o render (padrão do React de ajustar o estado quando muda um dado, sem efeito): filtrar por um ex-cliente traz só as tarefas dele, e as opções não encolhem; não usa o `CampoCliente` para funcionar também sem `cliente.ver`.
- **Sem `recorrencia.gerenciar`** (F18-65): os botões já dependiam de `recorrencia.gerenciar`; o teste cobre a ativa e a pausada.
- **Confirmação de encerrar** (F18-66): na por etiqueta, "Encerrada, nenhum cliente com a etiqueta "x" recebe mais tarefas dela, e ela não volta a valer. Para só dar um tempo, use Pausar." e "As tarefas já criadas continuam como estão.". A por cliente mantém o texto de antes (teste de regressão).
- **Lista (`TelaRecorrencias`)**: a coluna Responsável da por etiqueta diz "O de cada cliente" (o `responsavelId` da linha é só o de quem não tem responsável).
- **F18-67**: nenhum texto novo cita o fornecedor nem o produto; o resumo da seção de recorrências da ajuda, que dizia "que o Acordu cria sozinho", foi reescrito sem o nome (com o padrão "o Acordu", o nome do produto e o do fornecedor coincidem). O teste confere o painel, a tabela, a confirmação, a seção da ajuda e a nota das Novidades contra `FORNECEDOR.nome`, `NOME_PADRAO_FORNECEDOR` e marcador sem troca.

Ajuda, Novidades e captura:

- Seção "Recorrências": passo da escolha do alvo e dicas do alvo por etiqueta (grafia exata), responsável, tipo de contrato, contagem e lista no formulário, clientes no alvo e histórico no detalhe, aviso de alvo vazio e que pausar/editar/encerrar valem para todos. Nota de Novidades de 17/12 para a equipe. Nada no guia do portal (o portal não muda, F18-53/F18-54).
- **Captura `recorrencia-etiqueta`**: a janela "Nova recorrência" com "Clientes com uma etiqueta", a etiqueta "varejo" (dois clientes da demonstração já a têm) e a lista dos clientes aberta, **sem salvar**. A spec põe fora de escopo recorrência por etiqueta nos dados da demonstração e das capturas: a foto é do formulário, nada é gravado e o `demonstracao.json` não muda. A `Receita` ganhou o campo opcional `preparar` (passos na tela depois de pronta; o bot espera o sossego de novo antes da foto). Pedido em `.github/ajuda-request`. A receita não foi rodada aqui (sem o Chromium do Playwright); só o bot gera o arquivo.

Pendências:

- `capturas.test.ts › toda captura listada tem o arquivo gerado pelo bot` falha até o bot commitar `public/ajuda/recorrencia-etiqueta.webp` (como no F16f e no F17h).
- Conferência manual do design (§3): criar uma recorrência por etiqueta pela tela, conferir a contagem, rodar o tick local e ver as tarefas no histórico e no portal de um dos clientes. Não feita aqui.
- Fechamento (spec `Concluída`, README) fica com o orquestrador.

Documentos: coluna Teste do F18-56 e F18-64 a F18-67 na spec; na devolução 1, também os testes web do histórico com filtro no F18-52 e o da lista no F18-55. Sem mudança de API, contrato, OpenAPI, ERS, read side, segurança, convenções nem fluxo BPMN.

Devolução 1 (revisor):

- `ClientesNoAlvo`: `aria-expanded` e `aria-controls` no "Ver todos os N"/"Mostrar menos"; teste "com mais de 10 clientes no alvo o detalhe mostra 10 e o botão de ver todos abre e fecha a lista com aria-expanded (F18-64)".
- `Historico`: os clientes já vistos ficam num estado; teste "filtrar o histórico por um ex-cliente mantém nas opções os outros clientes já vistos (F18-52)" (falha sem a correção).
- Spec: F18-52 ganhou os dois testes web do histórico com filtro; F18-55 o da lista; F18-64 o do "Ver todos".

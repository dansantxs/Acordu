# Design — F17: entrega formal de documento com confirmação de leitura

Spec: [spec.md](spec.md). Processo: skill `fabrica:processo` §3.3 (plugin `fabrica`) e `docs/processo.md`. ADRs: 0001, 0002, 0007, 0008, 0009, 0010, 0015, 0017. Sem ADR novo: a única D que vale além do marco (D2) vira convenção (convenções §1, "Regra entre uma raiz da empresa e uma de rastro").

| | |
|---|---|
| **Status** | Proposto |
| **Data** | 10/12/2026 |
| **Issue** | #207 |

Os comportamentos estão nos cenários; aqui fica o **como**. Enquanto o G2 não decide as perguntas da spec §4, valem as recomendações; a §1.1 diz o que muda com cada resposta. A mensagem e os arquivos continuam imutáveis: a marca e as leituras são raízes novas ao lado da `Interacao`.

## 1. Decisões

Proposto. O G2 (merge do PR de spec e design) registra a escolha de cada D; "seguindo as recomendações" vale para todas.

1. **D1 — Onde moram a marca e as leituras** (F17-01 a F17-07, F17-28, F17-47).
   - (a) **Recomendado.** Duas raízes novas, com `TenantId` e `ClienteId` (o da solicitação, desnormalizado, ADR 0002) e `SolicitacaoId`:
     - `EntregaFormal` (tabela `entregas_formais`): `InteracaoId`, `AnexoId`, `EnviadaEm` (o `RegistradaEm` da mensagem, copiado), `MarcadaPorId`, `MarcadaEm`. `Marcar(id, interacao, anexoId, marcadaPorId, agora)` recebe a `Interacao` só para ler (convenções §2, "agregado que precisa validar outro") e recusa com `EntregaNaoPermitidaException` a nota INTERNA, a mensagem do contato (`AutorEhCliente`), a nota do sistema e o anexo que não é dela. Desmarcar é remover a raiz. **Da empresa** no só leitura (F17-15).
     - `LeituraEntrega` (tabela `leituras_entrega`): `EntregaId`, `ContatoId`, `Via` (`ViaLeitura`: `PORTAL`, `LINK`), `PrimeiraEm`, `UltimaEm`. `Registrar(..., agora, primeiraDaEntrega)` e `RegistrarDeNovo(agora)` (só a `UltimaEm` muda, F17-17). Nada de IP, navegador ou token (F17-47). **Rastro** no só leitura (D3, F17-28).

     Por quê: a `Interacao` fica imutável (modelo §4.5); a marca, que é da empresa, e a leitura, que é rastro, ficam em raízes de classificações diferentes, como a guarda de só leitura exige (ADR 0015, item 2: a filha segue a raiz).
   - (b) Coluna `entrega` no `Anexo` (filho da `Interacao`) e leituras em raiz própria: menos uma tabela, mas marcar e desmarcar passam a alterar a `Interacao`, que é imutável e dispara o tempo real e a versão da conversa.
   - (c) Leituras como filhas da `EntregaFormal`: uma raiz só, mas a filha segue a raiz na guarda, então a leitura seria barrada no só leitura (contra F17-28) ou a marca passaria (contra F17-15).

2. **D2 — Leitura e desmarcação ao mesmo tempo** (F17-14, F17-36; ponto do analista). Convenção nova (convenções §1, "Regra entre uma raiz da empresa e uma de rastro").
   - (a) **Recomendado.** **Trava da linha da entrega.** Desmarcar e registrar leitura começam pela mesma trava, `SELECT … FROM entregas_formais WHERE tenant_id = … AND anexo_id = … FOR UPDATE`, na transação da unidade de trabalho aberta antes (como o `GeradorProtocolo`), num ponto revisado da Infrastructure (`Persistence.Entregas`), e só depois conferem a regra:
     - desmarcar: travou, há leitura → `409 entrega-lida` (F17-04); não há → remove;
     - leitura: travou e a entrega sumiu (a desmarcação ganhou e fez commit) → o pedido é de anexo comum, sem leitura (F17-20); achou → grava a leitura, com `primeiraDaEntrega` = não havia nenhuma.

     A trava também põe em fila as leituras da mesma entrega, então só uma é a primeira e só um aviso sai (F17-36). A fila é por entrega e dura uma inserção: as leituras de entregas diferentes não esperam umas pelas outras. Teste de integração com duas transações, nas duas ordens.
   - (b) Chave estrangeira `leituras_entrega.entrega_id → entregas_formais` com `RESTRICT`: a garantia fica no banco, mas é a primeira FK entre raízes, e o `ApagadorDeEmpresa` e o `DadosDeExemplo` apagam os tipos sem ordem (F17-49 quebraria); e o F17-36 ainda pediria outra peça (um marcador de aviso).
   - (c) Versão (`xmin`) da entrega mexida a cada leitura, para a desmarcação falhar por versão: a leitura alteraria uma raiz da empresa, barrada no só leitura (contra F17-28).

3. **D3 — O que conta como leitura e onde se registra** (F17-16 a F17-28; pergunta 2; ponto do analista).
   - (a) **Recomendado.** No `GET /portal/anexos/{id}/download` que já existe (conta e link): conferida a visibilidade (escopo, cliente, link; senão `404` e nada é gravado, F17-22 a F17-25), se o anexo é entrega a leitura é gravada e **só então** a URL assinada sai. Falha na gravação → `500` sem URL: não há arquivo entregue sem leitura. A rota é `GET`, mas grava rastro, como a troca do link grava a trilha (segurança §3.3). No só leitura a leitura passa pela guarda (rastro, D1) e nenhum aviso sai (outbox, D7). A URL vale 5 minutos e pode ser aberta de novo sem novo registro; a "última leitura" é o último pedido à API.
   - (b) Rota própria `POST /portal/anexos/{id}/leitura`, chamada pelo front ao abrir: quem usa a URL da API direto não registra, e daria para registrar sem baixar.
   - (c) A API transmite o arquivo e registra ao fim da transferência (prova de download completo): o arquivo passaria pela API (CPU e banda do Cloud Run, ADR 0010), contra o desenho da URL assinada (segurança §7).

4. **D4 — Uma leitura por quê** (F17-17 a F17-19, F17-30; pergunta 4).
   - (a) **Recomendado.** Uma linha por **(entrega, contato, via)**, índice único `(tenant_id, entrega_id, contato_id, via)`, com a primeira e a última. O contato que abriu pelo portal e depois pelo link aparece duas vezes no detalhe, cada uma com a sua via e as suas datas (F17-30).
   - (b) Uma linha por (entrega, contato), com a via da primeira: perde a via das leituras seguintes pelo outro caminho.

5. **D5 — Como a resposta diz quais arquivos são entrega** (F17-01, F17-08, F17-09).
   - (a) **Recomendado.** Campo `entregas` no multipart do `POST /solicitacoes/{id}/interacoes`, repetido, com a **posição** (a partir de 0) do arquivo na ordem dos `anexos`. Validado antes de qualquer arquivo subir: com `visibilidade` INTERNA (F17-08), valor que não é inteiro, repetido ou fora das posições enviadas (F17-09) → `400 validacao` em `errors.entregas`. No JSON (sem anexos) o campo não existe. As entregas nascem na mesma transação da mensagem, com `MarcadaEm` = `EnviadaEm` (F17-01).
   - (b) Pelo nome do arquivo: dois arquivos com o mesmo nome na mesma mensagem ficam ambíguos.
   - (c) Só marcar depois (`PUT`, D6): mensagem e marca em duas transações, e o contato pode baixar entre uma e outra sem leitura.

6. **D6 — Rotas, campos e erros** (F17-02 a F17-15, F17-29 a F17-33, F17-40, F17-51, F17-52).
   - (a) **Recomendado.** Pelo Id do anexo, como o download:
     - `PUT /anexos/{id}/entrega` (`solicitacao.comentar`) → `200` com o detalhe; já marcada → `200` sem mudar nada nem gravar trilha (F17-05);
     - `DELETE /anexos/{id}/entrega` (`solicitacao.comentar`) → `204`; já desmarcada → `204` (F17-05); com leitura → `409 entrega-lida` (F17-04);
     - `GET /anexos/{id}/entrega` (`solicitacao.ver`) → `200` com o detalhe e as leituras; anexo que não é entrega, nunca marcado ou desmarcado → `404` (F17-30 a F17-32, F17-52);
     - `GET /solicitacoes?entregaNaoLida=true` (F17-40); valor que não é booleano → `400 validacao` em `errors.entregaNaoLida` (F17-51);
     - erros novos: `entrega-nao-permitida` (`422`, nota INTERNA ou anexo do contato, F17-06, F17-07) e `entrega-lida` (`409`, F17-04).

     Ordem (contrato §2, ADR 0015): permissão (`403`, F17-11) → anexo de interação da empresa (`404`; anexo de comentário de tarefa ou da triagem também, F17-12) → `entrega-nao-permitida` → conversa encerrada (`409 solicitacao-encerrada`, `GarantirConversaAberta`, F17-10) → mesmo estado (sucesso sem gravar) → `entrega-lida` → só leitura (`422 empresa-somente-leitura` no `SaveChanges`, F17-15). Sem `If-Match`: as rotas levam a um estado e são idempotentes, como a triagem (contrato §14).
   - (b) Sob a solicitação (`/solicitacoes/{sid}/anexos/{id}/entrega`): rota mais longa, com o Id da solicitação a conferir à toa (o anexo já diz a solicitação).
   - (c) Verbos (`POST .../marcacao-entrega`, `.../desmarcacao-entrega`): o `PUT`/`DELETE` já dá a idempotência do F17-05.

7. **D7 — Aviso da primeira leitura** (F17-34 a F17-39, F17-53; pergunta 5).
   - (a) **Recomendado.** A `LeituraEntrega` com `primeiraDaEntrega` emite `EntregaLida(TenantId, EntregaId, SolicitacaoId, ContatoId)`; o manipulador pós-commit `AvisosDeEntrega` avisa, pela `AvisoInterno`, na categoria nova **`ENTREGAS`** (e-mail ligado por padrão), quem marcou e o responsável **de agora**, sem repetir, cada um só se ainda é da equipe e tem `solicitacao.ver` (F17-37). Chave do sino `entrega-lida:{entregaId}` (a reentrega da outbox não duplica). O só leitura sai de graça: a outbox descarta a mensagem (sem sino nem e-mail, F17-53); a demonstração e a empresa não liberada, pelo `PodeAvisarAsync` (sino sim, e-mail não, F17-38). Textos sem o nome do fornecedor (F17-39): sino "Entrega lida em #N: {arquivo}, por {contato}"; e-mail com o mesmo assunto, o número e o título da solicitação, o nome do arquivo, o nome do contato, a data e a hora no fuso da empresa e o link da solicitação no app.
   - (b) Aviso direto na requisição do portal, depois do commit: sem reentrega, e o só leitura e a demonstração precisariam de conferência própria.

8. **D8 — Filtro "entrega não lida" e o p95** (F17-40 a F17-43).
   - (a) **Recomendado.** `EXISTS` de entrega da solicitação sem nenhuma leitura (`NOT EXISTS`), no LINQ da lista (filtros globais), sobre os índices novos `entregas_formais (tenant_id, solicitacao_id)` e o único de `leituras_entrega`. Nada desnormalizado. Verificação pela convenção §6 ("Teste de desempenho"): no `dotnet test`, um `EXPLAIN (FORMAT JSON)` confere que o plano usa os índices novos e não faz *seq scan* nas duas tabelas; fora da CI, `[FatoDeDesempenho]` com ~50 mil solicitações e ~5 mil entregas numa empresa (metade lidas) e outra empresa ao lado, filtro combinado com status, p95 < 800 ms, anotado na coluna Teste do F17-43.
   - (b) Coluna `lida_em` na entrega com índice parcial: consulta mais simples, mas a leitura alteraria a raiz da empresa (barrada no só leitura, contra F17-28).

9. **D9 — Política de privacidade** (F17-44, F17-47; pergunta 6).
   - (a) **Recomendado.** **Sem mudança.** A leitura é dado que o prestador registra sobre o contato dele (política §2 e §3, "como operadora": "os dados que o prestador e a equipe dele registram no Acordu"), guardado como os demais dados da empresa (§7, "Empresa ativa"), sem IP; a transparência é a frase no portal no momento da coleta (F17-44). A leitura guarda só o Id do contato, e o nome vem do cadastro na hora de mostrar (D10).
   - (b) Acrescentar à §3 "e quando abrem os arquivos marcados como entrega": mais explícito, mas é versão nova da política, que pede "ciente" a todas as contas (D10 do F14) e passa pelo advogado; no F17h.

10. **D10 — Exclusão do contato que leu (LGPD)** (F17-50, F17-27, F17-47; ponto do analista). A segurança §6 diz que a "exclusão de contato anonimiza nome/e-mail nas interações", mas essa exclusão não existe hoje: o `DELETE /clientes/{id}/contatos/{contatoId}` (contrato §4) só inativa (`ComandosCliente.InativarContatoAsync`), e nenhum código anonimiza. As interações mostram o autor pelo nome **atual** do cadastro (`Nomes.DeAutoresAsync`, lido na hora de cada resposta), não por cópia.
    - (a) **Recomendado.** **O F17 não entrega a exclusão; garante que ela se propague.** A `LeituraEntrega` guarda só o `ContatoId` (D1, F17-47), e a conversa e o detalhe mostram o nome pelo mesmo caminho das interações (`Nomes`, §1.2 "DTOs da equipe"), nunca uma cópia. O F17-50 passa a verificar isso com o que existe hoje: o nome mostrado na leitura é o do cadastro atual do contato (muda com o `PATCH` do contato), e a primeira e a última leitura, a via, a situação e o filtro não mudam. Uma anonimização futura, que troque o nome e o e-mail do contato no cadastro, chega às leituras sem tocar nelas. A exclusão com anonimização entra no "Fora de escopo" da spec, como lacuna anterior ao F17 (vale para as interações também) e candidata a issue `marco` própria. Limite conhecido, igual ao dos demais avisos: o título do sino é texto gravado ("…, por {contato}", D7) e fica com o nome até o expurgo de 90 dias, e o e-mail que já saiu não volta; o marco da exclusão decide se apaga ou reescreve esses avisos.
    - (b) Entregar a exclusão no F17: um PR a mais (rota ou ação nova em clientes, anonimização do contato e do e-mail, efeito na conta do portal, nos links e nos avisos já gravados), requisito novo na ERS e decisões de LGPD que não são de entrega formal. Aumenta o marco e mistura dois assuntos no G2. Com ela, o F17-50 volta ao texto do analista (exclusão real, nome anonimizado) e vai para o PR novo.
    - (c) Copiar o nome do contato na leitura (foto do momento, como prova): a prova ficaria independente do cadastro, mas a anonimização futura não a alcançaria (contra a segurança §6), e o nome seria guardado duas vezes.

    Por quê: a lacuna não nasce no F17 nem cresce com ele (a leitura não guarda nome, e-mail, IP nem navegador); o que o F17 pode garantir é não criar mais um lugar a anonimizar, e isso fica testado hoje. Não vale além do marco como regra nova: "nome de pessoa por Id, lido na hora" já é o padrão do read side (`Nomes`).

### 1.1 Perguntas da spec §4 e o que cada resposta move

As perguntas são de produto e ficam com o Daniel; as D acima seguem as recomendações.

1. **Quando marcar e desmarcar.** (a) Só ao enviar: some o `PUT` (o F17-02 muda). (b) Desmarcar a qualquer momento: o `DELETE` apaga as leituras na mesma transação, com a trilha guardando quantas; o `409 entrega-lida` e o F17-04 somem, e o D2 continua (a trava evita a leitura órfã). (c) Registrar todo pedido de anexo da equipe ao cliente: a leitura passa a ser por anexo (sem `EntregaId`), muito mais linhas e dado de pessoa, e o D2 vira outra regra. (d) Marcar no encerrado: tira o `GarantirConversaAberta` das rotas (F17-10 muda).
2. **"Lida".** Só textos: tela, sino, e-mail e ajuda (F17g, F17h, D7).
3. **Link.** (a) Só o rótulo do detalhe ("alguém com o link de {contato}"), no F17g. (b) A sessão de link não registra (D3 olha `SolicitacaoPermitida`), e a via `LINK` some.
4. **O que guardar.** (a) Uma linha por pedido: `LeituraEntrega` sem `UltimaEm`, sem índice único, e o detalhe agrupa. (b) IP e navegador: colunas novas, um passo de expurgo próprio no diário (convenções §1) e a política de privacidade muda (D9 vira (b)). (c) 12 meses: um passo de expurgo das leituras no diário; a entrega volta a "não lida" depois de um ano, o que precisa de regra no filtro.
5. **Quem recebe.** (a) Os seguidores, na `SEGUIDAS`: o `AvisosDeEntrega` usa o `ISeguidores` e a categoria `ENTREGAS` some. (b) Só no sino: `AvisoInterno` sem e-mail (ou a categoria entra em `EmailDesligadoPorPadrao`). (c) Só quem marcou: uma linha a menos no D7.
6. **O que o contato vê.** (a) Sem marca no portal: some o `entrega` do `AnexoPortalDto` e o F17-44. (b) O e-mail "Nova mensagem" lista os arquivos de entrega: `AvisosAoContato` lê as entregas da interação (F17c). (c) A própria leitura: um campo a mais no DTO do portal, só do contato da sessão (o F17-45 muda).
7. **Onde encontrar.** (a) Contador no Panorama: bloco novo no `GET /dashboard` com a mesma consulta (F17f). (b) Tela própria: rota de lista de entregas, um PR a mais. (c) Aba de arquivos do cliente: a consulta do RF-COL-05 ganha a situação.
8. **Aprovação.** (a) Aprovar só depois de ler: `ComandosPortal.AprovarAsync` recusa com erro novo (`422`), e o F17-46 muda. (b) A aprovação vale como leitura: a aprovação grava leituras com via nova (`APROVACAO`) e pode avisar. (c) Nada: some a lista das entregas da tela de aprovação (F17h).
9. **Só leitura.** (a) Não registrar: a `LeituraEntrega` vira da empresa, e o download pula a gravação no só leitura. (b) Recusar: o download de entrega no só leitura dá `422 portal-indisponivel`.

### 1.2 Decisões de implementação (sem portão)

- **Camadas.** Domain: `Entities/EntregaFormal`, `Entities/LeituraEntrega`, `Enums/ViaLeitura`, `Events/EntregaLida`, `Exceptions/EntregaNaoPermitidaException` e `EntregaLidaException`. Application: `Entregas/` (`ComandosEntrega` marca e desmarca, `LeituraEntregas` dá o detalhe, `RegistroDeLeitura` grava a leitura, `IEntregasFormais` com a busca travada, DTOs); `Portal/DownloadPortal` (a rota do download do portal deixa a `LeituraPortal`, que só lê, e passa a ele); `Notificacoes/AvisosDeEntrega`. Infrastructure: `Persistence/Configurations` das duas tabelas, `Persistence/Entregas/EntregasFormais` (a trava, ponto revisado do D2). Api: `PUT`/`DELETE`/`GET /anexos/{id}/entrega` no `SolicitacoesEndpoints`, ao lado do download.
- **Migration** `EntregasFormais`, aditiva, no F17a e só nele: as duas tabelas, `entregas_formais (tenant_id, anexo_id)` único e `(tenant_id, solicitacao_id)`, `leituras_entrega (tenant_id, entrega_id, contato_id, via)` único. Sem FK entre as raízes (D2). Nenhum outro PR do marco tem migration.
- **Classificações** (no F17a, com os testes que já existem): só leitura, `EntregaFormal` em `DaEmpresa` e `LeituraEntrega` em `DaPessoaOuRastro` (ADR 0015, item 2); `ClassificacaoDoExpurgo.Dados` as duas; nos exemplos saem sozinhas (têm `ClienteId`, read side §8b) e no expurgo pelo `ApagadorDeEmpresa` (F17-49). O expurgo da trilha não as toca (F17-48).
- **Marcar duas vezes ao mesmo tempo:** o segundo `PUT` esbarra no índice único `(tenant_id, anexo_id)`; a violação, reconhecida pelo nome do índice (como a idempotência da entrada por e-mail), vira o `200` de "já marcada", sem segunda linha na trilha (F17-05).
- **Isolamento.** As duas raízes passam pelos filtros de tenant e cliente; a trava vai pelo `ConsultaSql` (no portal, com o `ClienteId`). O `404` de outra empresa e de outro cliente sai da busca do anexo, antes da trava (F17-12, F17-23 a F17-25, F17-32).
- **Leitura no portal** (F17d). `ContatoDoPortal.SolicitacaoPermitida` preenchido → via `LINK`, senão `PORTAL`; o contato é o `ContatoId` da sessão (no link, o do `AcessoPortal`, F17-18). Anexo sem entrega: a URL sai como hoje, sem transação de gravação (F17-20). O download da equipe (`DownloadAnexos`) não muda (F17-21).
- **Só leitura** (F17-15, F17-28). Pedido que não muda nada (F17-05) responde sucesso também no só leitura, porque não grava (a guarda está no `SaveChanges`, ADR 0015); o teste do F17-15 usa pedidos que mudam o estado.
- **Trilha** (F17-13): `entrega.marcacao` e `entrega.desmarcacao`, alvo `solicitacao` (o Id dela), `dados` `{ anexoId, interacaoId }`, sem o nome do arquivo. Marcar ao enviar grava uma linha por entrega. Leituras nunca vão à trilha.
- **Tempo real** (F17b; a leitura passa a sinalizar no F17d). O `ColetorSinais` passa a sinalizar `solicitacao` para `EntregaFormal` e `LeituraEntrega` (contrato §11e): a conversa aberta pela equipe atualiza quando o contato lê.
- **DTOs da equipe** (F17c). A conversa ganha `AnexoConversaDto` (o `AnexoDto` mais `entrega`), só nela: comentários de tarefa e triagem continuam com o `AnexoDto`. `entrega`: `null` ou `{ enviadaEm, marcadaEm, marcadaPor: { id, nome }, primeiraLeitura: { em, contato: { id, nome }, via } | null }`. O detalhe (`GET` e resposta do `PUT`): `{ anexoId, nomeArquivo, solicitacaoId, enviadaEm, marcadaEm, marcadaPor, primeiraLeitura, leituras: [{ contato: { id, nome }, via, primeiraEm, ultimaEm }] }`, leituras pela `primeiraEm` (F17-30). Nomes pela `Nomes` (contato inativado continua com o nome, F17-27; a pessoa que marcou e saiu, também).
- **DTO do portal** (F17d). `AnexoPortalDto` ganha só `entrega: boolean` (F17-44); nenhuma data, quem marcou ou leitura (F17-45, DTO próprio, ADR 0002).
- **Fluxo BPMN:** nenhum passo, papel ou status muda (marcar é um detalhe de "Responder", e ler não muda o status); o `gerar-fluxo-bpmn.py` não muda.
- **Front da equipe** (F17g): no envio, uma caixa "Entrega formal" por arquivo, só com "Responder ao cliente"; no anexo da conversa, o selo "Entrega" com "não lida" ou "lida em {data e hora} por {contato}" (fuso da empresa), a ação "Marcar como entrega" ou "Desmarcar" (só com `solicitacao.comentar`, sem "Desmarcar" depois de lida), e a janela do detalhe com as leituras e a explicação de "lida" (pergunta 2). Filtro "Entrega não lida" na fila (`entregaNaoLida` no endereço). Categoria "Entregas" nas preferências de aviso. Ações com `grava` (desligadas no só leitura).
- **Portal** (F17h): selo "Entrega" no arquivo com "Ao abrir este arquivo, {prestador} fica sabendo." (nome do portal ou da empresa, nunca o do fornecedor); na tela de aprovação, a lista das entregas da solicitação com o link para abrir cada uma (lida das interações, sem rota nova). Ajuda (seção "Entrega formal"), Novidades da equipe e do portal, captura pelo bot.

## 2. Impacto nos documentos

Cada documento muda no PR que muda o comportamento.

- **ERS:** RF-POR-10 e as notas do RNF-SEG-02 e do RNF-SEG-06 já entraram com a spec (analista). Nada mais, a não ser que o G2 escolha outra alternativa numa pergunta.
- **Contrato da API e OpenAPI:**
  - §7: o `PUT` e o `DELETE` de `/anexos/{id}/entrega`, a ordem das conferências e os erros (F17b); o campo `entregas` do multipart, `entrega` nos anexos da conversa e o `GET` do detalhe, com o `404` do anexo que não é entrega (F17c); `entregaNaoLida` nos filtros (F17f);
  - §11: categoria `ENTREGAS` (e-mail ligado por padrão) nas notificações e preferências (F17e); §11a: `entrega.marcacao` e `entrega.desmarcacao` (F17b); §11e: os sinais das duas raízes (F17b e F17d);
  - §12: o download do portal registra a leitura da entrega, e `entrega` no anexo do portal (F17d); §12b: a linha do aviso de entrega lida (F17e);
  - §13: `entrega-nao-permitida` e `entrega-lida`; §14: `409` de entrega lida (F17b);
  - `openapi/interno.json` no F17b, F17c, F17e e F17f (o F17a não muda a API); `openapi/portal.json` no F17d. `operacao.json`: sem mudança.
- **Modelo de domínio:** §2 (as duas raízes no diagrama), §4.5.2 nova "EntregaFormal e LeituraEntrega" (invariantes, D1, D2), §7 (`EntregaLida` → `AvisosDeEntrega`) (F17a; o evento no F17e).
- **Read side:** §8c (a situação na conversa, F17c), §8e nova "Entregas formais" (detalhe, primeira leitura, filtro e consulta, F17c e F17f), §9 (índices novos, F17a; o teste de desempenho, F17f), §11 (bordas: entrega desmarcada some do filtro; a lida por um contato e não por outro conta como lida; a desmarcada e remarcada começa sem leitura).
- **Segurança:** §3.3 (só leitura: a leitura de entrega é rastro e a sessão de link passa a gravá-la, F17a e F17d); §6 (o que a leitura guarda, sem IP, e por quanto tempo; a leitura guarda só o contato, e o nome vem do cadastro, então a anonimização da exclusão de contato, quando existir, chega a ela, D10; F17d); §7 (download do portal registra a leitura antes da URL, F17d); §8 (as duas ações, F17b).
- **Deploy e CI:** nenhum. A migration segue o deploy de sempre; nenhuma variável nova.
- **Setup da infra:** nenhum.
- **Estrutura do repositório:** `Application/Entregas/`, `Persistence/Entregas/` (F17b).
- **Convenções:** §1, "Regra entre uma raiz da empresa e uma de rastro" (D2), registrada neste PR; o código vem no F17b (desmarcar) e no F17d (leitura).
- **Fluxo BPMN:** nenhum (§1.2).
- **ADRs:** nenhum novo. Conferência com os aceitos (nenhuma D contradiz):
  - 0001: CQRS-lite sem MediatR, SQL só pelo `ConsultaSql` e nos pontos revisados (D2, D8);
  - 0002: `ClienteId` nas duas raízes, filtros, DTO do portal próprio só com `entrega: boolean`, `404` de outro cliente antes de gravar (D1, §1.2);
  - 0007: sessão de link sem mudança; a via sai da claim da solicitação permitida;
  - 0008: marcar e desmarcar na trilha, na mesma transação; leitura fora dela (segurança §8 "não audita leituras"), e a leitura não guarda IP, que só a trilha guarda por 12 meses (D1, pergunta 4);
  - 0009: sinais `solicitacao` das duas raízes, sem tipo novo;
  - 0010: URL assinada mantida, nada passa pela API (D3);
  - 0015: a marca é da empresa (barrada); a leitura é rastro por classificação explícita (item 2), gravada pelo change tracker (sem ponto novo fora dele); a trava é leitura com lock, não gravação; o aviso some no só leitura pela outbox (item 5);
  - 0017: aviso, portal e ajuda sem o nome do fornecedor (D7, §1.2).
- **`CLAUDE.md`:** sem mudança.
- **Política de privacidade:** sem mudança (D9 (a)).
- **Manual e ajuda:** seção "Entrega formal", Novidades e captura (F17h).
- **`README.md`, `docs/specs/README.md` e `docs/estado.md`:** a coluna Design do F17, o marco em andamento e o estado (orquestrador).

## 3. Divisão em PRs

Cada PR contra a `main`, sem empilhar, com testes e CI verde. **A cadeia é em série:** um PR por vez, na ordem da tabela, cada um com a branch criada da `main` depois do merge do anterior (G3).

| PR | Entrega | Camadas | Cenários |
|---|---|---|---|
| F17a | Domínio (`EntregaFormal`, `LeituraEntrega`, `ViaLeitura`, exceções, com testes de unidade das invariantes); migration `EntregasFormais` (a única do marco); classificações de só leitura, expurgo e exemplos; nenhuma rota | Domain, Infrastructure (configurações e migration); modelo §2 e §4.5.2, read side §9, segurança §3.3 | F17-48, F17-49 |
| F17b | `PUT`/`DELETE /anexos/{id}/entrega` com a trava (D2), a ordem, os erros e a trilha; sinais da `EntregaFormal` | Application, Infrastructure, Api; contrato §7, §11a, §11e, §13, §14, OpenAPI, segurança §8, estrutura, convenções §1 (código) | F17-02, F17-03, F17-04, F17-05, F17-06, F17-07, F17-10, F17-11, F17-12, F17-13, F17-15 |
| F17c | API da equipe: `entregas` no envio da resposta (D5); `entrega` nos anexos da conversa; `GET /anexos/{id}/entrega` com as leituras | Application, Infrastructure, Api; contrato §7, OpenAPI, read side §8c e §8e | F17-01, F17-08, F17-09, F17-31, F17-32, F17-52 |
| F17d | Leitura pelo portal e pelo link: registro no download (D3) com a trava (D2) e a chave do D4; `entrega` no anexo do portal, sem leituras | Application, Infrastructure, Api; contrato §11e e §12, OpenAPI do portal, segurança §3.3, §6 e §7, modelo §4.5.2 | F17-14, F17-16, F17-17, F17-18, F17-19, F17-20, F17-21, F17-22, F17-23, F17-24, F17-25, F17-26, F17-27, F17-28, F17-45, F17-47, F17-50 |
| F17e | Aviso da primeira leitura: `EntregaLida`, `AvisosDeEntrega`, categoria `ENTREGAS` nas preferências (D7) | Domain, Application, Api; contrato §11 e §12b, OpenAPI, modelo §7 | F17-34, F17-35, F17-36, F17-37, F17-38, F17-39, F17-53 |
| F17f | Filtro `entregaNaoLida` na lista e desempenho (D8: `EXPLAIN` na CI, medição à mão) | Application, Infrastructure, Api, testes de integração; contrato §7, OpenAPI, read side §8e, §9 e §11 | F17-40, F17-41, F17-42, F17-43, F17-51 |
| F17g | Front da equipe: marcar ao enviar e depois, desmarcar, selo e situação na conversa, detalhe com as leituras, filtro na fila, categoria nas preferências | web | F17-29, F17-30, F17-33 |
| F17h | Portal e fechamento: selo e frase no arquivo (conta e link), entregas na tela de aprovação; ajuda, Novidades e captura; spec `Concluída` e `aoConcluirMarco` | web; ajuda, README | F17-44, F17-46 |

Notas da divisão:

- **F17a sem rota:** entrega o domínio, a migration e as classificações, que já têm testes que percorrem todas as entidades (só leitura, expurgo, exemplos). Os cenários dele são os que não pedem rota: F17-48 (o expurgo da trilha roda sobre leituras semeadas pelo domínio) e F17-49 (exemplos e expurgo da empresa). Os demais comportamentos do antigo F17a pedem o `PUT`/`DELETE` e ficam no F17b. As invariantes do D1 (`Marcar` recusa nota INTERNA, mensagem do contato e anexo alheio) têm testes de unidade no F17a; o cenário F17-06/F17-07 fecha no F17b, pela rota.
- **F17-04 no F17b** sem a leitura pelo portal: o teste semeia a `LeituraEntrega` pelo domínio. O F17-14 (corrida) fica no F17d, com os dois caminhos reais.
- **F17-02 no F17b:** o contato baixa pela rota de hoje (que ainda não registra), a equipe marca depois, e o teste confere que não há leitura; o F17-20 do F17d guarda a regra depois que o download passa a registrar.
- **F17-28 no F17d e F17-53 no F17e:** o F17-28 agora só diz que a leitura no só leitura é recebida e registrada (rastro), o que o F17d já verifica; o "nenhum aviso" no só leitura é o F17-53, que só tem o que verificar com o aviso existindo.
- **F17-52 no F17c**, com o `GET /anexos/{id}/entrega`: o anexo da própria empresa que nunca foi entrega e o desmarcado dão `404` pela mesma busca do detalhe (D6).
- **F17-51 no F17f**, com o filtro: `entregaNaoLida` que não é `true` nem `false` → `400 validacao` em `errors.entregaNaoLida`. O parâmetro é lido como texto e convertido na rota com `ErroDeCampo.Criar`: um `bool?` no binding cairia no `BadHttpRequestException`, que dá `400 validacao` sem `errors` (o cenário pede o erro no campo).
- **F17-50 no F17d** (D10), ao lado do F17-27: os dois conferem o nome de quem leu, e o F17d é o primeiro PR com a leitura real e o detalhe já existente (F17c).
- **F17-29, F17-30 e F17-33 no F17g:** o "então" é o que a tela mostra (rótulos, fuso). O F17c entrega os campos e já testa a API; o cenário fecha com o teste do front.
- **F17-44 e F17-46 no F17h:** a API do F17-44 (o `entrega` do portal) vem no F17d, com o F17-45.
- **Casos obrigatórios** sem cenário próprio: `If-Match` não se aplica (D6, sem versão); `400` com `errors` é o F17-08, o F17-09 e o F17-51; o resto está nos cenários.

Dependências reais: F17b, F17c, F17d e F17f dependem do F17a (domínio e tabelas); F17d também do F17b (a trava do D2 é a mesma da desmarcação, e o F17-14 corre os dois caminhos); F17e do F17d (o evento nasce na leitura); F17g do F17b, F17c, F17d, F17e e F17f (rotas, campos, situação, categoria e filtro); F17h do F17d. A série a → b → c → d → e → f → g → h respeita todas.

Conferências manuais:

- **F17a:** aplicar a migration num banco local com dados (`dotnet ef database update`) e conferir que só cria as duas tabelas e os índices (aditiva).
- **F17d:** baixar uma entrega pelo portal com conta e pelo link num navegador, com a CSP de produção, e conferir a leitura no detalhe.
- **F17f:** rodar a categoria `Desempenho` (D8) e anotar o p95 na coluna Teste do F17-43.
- **F17h:** a frase do portal com o nome do portal configurado e sem ele (nome da empresa).

## 4. Registro

Uma linha por PR: o que entrou e as decisões não óbvias que surgiram na implementação.

- 10/12 — rascunho.
- 10/12 — devolução 1 da conferência do plano: F17a dividido em F17a (domínio, migration, classificações) e F17b (rotas de marcar e desmarcar), letras seguintes deslocadas; F17-51 a F17-53 distribuídos; D10 (exclusão do contato) nova.
- 10/12 — F17a. `EntregaFormal` e `LeituraEntrega` no Domain, migration `EntregasFormais` (aditiva, sem FK entre as raízes), filtros de tenant e cliente, classificações de só leitura (`DaEmpresa` e `DaPessoaOuRastro`), expurgo e exemplos; nenhuma rota. Desvios do previsto: `EntregaFormal.GarantirDesmarcavel(bool lida)` é estático (o CA1822 recusou o de instância; a garantia real é a trava do F17b); `LeituraEntrega.Registrar` ainda sem `primeiraDaEntrega`, que entra no F17e com o evento; `RegistrarDeNovo` não volta a `UltimaEm` para um instante anterior; além dos três índices do design, o `AplicarCliente` cria `(tenant_id, cliente_id)` em cada tabela (read side §9). O `ApagadorDeEmpresa` e a remoção dos exemplos pegam as duas tabelas pelo modelo, sem código novo.
- 10/12 — F17b. `PUT`/`DELETE /anexos/{id}/entrega` com a ordem do D6, a trava do D2 (`Persistence/Entregas/EntregasFormais`, `SELECT … FOR UPDATE` pelo `ConsultaSql`), a trilha e os sinais. Decisões: o `DELETE` também responde `422 entrega-nao-permitida` para anexo de nota INTERNA ou do contato (a ordem é a mesma nas duas rotas; a regra virou o estático `EntregaFormal.GarantirPermitida`); as leituras são conferidas numa consulta separada, depois da trava, porque em READ COMMITTED só um comando posterior vê o que a outra transação gravou (convenção §1 e modelo §4.5.2); a marcação fica fora da trava (não há linha ainda) e a corrida de dois `PUT` cai no índice único, tratada como o mesmo estado; a resposta do `PUT` já é o detalhe `EntregaDto` com as leituras (o `GET` vem no F17c); rótulos de `entrega.marcacao` e `entrega.desmarcacao` na tela de auditoria. O 404 de outro cliente só se aplica no contexto do contato: o teste fica com a trava filtrada por cliente no F17d.
- 11/12 — F17c. Campo `entregas` no multipart do envio da resposta (D5): posição do arquivo, conferida antes de qualquer arquivo subir; as entregas e uma linha `entrega.marcacao` por entrega nascem na transação da mensagem, com `MarcadaEm` = `EnviadaEm`. `AnexoConversaDto` com `entrega` só na conversa (tarefa e triagem continuam com `AnexoDto`). `GET /anexos/{id}/entrega` com o detalhe e as leituras; anexo que não é entrega (ou desmarcado, ou de nota INTERNA) dá 404. Desvios: sem a classe `LeituraEntregas` (permissão na rota e `IConsultasEntrega` direto, como o `PUT` do F17b); `entregas` fora do `openapi/interno.json`, porque o multipart é documentado pelo esquema do JSON, onde o campo não existe (só no contrato §7); valor não inteiro dá 400 já na leitura do formulário, antes de procurar a solicitação, como `aguardarCliente` e `visibilidade`. As leituras da conversa são carregadas e agrupadas em memória (read side §8e); se o volume crescer, troca-se por uma projeção da primeira leitura por entrega.
- 11/12 — F17d. O `GET /portal/anexos/{id}/download` (conta e link) registra a leitura da entrega antes da URL: permissão → contato → visibilidade (404 sem gravar) → trava da entrega filtrada pelo cliente do contato → leitura da chave entrega+contato+via numa consulta posterior → grava ou `RegistrarDeNovo` → commit → URL. Anexo comum sai sem trava nem transação; entrega sumida depois da trava (desmarcação venceu) sai como anexo comum; falha na gravação dá 500 sem URL. Via `LINK` quando a sessão tem a solicitação permitida. O caso de uso saiu da `LeituraPortal` para `DownloadPortal` (com `RegistroDeLeitura`); `IEntregasFormais` ganhou `LeituraAsync` e `AdicionarLeitura`. O instante da leitura é lido com a trava tomada, para a última leitura nunca voltar no tempo. `AnexoPortalDto` só ganhou `entrega: boolean`. Partes adiadas pela divisão: o "não sai aviso" do F17-17 (F17e) e o "não volta ao filtro" do F17-50 (F17f).
- 11/12 — F17e. `EntregaLida` sai do `LeituraEntrega.Registrar(..., primeiraDaEntrega)` só quando o `RegistroDeLeitura`, com a trava da entrega tomada, não acha leitura nenhuma da entrega (`LidaAsync`); releitura e segundo contato não emitem, e a corrida de duas primeiras leituras dá um evento só (F17-36). O evento leva também `Em`, o momento da leitura, além dos campos da D7, para a reentrega da outbox não trocar a hora do e-mail. `AvisosDeEntrega`: quem marcou e o responsável de agora, sem repetir, filtrados por `solicitacao.ver`; chave do sino `entrega-lida:{entregaId}`; `CategoriaAviso.Entregas` com e-mail ligado por padrão. Só leitura e demonstração sem código novo (outbox e `PodeAvisarAsync`). O SPA ganhou só a linha da categoria na tela da conta, exigida pelo `Record` das categorias.
- 11/12 — F17f. Filtro `entregaNaoLida` na lista (D8 a): `EXISTS` de entrega da solicitação com `NOT EXISTS` de leitura, pelo LINQ da `ConsultasSolicitacao`, com o filtro global de empresa nas duas subconsultas; vale para o total e a página. O parâmetro é lido como texto (`string` no OpenAPI) para o valor inválido dar `400` em `errors.entregaNaoLida`; `false` ou vazio não filtram, sem distinguir caixa. Sem índice novo: os do F17a bastam. `PlanoFiltroEntregaNaoLidaTests` confere na CI que `entregas_formais` e `leituras_entrega` nunca são lidas inteiras, com a empresa semeada ao lado de outras seis do mesmo volume (com só duas, o Postgres preferia ler as tabelas inteiras; regra na convenção §6). O apoio do `EXPLAIN` saiu para `PlanoDeConsulta.cs`, compartilhado com o teste do F16e. Medição à mão em 11/12/2026 (4 vCPU, 50 mil solicitações, 5 mil entregas, metade lidas, outra empresa ao lado): p95 de 45 ms só com o filtro, 12 ms com os status em aberto e 12 ms com status e ordem por prazo, contra 800 ms do RNF-DES-01.
- 11/12 — F17g. Front da equipe em `EntregasDaConversa.tsx`: selo, situação, ações e a janela "Leituras". A marca do envio fica presa ao arquivo (não à posição) e as posições do campo `entregas` são calculadas no envio. O rótulo da leitura pelo link segue a pergunta 3 aprovada: o nome do contato com ", pelo link" na conversa e a coluna "Por onde" no detalhe. A conversa usa dd/mm hh:mm como as mensagens; o detalhe usa o ano (`dataHoraComAno`), por ser a prova. A tela reordena as leituras pela primeira, sem depender da ordem da API. `avisarFalha(texto)` ao lado do `avisarErro` (convenção §4). A `dataHora` ganhou `hourCycle: 'h23'` (meia-noite como 00:xx). O texto da categoria "Entregas" foi reescrito (ressalva do F17e). Sem E2E: o Playwright do projeto é só a fumaça.
- 12/12 — F17h, último PR. Portal: `AnexosDoPortal.tsx` com o selo "Entrega" e a frase "Ao abrir este arquivo, {prestador} fica sabendo." (o `prestador.nome` do `GET /portal/eu`, que já é o nome do portal ou o da empresa), também como descrição acessível do botão; a tela de aprovação lista as entregas lidas da mesma consulta da conversa, sem rota nova (pergunta 8). Ajuda "Entrega formal", dicas no guia do portal e Novidades. Fora do previsto: a demonstração não tinha anexos, então o `demonstracao.json` ganhou dois PDFs de entrega (um lido) num passo da conversa, com o campo opcional `Anexos` no `PassoFicticio`; a carga da API não os lê, e só o bot da ajuda os cria (multipart com `entregas` e leitura pelo contato). Teste funcional do F17-46 (aprovar sem abrir mantém as entregas não lidas). Spec `Concluída`, README (Status e Roadmap) e `docs/specs/README.md`.

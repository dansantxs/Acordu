# Notas do desenvolvedor — F15l (etapa 4)

Premissas técnicas do PR da conversão da triagem (F15-73, F15-74, F15-78, F15-82, F15-84, F15-99, F15-105; design D10, D14, D15 e §1.2; ADR 0002, 0015, 0016 e 0017). Backend compilado e testado nesta sessão (Postgres e S3Mock por Testcontainers); front com `pnpm test`, `lint`, `format:check` e `build`.

## Camadas

- **Domain:** sem mudança. O item continua imutável e sai inteiro; o contato novo nasce por `Cliente.AdicionarContato` (RF-CLI-02, a mesma regra do cadastro).
- **Application:**
  - `EntradaEmail.Triagem.ConversaoTriagemEmail.ConverterAsync` (classe própria, ao lado do `ComandosTriagemEmail`, para não mexer no construtor que os testes do descarte usam). Reaproveita o núcleo `AberturaPeloContato` (design §1.2): origem EMAIL, título por `ConteudoDaAbertura.Titulo` (F15-11/F15-12), o texto do item como descrição (já limpo na chegada), prioridade MÉDIA, sem responsável, contrato como no portal, anexos como a primeira mensagem EXTERNA do contato no canal E-mail; autor `contato.UsuarioId ?? contato.Id`, como na abertura por e-mail.
  - `RecebimentoAnexos.CopiarDaTriagemAsync`: cópia de cada anexo para `{tenantId}/{solicitacaoId}/{anexoId}` com Id novo, antes do commit; se uma cópia falha, as feitas saem. Os anexos já passaram pela política na chegada e não são conferidos de novo (o `Anexo.Criar` da interação ainda valida os metadados).
  - `IArmazenamentoArquivos.CopiarAsync` (novo): a cópia é no próprio bucket, sem o arquivo passar pela API (`CopyObject` do S3; o R2 aceita com o token *Object Read & Write* que a API já tem, sem mudança no setup).
  - `AcoesAuditoria.TriagemConversao` (`triagem.conversao`), alvo `triagem-email`, `dados` `{ motivo, solicitacaoId, contatoId, contatoCadastrado }` (ids e booleano; sem endereço nem texto, ADR 0008).
- **Infrastructure:** `ArmazenamentoS3.CopiarAsync` (`CopyObjectRequest` no mesmo bucket) e `ArmazenamentoNaoConfigurado.CopiarAsync` (erro claro, como o envio). Nenhuma consulta nova, nenhuma migration.
- **Api:** `POST /triagem-email/{id}/conversao` no grupo da triagem, com `RequirePermissao(solicitacao.criar)`; `201 { solicitacaoId }` com `Location: /api/v1/solicitacoes/{id}` (o design pede `201 { solicitacaoId }`; o `Location` segue o contrato §1).

## Decisões de detalhe

- **Ordem das conferências** (D10, com o corpo encaixado): permissão (`solicitacao.criar`; `cliente.gerenciar` só com `cadastrarRemetente: true`) → item (`404`) → corpo (`400`: `clienteId` ausente ou vazio; nem `contatoId` nem `cadastrarRemetente: true`; os dois) → cliente (`404`) → `contatoId` inativo, de outro cliente ou inexistente (`400` no campo, como no link por solicitação) → cliente inativo (`422 transicao-invalida`) → sem remetente para cadastrar (`422 transicao-invalida`) → e-mail já de contato ativo (`EmailDuplicadoException`, `422 validacao`) → só leitura no `SaveChanges` → corrida (`409 triagem-ja-tratada`). O corpo vem antes do cliente porque sem `clienteId` não há o que procurar; D10 põe "campos" depois do cliente, e o `contatoId` continua lá.
- **`cadastrarRemetente: false` sem `contatoId`** é o mesmo "nem um nem outro" (`400` no `contatoId`). Com os dois, o erro vai no `cadastrarRemetente`.
- **Item sem remetente** (`From` inválido, vazio ou com vários endereços) e `cadastrarRemetente: true`: `422 transicao-invalida` ("chegou sem um remetente que possa virar contato"). É regra sobre o item, não erro de campo do corpo; converter com um contato escolhido segue valendo.
- **Nome do contato cadastrado:** o nome do `From`; sem ele, a parte do e-mail antes do `@` (o nome do contato é obrigatório e o e-mail inteiro pode passar dos 200 caracteres do nome).
- **Recusados na chegada:** a conversão grava a mesma nota do sistema da abertura por e-mail (D15), para a equipe não perder a lista quando o item sai. O aviso de recebida **não** lista os recusados: o contato escolhido pode não ser quem mandou, e a lista do F15-15 é lida do registro de entrada da abertura, que a conversão não tem.
- **Sem o fio do e-mail (D4):** o item não guarda o `Message-ID` (D10), então o aviso de recebida sai com o assunto de sempre, fora da conversa do programa de e-mail do remetente; a `ConversaPorEmail` nasce no primeiro aviso, como em qualquer solicitação, se o recebimento estiver ligado. Guardar o `Message-ID` no item pediria migration e só serviria quando o contato escolhido é o próprio remetente.
- **Aviso à equipe:** `abertaPor` nulo, como na abertura por e-mail (o núcleo é o mesmo): o e-mail interno diz "pelo cliente, por e-mail" e, sem liberação, só vai ao criador (F15-17, F15-105). Quem converteu também é avisado, como qualquer pessoa com `solicitacao.editar`.
- **Arquivos:** cópias antes do commit; falha da gravação (qualquer uma, inclusive a corrida e o só leitura) tira as cópias e deixa os originais; depois do commit, os originais saem em melhor esforço (como no descarte). A corrida usa o mesmo `ITriagemEmail.SaiuNoMeio` do F15k.
- **Regras do F15m seguidas já no caminho da conversão** (com teste, sem fechar os cenários): `404` do cliente de outra empresa (F15-101), `400` do contato que não serve (F15-102), trilha (F15-104), só leitura e corrida pelo mesmo caminho do descarte (F15-80, F15-81; o teste de unidade cobre a corrida e a falha de gravação).

## Testes

- Unidade (`ConversaoTriagemEmailTests`, Application): cada cenário, a ordem das recusas, a trilha, as cópias e a remoção dos originais, a corrida, a falha de gravação e a cópia que falha. `ArmazenamentoFalso` (Falsos) ganhou `Copiadas` e `FalharNaCopia`.
- Funcional (`ConversaoTriagemEmailTests`, Api): F15-73 (detalhe, conversa da equipe, anexos na chave da solicitação com o conteúdo, item e arquivos fora da triagem, aviso ao contato escolhido e nada ao remetente; contrato e SLA; aviso à equipe), F15-74 (contato novo; o próximo e-mail dele abre solicitação e não vai à triagem), F15-82 (papel "Atendente" com `solicitacao.criar` sem `cliente.gerenciar`: `403` cadastrando, `201` com contato existente), F15-84, F15-99, F15-78 (e o cliente de outra empresa), F15-105, `400` com `errors`, `403` do Leitor e do contato do portal, portal sem a nota do sistema e o contrato do portal sem a conversão.
- Integração: `ArmazenamentoS3Tests.Copiar_ObjetoDaTriagem_DestinoComOMesmoConteudoEOrigemFica` (S3Mock).
- Os dublês de storage dos outros testes (`RecebimentoAnexosTests`, `ComandosEntradaEmailTests`, `TriagemEmailTests` da integração, `ArmazenamentoDeTeste`) só ganharam o método novo da interface.

## Documentos

- Contrato §11a (`triagem.conversao`) e §18 (rota, corpo, efeitos, ordem das recusas); segurança §3.1, §7 e §8; modelo de domínio §4.15 (saída por conversão); OpenAPI interno e tipos do front.
- Front: rótulo e frase de `triagem.conversao` na tela da auditoria (`features/auditoria/acoes.ts`, com teste). A tela de detalhe e as ações são do F15o; sem nota de Novidades (nenhuma tela nova).
- Sem mudança: ERS (RF-SOL-15 já descreve a conversão e a permissão), read side (nenhuma consulta nova), convenções (nenhuma regra nova), BPMN ("Converter" já desenhado no F15k), deploy e setup (sem variável; o token do R2 já permite a cópia), ADRs, estrutura do repositório (a pasta `Triagem/` já cita a conversão).

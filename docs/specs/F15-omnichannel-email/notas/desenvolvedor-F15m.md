# Notas do desenvolvedor — F15m (etapa 4)

Premissas técnicas do PR da junção e das regras comuns da triagem (F15-75, F15-80, F15-81, F15-83, F15-100, F15-101, F15-102, F15-104, F15-106; design D10, D15 e §1.2; ADR 0002, 0015, 0016 e 0017). Backend compilado e testado nesta sessão (Postgres e S3Mock por Testcontainers); front com `pnpm test`, `lint`, `format:check` e `build`.

## Camadas

- **Domain:** sem mudança. A mensagem nasce por `Interacao.Registrar` (pelo núcleo da resposta) e a nota por `RegistrarNotaDoSistema`; o item continua imutável e sai inteiro.
- **Application:**
  - `EntradaEmail.Triagem.JuncaoTriagemEmail.JuntarAsync` (classe própria, como a `ConversaoTriagemEmail`), pelo núcleo `RespostaPeloContato` (design §1.2): mensagem EXTERNA do contato escolhido, canal EMAIL, autor `contato.UsuarioId ?? contato.Id`, com o mesmo `InteracaoRegistrada` da resposta por e-mail. Daí vêm, sem código novo, a retomada de AGUARDANDO_CLIENTE (F15-31), a RESOLVIDA que continua RESOLVIDA (F15-32), os avisos ao responsável e aos seguidores com preferência e liberação e nenhum aviso ao contato (F15-56, F15-106).
  - `CopiaDosAnexosDaTriagem` (interna, comum à conversão e à junção): a cópia que falha com o item já fora da triagem vira `TriagemJaTratadaException`.
  - `ITriagemEmail.ExisteAsync` (novo): o item lido de novo do banco, sem a unidade de trabalho.
  - `AcoesAuditoria.TriagemJuncao` (`triagem.juncao`), alvo `triagem-email`, `dados` `{ motivo, solicitacaoId, interacaoId, contatoId }` (ids; sem endereço nem texto, ADR 0008).
- **Infrastructure:** `TriagemEmail.ExisteAsync` (`AsNoTracking().AnyAsync`, sob os filtros do tenant). Nenhuma migration.
- **Api:** `POST /triagem-email/{id}/juncao` `{ solicitacaoId, contatoId }` → `201 { interacaoId }`, com `Location: /api/v1/solicitacoes/{solicitacaoId}/interacoes` (não há rota de uma interação só; a conversa é o recurso mais próximo). `RequirePermissao(solicitacao.criar)` na rota; `solicitacao.comentar` conferida pela Application (como o `cliente.gerenciar` da conversão).
- **Web:** rótulo e frase de `triagem.juncao` na auditoria (`features/auditoria/acoes.ts`, com teste). A tela da junção é do F15o.

## Decisões de detalhe

- **Ordem das recusas da junção** (D10, com o corpo encaixado como na conversão): `403` (`solicitacao.criar`, depois `solicitacao.comentar`) → `404` item → `400` corpo (`solicitacaoId` ausente ou vazio; `contatoId` ausente ou vazio) → `404` solicitação (de outra empresa ou que não existe, F15-101) → `400` no `contatoId` (inativo, de outro cliente ou que não existe, F15-102) → `422 transicao-invalida` (cliente da solicitação inativo; item sem texto nem anexo) → `409 solicitacao-encerrada` (F15-100) → gravação (`422 empresa-somente-leitura`, F15-80; `409 triagem-ja-tratada`, F15-81).
- **Junção a cliente inativo** (plano-2, ressalva 6): `422 transicao-invalida`, como a conversão com cliente inativo (F15-84). A resposta por e-mail de contato de cliente inativo vai à triagem; juntar seria contornar isso.
- **Contato:** qualquer contato ativo do cliente da solicitação, não só o dela, como a resposta por e-mail aceita o colega (F15-38). O contato da solicitação não muda.
- **Item sem texto nem anexo** (só recusados, ou vazio; a resposta vazia de quem não é contato vai à triagem, F15-39): `422 transicao-invalida` ("não tem texto nem anexo para juntar"). Uma mensagem vazia não existe no domínio, e juntar só a nota do sistema não seria uma mensagem do contato; o caminho é descartar.
- **Recusados:** a junção grava a mesma nota do sistema da resposta (D15), sem o `aviso-anexos-recusados` do F15-34: o F15-106 diz que nenhum aviso sai ao contato escolhido, e quem mandou pode não ser ele.
- **Corrida na cópia dos anexos** (achado deste PR, vale também para a conversão do F15l): quem perde a corrida pode ler o item antes de o vencedor gravar e copiar os anexos depois de o vencedor apagar os arquivos (depois do commit). A cópia falhava com `IOException` e a rota respondia `500`, contra o F15-81. Agora, se a cópia falha e o item já não está no banco, é `409 triagem-ja-tratada`; com o item ainda lá, a falha passa como veio. O teste funcional das três ações ao mesmo tempo achou o caso (1 em 3 rodadas antes; 0 em 6 depois).
- **F15-83 "abre"**: a leitura do item que já saiu já era `404` desde o F15k; o teste das regras comuns confere o `GET` e as três ações depois de cada forma de saída (convertido, juntado, descartado, diário).
- **BPMN:** sem mudança. O design §2 não lista o F15m; a tarefa "Tratar e-mail não identificado (triagem)" já é o passo da equipe, e juntar não cria passo, papel nem status (a mensagem entra na conversa que já existe).

## Testes

- Unidade (`JuncaoTriagemEmailTests`, Application): F15-75 (mensagem, autor com e sem conta, colega, só texto, só anexos, evento), nota dos recusados, `403` sem `solicitacao.comentar` e sem `solicitacao.criar`, F15-83, F15-101, corpo inválido, F15-102, cliente inativo, item vazio, F15-100 (FECHADA e CANCELADA), F15-104, F15-81 (gravação e cópia), F15-80 (só leitura na gravação). `ConversaoTriagemEmailTests.ConverterAsync_ItemSaiuAntesDaCopia_TriagemJaTratadaSemGravar` (acrescentado; os demais da conversão sem mudança).
- Funcional (`JuncaoTriagemEmailTests`, Api): F15-75 (com F15-30, F15-31, F15-32, colega, portal sem a nota), F15-100, F15-106 (liberada e não liberada), `403` (sem `solicitacao.comentar`, Leitor, contato do portal), `400` com `errors`, cliente inativo, item vazio, contrato do portal sem a junção.
- Funcional (`RegrasComunsTriagemEmailTests`, Api), cada teste pelos três caminhos: F15-80 (VENCIDA e CANCELADA), F15-81 (seis ações ao mesmo tempo), F15-83 (quatro formas de saída), F15-101, F15-102, F15-104.
- Integração: `TriagemEmailTests.ExisteAsync_ItemTratadoPorOutroContexto_FalsoMesmoComOItemCarregado`.

## Documentos

- Contrato §11a (`triagem.juncao`) e §18 (rota, corpo, efeitos, ordem das recusas, corrida na cópia); segurança §3.1 e §8; modelo de domínio §4.15 (saída por junção); estrutura do repositório (pasta `Triagem/`); OpenAPI interno e tipos do front.
- Sem mudança: ERS (RF-SOL-15 já descreve a junção e a permissão), read side (nenhuma consulta nova), convenções (nenhuma regra nova), BPMN (acima), deploy e setup (nada novo), ADRs.

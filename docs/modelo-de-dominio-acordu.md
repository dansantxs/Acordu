# Acordu — Modelo de Domínio Detalhado (v1)

| | |
|---|---|
| **Versão** | 0.2 |
| **Data** | 02/10/2026 |
| **Bounded context** | Atendimento e Execução de Serviços (único no v1) |
| **Base** | `ERS-acordu-v1.md` |
| **Natureza** | Especificação de modelo. Operações são contratos (assinaturas), **sem implementação** — guia para a codificação. |

---

## 1. Princípios de modelagem

Princípios:

- **Agregados pequenos.** Coleções que crescem sem limite (interações, apontamentos, ajustes) viram agregados próprios.
- **Referência por Id entre agregados.** Nunca navegação de objeto entre raízes.
- **Encapsulamento.** Sem setters públicos; estado muda por métodos que protegem invariantes; criação por *factory method*.
- **Value objects imutáveis**, comparados por valor.
- **`TenantId` em toda raiz**, definido na criação e imutável. Raízes ligadas a um cliente carregam também **`ClienteId`** (ADR 0002 — escopo do portal).
- **Tempo é `Duracao` em minutos inteiros**, nunca `double` (ADR 0004). É o `Dinheiro` do Acordu.
- **Instantes em UTC** (`DateTimeOffset`); datas civis (`DateOnly`) só onde o conceito é um dia (prazo de tarefa, data do apontamento, data de referência de recorrência).
- **O domínio não lê relógio.** Todo método que depende do "agora" recebe o instante como parâmetro (`agora: DateTimeOffset`). Isso torna o núcleo determinístico e testável.

---

## 2. Diagrama de classes

```plantuml
@startuml
hide empty members
skinparam classAttributeIconSize 0

class Cliente <<aggregate root>> {
  +Id, TenantId
  +Nome: string
  +Documento: string? (CPF/CNPJ, sem pontuação, maiúsculas)
  +Observacoes: string?
  +Ativo: bool
  +RazaoSocial, InscricaoEstadual, Email, Telefone: string?
  +Endereco: Endereco? (VO: Cep, Logradouro, Numero?, Complemento?, Bairro?, Cidade, Uf)
  +ResponsavelId: Guid? (equipe; conferido na Application)
  +Etiquetas: string[] (até 10)
  +Exemplo: bool (dados de exemplo, F14r)
  +Contatos: Contato[]
  --
  +Criar(id, tenantId, nome, documento?, observacoes?): Cliente
  +Editar(nome, documento?, observacoes?)
  +DefinirCadastro(razaoSocial?, inscricaoEstadual?, email?, telefone?, endereco?)
  +DefinirResponsavel(responsavelId?)
  +DefinirEtiquetas(etiquetas)
  +AdicionarContato(nome, email, telefone?, cargo?): Contato
  +AtualizarContato(contatoId, ...)
  +InativarContato(contatoId) / ReativarContato(contatoId)
  +VincularUsuarioAoContato(contatoId, usuarioId)
  +AnonimizarContato(contatoId, em, numero?): bool
  +MarcarComoExemplo()
  +Inativar() / Reativar()
}
class Contato <<entity>> {
  +Id, Nome, Email, Telefone?, Cargo?
  +UsuarioId: Guid?
  +Ativo: bool
  +AnonimizadoEm?, NumeroAnonimizacao?
}

class Contrato <<aggregate root>> {
  +Id, TenantId, ClienteId
  +Tipo: TipoContrato
  +Vigencia: Periodo
  +Franquia: Duracao?
  +Sla: PoliticaSla
  +Status: StatusContrato
  --
  +Criar(...): Contrato
  +AlterarFranquia(franquia)
  +DefinirSla(politica)
  +AlterarFimVigencia(fim?)
  +Suspender() / Reativar() / Encerrar(data)
  +EstaVigenteEm(data): bool
}

class AjusteSaldo <<aggregate root>> {
  +Id, TenantId, ClienteId, ContratoId
  +Quantidade: Duracao (+/-)
  +Motivo: string
  +Data: DateOnly
  +AutorId: Guid
  --
  +Registrar(id, contrato, quantidade, motivo, data, autorId): AjusteSaldo
}

class Solicitacao <<aggregate root>> {
  +Id, TenantId, ClienteId
  +Numero: int
  +ContatoId?, ContratoId?, CategoriaId?
  +Titulo, Descricao
  +Prioridade: Prioridade
  +Status: StatusSolicitacao
  +Origem: OrigemSolicitacao
  +ResponsavelId: Guid?
  +Sla: RelogioSla?
  +Solucao: Solucao?
  +AbertaEm, PrimeiraRespostaEm?
  +ResolvidaEm?, FechadaEm?, CanceladaEm?
  +MotivoCancelamento?
  --
  +Abrir(..., contratoId?, politicaSla?, agora, calendario): Solicitacao
  +Editar(titulo, descricao?)
  +DefinirCategoria(categoriaId?)
  +Atribuir(responsavelId?)
  +Repriorizar(prioridade, politicaSla?, calendario)
  +Iniciar(agora)
  +AguardarCliente(agora)
  +AguardarTerceiro(agora)
  +Retomar(agora, calendario)
  +RegistrarPrimeiraResposta(agora)
  +Resolver(solucao, agora, calendario)
  +Reabrir(motivo, agora, calendario)
  +Fechar(agora)
  +Cancelar(motivo, agora)
  +StatusExterno: StatusExterno
  +SituacaoSla(agora, calendario): SituacaoSla
}

class Interacao <<aggregate root>> {
  +Id, TenantId, ClienteId, SolicitacaoId
  +AutorId: Guid
  +AutorEhCliente: bool
  +Texto: string?
  +Visibilidade: Visibilidade
  +Canal: CanalMensagem
  +RegistradaEm
  +Anexos: Anexo[]
  --
  +Registrar(..., visibilidade, canal, anexos: NovoAnexo[], politica: PoliticaAnexos, agora): Interacao
  +RegistrarNotaDoSistema(..., autorId, texto, canal, agora): Interacao
}

class EntregaFormal <<aggregate root>> {
  +Id, TenantId, ClienteId, SolicitacaoId
  +InteracaoId, AnexoId
  +EnviadaEm, MarcadaPorId, MarcadaEm
  --
  +Marcar(id, interacao, anexoId, marcadaPorId, agora): EntregaFormal
  +{static} GarantirPermitida(interacao, anexoId)
  +{static} GarantirDesmarcavel(lida)
}

class LeituraEntrega <<aggregate root>> {
  +Id, TenantId, ClienteId, SolicitacaoId
  +EntregaId, ContatoId
  +Via: ViaLeitura
  +PrimeiraEm, UltimaEm
  --
  +Registrar(id, entrega, contatoId, via, agora): LeituraEntrega
  +RegistrarDeNovo(agora)
}

class Tarefa <<aggregate root>> {
  +Id, TenantId, ClienteId?
  +Titulo, Descricao
  +Status: StatusTarefa
  +ResponsavelId?, Prazo: DateOnly?
  +Estimativa: Duracao?
  +PlanejadaPara: DateOnly?
  +SolicitacaoId?, ProjetoId?
  +RecorrenciaId?, DataReferencia?
  +VisivelCliente: bool
  +ConcluidaEm: DateTimeOffset?
  +Checklist: ItemChecklist[]
  --
  +Criar(...) / CriarDeRecorrencia(...)
  +Editar(titulo, descricao?) / Atribuir(responsavelId?)
  +DefinirPrazo(prazo?) / DefinirEstimativa(estimativa?)
  +Planejar(dia?)
  +Iniciar() / Retornar() / Concluir(agora) / Reabrir() / Cancelar()
  +AdicionarItem(texto) / EditarItem(id, texto)
  +MarcarItem(id, feito) / RemoverItem(id)
  +TornarVisivelAoCliente(bool)
}

class Projeto <<aggregate root>> {
  +Id, TenantId, ClienteId
  +ContratoId?, Nome
  +Inicio?, Prazo: DateOnly?
  +Estimativa: Duracao?
  +Status: StatusProjeto
  --
  +Criar(...) / Editar(nome, prazo?, estimativa?, inicio?)
  +AlterarContrato(contratoId?)
  +Concluir() / Cancelar()
}

class Apontamento <<aggregate root>> {
  +Id, TenantId, ClienteId?
  +TarefaId, UsuarioId, ContratoId?
  +Data: DateOnly
  +Duracao: Duracao
  +Descricao, DescricaoExterna?
  +Faturavel, VisivelCliente: bool
  --
  +Registrar(..., periodosFechados: MesReferencia[])
  +Editar(..., periodosFechados)
  +Excluir(periodosFechados)
}

class Cronometro <<aggregate root>> {
  +Id, TenantId, UsuarioId (único por tenant)
  +TarefaId, IniciadoEm
  --
  +Iniciar(...) / Parar(agora): Duracao
}

class RecorrenciaTarefa <<aggregate root>> {
  +Id, TenantId, ClienteId?
  +Etiqueta?, ContratoId?, TipoContrato?
  +Modelo: ModeloTarefa
  +Regra: RegraRecorrencia
  +ProximaData: DateOnly?
  +Status: StatusRecorrencia
  --
  +Criar(..., clienteId, contratoId?, ...) / CriarPorEtiqueta(..., etiqueta, tipoContrato?, ...)
  +AlterarModelo(modelo) / AlterarRegra(regra, hoje)
  +AlterarContrato(contratoId?) / AlterarEtiqueta(etiqueta) / AlterarTipoContrato(tipo?)
  +Pausar() / Retomar(hoje) / Encerrar()
  +ProximaDevida(hoje): DateOnly? / ConcluirOcorrencia(data)
}

class AcessoPortal <<aggregate root>> {
  +Id, TenantId, ClienteId
  +SolicitacaoId, ContatoId
  +TokenHash, EmitidoEm, ExpiraEm, RevogadoEm?
  --
  +Emitir(..., agora, validade): AcessoPortalEmitido(acesso, token)
  +HashDoToken(token): string
  +Validar(token, agora): bool
  +EstaValido(agora): bool
  +Revogar(agora)
}

class ConvitePortal <<aggregate root>> {
  +Id, TenantId, ClienteId
  +ContatoId, Escopo: EscopoPortal, CriadoEm
  +TokenHash?, ExpiraEm?, AceitoEm?, UsuarioId?, RevogadoEm?
  --
  +Criar(..., escopo, agora)
  +GerarToken(agora): string
  +Validar(token, agora): bool
  +Aceitar(token, usuarioId, agora)
  +AlterarEscopo(escopo)
  +Revogar(agora)
}

class ConversaPorEmail <<aggregate root>> {
  +Id, TenantId, ClienteId
  +SolicitacaoId, Token, MessageIdOrigem?, AssuntoOrigem?, CriadaEm
  --
  +Criar(..., solicitacaoId, agora)
  +DaAberturaPorEmail(..., messageId, assunto, agora)
  +SortearToken(): string
  +TokenValido(token): bool
}

class EmailRecebido <<aggregate root>> {
  +Id, TenantId
  +ChaveEntrada, RemetenteHash?, RecebidoEm, Resultado
  +SolicitacaoId?, Recusados: AnexosRecusados?, ItemTriagemId?
  --
  +Registrar(..., chaveEntrada, remetenteHash, resultado, agora, solicitacaoId?, recusados?, itemTriagemId?)
  +RegistrarResposta(..., chaveEntrada, remetenteHash, agora, solicitacaoId, contatoId, recusados?)
  +Reter(..., chaveEntrada, remetenteHash, agora, primeiroDaHora)
}

class ItemTriagemEmail <<aggregate root>> {
  +Id, TenantId
  +RemetenteEmail?, RemetenteNome?, Assunto?, Texto?, RecebidoEm
  +Motivo: MotivoTriagem, ClientesPossiveis: Guid[], SolicitacaoRespondidaId?
  +Anexos: Anexo[], Recusados: AnexosRecusados?
  --
  +Receber(..., motivo, clientesPossiveis, anexos, recusados, politica, agora, solicitacaoRespondidaId?)
}

class CalendarioUtil <<aggregate root>> {
  +TenantId (chave)
  +FusoHorario: string
  +Expediente: JanelaDiaria[7]
  +Feriados: DateOnly[]
}

class Duracao <<value object>> {
  +Minutos: int
}
class PoliticaSla <<value object>>
class RelogioSla <<value object>>
class Solucao <<value object>> {
  +Problema?, Causa?, Texto
}

class CalculadoraSla <<domain service>>
class GeradorDeDatas <<domain service>>

Cliente *-- Contato
Tarefa ..> Solicitacao : ref por Id
Tarefa ..> Projeto : ref por Id
Tarefa ..> RecorrenciaTarefa : ref por Id
Apontamento ..> Tarefa : ref por Id
Apontamento ..> Contrato : ref por Id
Interacao ..> Solicitacao : ref por Id
EntregaFormal ..> Interacao : ref por Id (anexo)
LeituraEntrega ..> EntregaFormal : ref por Id
ConversaPorEmail ..> Solicitacao : ref por Id
Solicitacao ..> Contrato : ref por Id
AjusteSaldo ..> Contrato : ref por Id
@enduml
```

---

## 3. Decisões-chave de fronteira

### 3.1 `Interacao` fora de `Solicitacao`
Uma solicitação pode ter dezenas de comentários e anexos; mudar o status não deve carregar todos. `Interacao` é agregado próprio referenciando `SolicitacaoId`.

**Consequência:** a regra "primeira resposta = primeiro comentário EXTERNO da equipe" cruza agregados. É orquestrada na Application: ao registrar uma interação externa de autor interno, o handler chama `solicitacao.RegistrarPrimeiraResposta(agora)`, que é idempotente (só grava na primeira vez). O mesmo handler move AGUARDANDO_CLIENTE → EM_ANDAMENTO quando o **cliente** responde (RF-POR-05) e ABERTA → EM_ANDAMENTO quando a **equipe** responde ao cliente (F11-05). `AndamentoPelaTarefa` (manipulador de `TarefaCriada` e `TarefaStatusAlterada` para FAZENDO, que agora levam o `SolicitacaoId`) põe a solicitação ABERTA EM_ANDAMENTO (F11-18, F11-19). Resolver ou cancelar com as tarefas abertas é o caso de uso `TarefasAbertas`, chamado antes da transição na mesma transação. `Solicitacao.GarantirConversaAberta(doCliente, visibilidade, comAnexos)` (RF-SOL-13) recusa, com `SolicitacaoEncerradaException`, o que não for nota interna sem anexo em FECHADA ou CANCELADA; os casos de uso da equipe e do portal chamam antes de enviar os arquivos. "Enviar e aguardar" (F11-04) chama `AguardarCliente(agora, avisoNaMensagem: true)` no caso de uso, antes de salvar; o evento `SolicitacaoStatusAlterado.AvisoNaMensagem` evita o segundo e-mail ao contato.

### 3.2 `Apontamento` e `AjusteSaldo` fora de `Contrato`
Crescem sem limite. **Consumo do contrato não é estado**: é read model (soma de apontamentos faturáveis + ajustes no período) — ver `read-side-acordu-v1.md` (a escrever). Não existe `Contrato.Consumo()`.

### 3.3 `Contato` dentro de `Cliente`
Coleção pequena e com invariante local (e-mail único entre os contatos ativos do cliente). Referenciado de fora por `ContatoId`. O contato nunca é apagado: a pedido do titular ele é **anonimizado** (RF-CLI-12, F22), a linha e o Id ficam e o histórico do trabalho continua apontando para eles.

### 3.4 `Cronometro` como agregado por usuário
A invariante "no máximo um cronômetro ativo por usuário" (RF-APT-02) vira índice único `(TenantId, UsuarioId)`; o agregado tem Id próprio, como os demais. Existir = estar ativo: a Application remove o registro ao parar ou descartar. `Parar(agora)` devolve a `Duracao` arredondada ao minuto mais próximo (mínimo 1 min), sem cortar em 24h; a Application cria o `Apontamento`, que rejeita acima de 24h (o usuário aponta à mão ou descarta). F12a: `Iniciar` recebe o instante de início, que pode ser anterior (a Application, que tem o relógio, limita a 12 h e recusa o futuro); a duração escolhida ao parar substitui a do `Parar`, e o apontamento sai no dia do início no fuso do tenant. F12e: o serviço de domínio `CronometroEsquecido` (puro, como a `CalculadoraSla`) diz se o cronômetro ficou ligado (30 min depois do fim do expediente do dia do início, ou 10 h) e a duração sugerida até esse fim, só quando ele já passou.

### 3.5 Número de protocolo
Sequencial por tenant, gerado na Infrastructure (`IGeradorProtocolo`: tabela `contadores` com `INSERT ... ON CONFLICT DO UPDATE ... RETURNING` na transação da unidade de trabalho — o lock da linha serializa criações concorrentes e o rollback devolve o número, sem buracos). O domínio recebe o número pronto em `Abrir`; invariante: `Numero > 0` e imutável.

---

## 4. Agregados em detalhe

### 4.1 Cliente
- **Invariantes:** nome obrigatório; documento opcional, CPF ou CNPJ com dígitos verificadores válidos, guardado sem pontuação e em maiúsculas (o CNPJ alfanumérico, IN RFB 2.229/2024, tem letras nas 12 primeiras posições; o valor de cada caractere no cálculo dos verificadores é o código ASCII menos 48); e-mail de contato válido, normalizado em minúsculas e único entre contatos ativos do cliente (`EmailDuplicadoException`; o e-mail de um contato inativo pode ser reutilizado); contato inativo não pode ser vinculado a usuário, nem um contato já vinculado a outro usuário (`TransicaoInvalidaException`).
- Campos do ERS: `Observacoes` no cliente (RF-CLI-01) e `Cargo` no contato (RF-CLI-02). O Id do contato é gerado pelo cliente.
- `VincularUsuarioAoContato` é chamado quando o contato aceita o convite do portal (RF-CLI-03); `DesvincularUsuarioDoContato`, quando o acesso é revogado (o contato pode ser convidado de novo, inclusive com outra conta).
- **`AnonimizarContato(contatoId, em, numero?)`** (RF-CLI-12, F22a; design do F22, D3): o nome vira o rótulo "Contato removido N", o e-mail fica vazio, telefone, cargo e `UsuarioId` ficam nulos, o contato fica inativo e ganha `AnonimizadoEm` e `NumeroAnonimizacao`. Vale para contato ativo ou inativo, também de cliente inativo. N é o maior número do cliente mais um; o número dado de fora (o refazer depois de uma restauração, F22c) não pode ser menor que 1 nem de outro contato (`ArgumentException`), e o índice único `(cliente_id, numero_anonimizacao)` barra duas anonimizações simultâneas com o mesmo. Já anonimizado → `false`, e nada muda. Não tem volta: editar, reativar e ligar conta a ele → `TransicaoInvalidaException`; a mesma pessoa entra de novo como contato novo.
- Inativar cliente não apaga histórico; a Application bloqueia novas solicitações para cliente inativo. O cliente inativo também não recebe contato novo nem reativa contato (#394); editar e inativar os que já tem continuam valendo.
- **`Exemplo`** (RF-EMP-05, F14r; design do F14, D13): cliente dos dados de exemplo, marcado só pela carga (`MarcarComoExemplo`; nada desmarca). Tudo o que tem o `ClienteId` dele é exemplo, inclusive o que a equipe criou dentro dele, e sai com ele quando os exemplos são apagados (`ComandosExemplos`, read side §8b). A carga monta as raízes pelas fábricas do domínio (`CargaDosDadosFicticios`, Application) a partir do `demonstracao.json` e descarta os eventos delas antes de gravar: nada vai à outbox, e o que os manipuladores da transação fariam (primeira resposta, solicitação que sai de ABERTA pela tarefa, §3.1) é aplicado na própria carga.

### 4.2 Contrato
- **Invariantes:**
  - `MENSAL_FIXO`: franquia opcional (> 0 se informada).
  - `BANCO_HORAS`: franquia **obrigatória** (saldo inicial contratado).
  - `AVULSO`: sem franquia.
  - `Vigencia.Fim ≥ Vigencia.Inicio`.
  - `PoliticaSla` completa: um prazo de primeira resposta e um de resolução para cada `Prioridade`; resolução ≥ primeira resposta.
- **Transições:** ATIVO ↔ SUSPENSO; ATIVO/SUSPENSO → ENCERRADO (final).
- **Regra entre contratos** (RF-CTR-02 — no máximo um ATIVO de cada tipo por cliente no mesmo período): envolve vários agregados → verificada na Application antes de criar/reativar, com índice parcial de apoio no banco.

| Operação | Invariante protegida |
|---|---|
| `Criar` | tipo × franquia coerentes; vigência válida; SLA completo |
| `AlterarFranquia` | coerência com o tipo; contrato não ENCERRADO |
| `DefinirSla` | política completa; contrato não ENCERRADO |
| `AlterarFimVigencia` | fim ≥ início; contrato não ENCERRADO (alimenta o `PATCH` de vigência) |
| `Suspender`/`Reativar`/`Encerrar` | transições válidas; `Encerrar(data)` fecha a vigência em `data` sem nunca estendê-la |

- Operação em contrato ENCERRADO lança `TransicaoInvalidaException`; franquia incoerente com o tipo lança `ContratoIncoerenteException`.
- `EstaVigenteEm(data)` = ATIVO **e** `Vigencia.Contem(data)` (SUSPENSO não está vigente).
- **Períodos fechados** (RF-APT-05) ficam no próprio contrato (`PeriodosFechados`, `date[]` com o primeiro dia de cada mês; cresce 12 por ano). `FecharPeriodo(mes, hoje)` aceita só mês anterior ao de `hoje` e dentro da vigência, em qualquer status (contrato encerrado ainda tem meses a apurar); repetir não muda nada. A Application passa `PeriodosFechados` ao `Apontamento`.

### 4.2.1 AjusteSaldo
- `Registrar` recebe o `Contrato` (só leitura): herda `TenantId`/`ClienteId` dele e valida localmente que é **BANCO_HORAS**, não ENCERRADO e que `data ≥ Vigencia.Inicio` (`ContratoIncoerenteException`).
- Quantidade ≠ 0 (`DuracaoAssinada`), motivo obrigatório (≤ 1.000) e `AutorId` obrigatório (RF-CTR-06: "com motivo e autor").

### 4.3 Solicitacao
- **Invariantes:** título obrigatório (≤ 200); descrição opcional (≤ 10.000); cliente obrigatório; `Numero > 0`; contrato e `PoliticaSla` informados juntos ou nenhum (sem contrato não há SLA); se houver contrato, deve ser do mesmo cliente e vigente (checado na Application, que carrega o contrato); `Solucao` obrigatória para resolver; motivo obrigatório para cancelar e **sempre** para reabrir (equipe ou reprovação do cliente).
- **Fechamento automático (RF-SOL-09):** job diário fecha a RESOLVIDA cujo `ResolvidaEm` tem `Tenant.DiasFechamentoAutomatico` dias corridos ou mais (não dias úteis: é o prazo que o cliente entende). Agido pelo sistema, sem usuário; reprovar antes disso reabre e zera `ResolvidaEm`.
- **Reabrir** descarta `Solucao` e `ResolvidaEm` (a solução reprovada não deve aparecer em "semelhantes"). A janela de N dias (RF-SOL-10) é garantida pela Application e pelo fechamento automático.
- **Edições** (`Editar`, `DefinirCategoria`, `Atribuir`) são permitidas em qualquer estado não final; `Repriorizar` também não é permitido em RESOLVIDA. Fora disso → `TransicaoInvalidaException`.
- **`PrimeiraRespostaEm`** fica na própria solicitação (não no relógio): é registrada mesmo sem contrato. `RegistrarPrimeiraResposta` é idempotente.
- **Origem (`OrigemSolicitacao`):** INTERNA (a equipe), PORTAL (o contato no portal), EMAIL (o contato pelo endereço de entrada, F15f) e WHATSAPP (#184). Na abertura pelo contato, portal ou e-mail, o núcleo é um só (`AberturaPeloContato`, Application; design do F15, §1.2): o próximo protocolo, o contato como contato da solicitação, sem responsável nem categoria e o contrato como no portal (o único ATIVO vigente do cliente; senão sem SLA); por e-mail, prioridade MÉDIA, o título do assunto sem os prefixos de resposta e encaminhamento (até 200, "E-mail sem assunto" quando não sobra nada) e a descrição do texto do corpo (até 10.000; F15-10 a F15-13). A origem aparece na lista e no detalhe da equipe (F15-29). A resposta do contato também tem um núcleo só (`RespostaPeloContato`, Application; F15i): mensagem EXTERNA do contato no canal por onde ele falou (PORTAL ou EMAIL), com `GarantirConversaAberta` antes; a retomada, os avisos e o prazo do fechamento seguem do `InteracaoRegistrada`, iguais nos dois canais (§3.1; F15-30 a F15-32, F15-45). Por e-mail (F15j), responde qualquer contato ativo do cliente da solicitação (o colega também, F15-38; a solicitação continua do contato dela, que segue recebendo os avisos sozinho), só com o texto novo (sem a citação, D13); a FECHADA ou CANCELADA não recebe: a resposta abre outra solicitação, de quem respondeu, com o título "Continuação: <título da anterior>" (até 200) e "Em continuação à solicitação #N" no início da descrição (F15-33).
- **`TrocarContrato(contratoId?, politica?, agora, calendario)`** (marco 12): contrato e política juntos ou nenhum; não em RESOLVIDA nem em estado final; mesmo contrato não muda nada. Com SLA correndo, recalcula pelo início do ciclo mantendo as pausas (como `Repriorizar`): trocar não "zera" prazo vencido. Sem SLA antes, começa agora (pausado se AGUARDANDO_CLIENTE). Sem contrato, sai o SLA. Emite `SolicitacaoContratoAlterado` (auditoria). A Application garante mesmo cliente e vigência hoje.
- **`TrocarContato(contatoId, agora)`** (F23a; RF-SOL-16): define ou troca o contato, em qualquer status menos os finais (`TransicaoInvalidaException`); o mesmo contato não muda nada, nem dá erro no status final. Só mudam o `ContatoId` e o `ContatoTrocadoEm` (nulo = nunca trocado; o contato da abertura não conta). Emite `SolicitacaoContatoAlterado`. A Application garante contato ativo do mesmo cliente, também ativo, e revoga na mesma transação os links do anterior para esta solicitação.

**Máquina de estados (RF-SOL-03):**

| De \ Para | EM_ANDAMENTO | AGUARDANDO_CLIENTE | AGUARDANDO_TERCEIRO | RESOLVIDA | FECHADA | CANCELADA |
|---|---|---|---|---|---|---|
| ABERTA | `Iniciar` | `AguardarCliente` | `AguardarTerceiro` | `Resolver` | — | `Cancelar` |
| EM_ANDAMENTO | — | `AguardarCliente` | `AguardarTerceiro` | `Resolver` | — | `Cancelar` |
| AGUARDANDO_CLIENTE | `Retomar` | — | — | `Resolver` | — | `Cancelar` |
| AGUARDANDO_TERCEIRO | `Retomar` | — | — | `Resolver` | — | `Cancelar` |
| RESOLVIDA | `Reabrir` | — | — | — | `Fechar` | — |
| FECHADA / CANCELADA | finais | | | | | |

Qualquer transição fora da tabela lança `TransicaoInvalidaException`.

**Status externo (RF-POR-02)** — função pura do status interno:

| Interno | Externo |
|---|---|
| ABERTA | RECEBIDA |
| EM_ANDAMENTO, AGUARDANDO_TERCEIRO | EM_ANDAMENTO |
| AGUARDANDO_CLIENTE | AGUARDANDO_VOCE |
| RESOLVIDA, FECHADA | CONCLUIDA |
| CANCELADA | CANCELADA |

No portal, para quem pode aprovar a entrega, a RESOLVIDA aparece como `AGUARDANDO_VOCE` (regra da leitura do portal, `StatusNoPortal`, decidida em 23/10; a função do domínio e os eventos não mudam): a entrega espera a aprovação do contato.

`AGUARDANDO_TERCEIRO` aparece ao cliente como "Em andamento" de propósito: o problema do fornecedor é do prestador, não do cliente — e o relógio do SLA **não** pausa nesse estado.

- **Emite:** `SolicitacaoAberta`, `SolicitacaoStatusAlterado` (em **toda** mudança de status, com status externo anterior e novo), `SolicitacaoResolvida`, `SolicitacaoReaberta`, `SolicitacaoAtribuida`, `PrimeiraRespostaRegistrada`.

### 4.3.1 ConversaPorEmail (RF-NOT-06, RF-SOL-11, F15c)
- Raiz própria com `ClienteId` (fora do agregado `Solicitacao`, para não pôr dado de um canal no agregado central; design do F15, D9): **uma por solicitação** (índice único `(tenant_id, solicitacao_id)`). Guarda o `Token` do endereço da conversa `{código}+{token}@{domínio de entrada}` (D3; ADR 0016, item 3), o `MessageIdOrigem` e o `AssuntoOrigem` do e-mail que abriu a solicitação (nulos fora da origem EMAIL; fio dos avisos, D4) e `CriadaEm`.
- `Token`: 16 símbolos de `23456789abcdefghjkmnpqrstuvwxyz` (o alfabeto do código de entrada, ~78 bits), sorteado por `SortearToken()` (`RandomNumberGenerator`), único na empresa (índice `(tenant_id, token)`). É identificador de roteamento, não credencial (convenções §1): fica em claro porque vai em todo aviso. `TokenValido` confere tamanho e alfabeto.
- `Criar(id, tenantId, clienteId, solicitacaoId, agora)`: nas origens INTERNA e PORTAL, criada pela Application no **primeiro aviso com o recebimento ligado** (`AvisosAoContato`, como o link sem senha); com o recebimento desligado nada é criado. `DaAberturaPorEmail(..., messageId, assunto, agora)`: na abertura por e-mail (F15f, `ComandosEntradaEmail`, na mesma transação da solicitação), com o `Message-ID` obrigatório e o assunto como o contato escreveu, numa linha (vazio se o e-mail não tinha). O e-mail sem `Message-ID` (ou com um maior que 998) abre a solicitação com a conversa de `Criar`, sem o fio.
- **Fio (D4; F15-16, F15-50):** na origem EMAIL com o assunto guardado, todo aviso ao contato sai com o assunto `Re: {AssuntoOrigem} (#N)`, o assunto de sempre como a primeira linha do texto e `In-Reply-To`/`References` com o `MessageIdOrigem`, com o recebimento ligado ou não; o Reply-To e a marcadora seguem o recebimento (F15-52).
- Dado da empresa no só leitura; dado no expurgo do cadastro; apagada com os clientes de exemplo (tem `ClienteId`) e com a empresa.

### 4.4 RelogioSla (value object dentro de Solicitacao) — ver ADR 0003
Imutável: cada operação devolve um novo relógio. Campos: `AbertoEm`, `InicioCiclo` (abertura ou última reabertura), `TempoPrimeiraResposta` e `TempoResolucao` (minutos úteis da prioridade vigente), `PausadoNoCiclo` (minutos úteis já pausados no ciclo, sem a pausa em curso), `PausadoDesde?` e os instantes derivados `PrazoPrimeiraResposta`, `PrazoResolucao` e `LimiteRisco`.

Todos os instantes saem de uma fórmula única, recalculada em abrir, retomar, repriorizar e reabrir:

```
PrazoPrimeiraResposta = Somar(AbertoEm, TempoPrimeiraResposta)
PrazoResolucao        = Somar(InicioCiclo, TempoResolucao + PausadoNoCiclo)
LimiteRisco           = Somar(InicioCiclo, ⌈75% × TempoResolucao⌉ + PausadoNoCiclo)
```

No caso comum equivale a "guardar os minutos restantes na pausa e somar a partir da retomada" (ADR 0003, decisão 4). A diferença é que **um prazo já vencido continua no passado** depois de pausar, retomar ou repriorizar, em vez de ser empurrado para "agora".

Regras:
1. **Abrir:** sem contrato → sem relógio (SLA não se aplica).
2. **Pausar** (entrar em AGUARDANDO_CLIENTE): guarda `PausadoDesde`. O prazo de primeira resposta **não** pausa.
3. **Retomar** (sair de AGUARDANDO_CLIENTE, ou resolver estando nele): soma `MinutosUteisEntre(PausadoDesde, agora)` a `PausadoNoCiclo`. Uma pausa iniciada **depois** do prazo vencido não desloca o prazo.
4. **Repriorizar:** aplica os tempos da nova prioridade a partir de `InicioCiclo`, descontando `PausadoNoCiclo`. O prazo de primeira resposta só muda se ela ainda não aconteceu. Ir para uma prioridade mais alta pode deixar o prazo no passado (violado). Ir para uma mais baixa pode tirar a violação (a prioridade estava errada).
5. **Situação** em um instante (`SituacaoResolucao`, `SituacaoPrimeiraResposta`, `PercentualResolucao`): `VIOLADO` se o instante passou do prazo; senão `EM_RISCO` se ≥ 75% do tempo útil foi consumido; senão `NO_PRAZO`. Pausado → calculada no instante da pausa (congelada). O percentual pode passar de 100 quando violado.
6. **Reabrir:** novo ciclo (`InicioCiclo = agora`, `PausadoNoCiclo = 0`) com o prazo cheio da prioridade; o prazo de primeira resposta não muda.

`Solicitacao.SituacaoSla(agora, calendario)` compõe a situação exibida: sem contrato ou CANCELADA → `SEM_SLA`; resolvida ou fechada → `CUMPRIDO`/`VIOLADO` comparando `ResolvidaEm` com o prazo; em aberto → a pior entre primeira resposta e resolução.

### 4.5 Interacao
- **Invariantes:** texto (≤ 10.000) ou ao menos um anexo; autor cliente ⇒ visibilidade EXTERNA obrigatória; anexos validados contra a `PoliticaAnexos` (tamanho máximo, content types permitidos, máximo por interação), montada pela Application a partir da configuração (padrão do contrato da API: 5 anexos de até 20 MB) → `AnexoInvalidoException`; nome de arquivo sem caminho (`/`, `\`, `..`).
- O arquivo é enviado ao object storage antes; o domínio recebe `NovoAnexo` (nome, tipo, tamanho, chave). Imutável depois de registrada no v1.
- Anexo guarda metadados + `ChaveArmazenamento`; o binário vive no object storage (ADR 0001 — serviços complementares).
- **Canal** (F15a, RF-SOL-14; ADR 0016, item 6): `CanalMensagem` (`ACORDU`, `PORTAL`, `EMAIL`, `WHATSAPP`), por onde a mensagem entrou, independente da `OrigemSolicitacao` (a solicitação aberta no portal pode receber resposta por e-mail). Obrigatório no `Registrar`; invariante: autor da equipe só `ACORDU`, contato nunca `ACORDU` (`ArgumentException` em `canal`; valor fora do enum, `ArgumentOutOfRangeException`). Exceção única: a nota do sistema (abaixo), INTERNA com o canal da entrada. Quem grava: a equipe pelo app (`ComandosSolicitacao`, os dados fictícios) → `ACORDU`; o contato pelo portal, com conta ou link (`ComandosPortal`) → `PORTAL`. As mensagens anteriores ao F15 foram preenchidas pela migration pelo autor: do contato → `PORTAL`, da equipe → `ACORDU` (F15-62).
- **Emite:** `InteracaoRegistrada` (com `Visibilidade` e `AutorEhCliente`) — gatilho das regras do §3.1 e das notificações.
- **Nota do sistema** (F15g; design do F15, D15; ADR 0016, item 10): `RegistrarNotaDoSistema` registra o que o próprio Acordu escreve na conversa (hoje, a lista dos anexos recusados de um e-mail recebido, F15-15): sempre INTERNA, `AutorEhCliente = false`, sem anexos, texto obrigatório (≤ 10.000), autor de `AutoresDoSistema` (`Domain.Common`: um Id constante por origem, sem conta nem vínculo, com o nome fixo que a conversa da equipe mostra, "Acordu (e-mail recebido)"; o WhatsApp, #184, ganha o seu) e o canal da entrada que a gerou (nunca `ACORDU`). Autor que não é do sistema → `ArgumentException` em `autorId`; e o `Registrar` das pessoas recusa o autor do sistema. **Não emite** `InteracaoRegistrada`: ninguém da equipe agiu, então nada de primeira resposta, aviso ao contato (RNF-SEG-03, F15-98) ou aos seguidores, feed nem seguimento automático. O portal não a lê (só EXTERNAS).

#### 4.5.1 Menções (marco 14b, RF-COL-02)
- O texto guarda `@{usuarioId}`; o front mostra o nome. `Mencoes.Extrair(texto, autorId)` (Domain/Services) devolve os Ids sem repetição e sem o autor; no máximo 20 por texto.
- Na interação da equipe, menção só vale em INTERNA (em EXTERNA → `ArgumentException` em `texto`: o cliente veria o nome da equipe). No texto do cliente os tokens não são lidos.
- Interação interna e `ComentarioTarefa` com menções emitem `PessoasMencionadas(TenantId, Alvo, AlvoId, OrigemId, AutorId, Mencionados)`, com `Alvo` = SOLICITACAO ou TAREFA.
- Quem pode ser mencionado (pessoa da equipe com permissão de ver o alvo) é regra da Application (`ValidacaoMencoes`), checada antes de enviar anexos.

#### 4.5.2 EntregaFormal e LeituraEntrega (F17, RF-POR-10; design do F17, D1, D2 e D4)
- **Por que duas raízes ao lado da `Interacao`:** a mensagem e os anexos continuam imutáveis; a marca de entrega é dado da empresa e a leitura é rastro, e a guarda de só leitura classifica por raiz (ADR 0015, item 2: a filha segue a raiz). Nenhuma chave estrangeira entre elas nem para a `Interacao` (o `ApagadorDeEmpresa` e os dados de exemplo apagam os tipos sem ordem). As duas levam `TenantId`, `ClienteId` (o da solicitação, desnormalizado, ADR 0002) e `SolicitacaoId`.
- **`EntregaFormal`** (tabela `entregas_formais`, uma por anexo, índice único `(tenant_id, anexo_id)`): `Marcar(id, interacao, anexoId, marcadaPorId, agora)` recebe a `Interacao` só para ler (§9 e convenções §2, "agregado que precisa validar outro"), herda dela tenant, cliente e solicitação e copia o `RegistradaEm` como `EnviadaEm` (a marcação posterior não o muda; `MarcadaEm` é o momento da marcação). Recusa com `EntregaNaoPermitidaException` a nota INTERNA (inclusive a nota do sistema), a mensagem do contato (`AutorEhCliente`) e o anexo que não é da mensagem, pela regra estática `GarantirPermitida(interacao, anexoId)`, que a desmarcação também confere antes das demais (F17b; design D6, a mesma ordem nas duas rotas). Desmarcar é remover a raiz; antes, `GarantirDesmarcavel(lida)` recusa com `EntregaLidaException` a entrega com ao menos uma leitura (depois da primeira leitura, a marca é prova). Da empresa no só leitura.
- **`LeituraEntrega`** (tabela `leituras_entrega`, uma por (entrega, contato, via), índice único `(tenant_id, entrega_id, contato_id, via)`): `Registrar(id, entrega, contatoId, via, agora, primeiraDaEntrega)` herda da entrega tenant, cliente e solicitação, com `PrimeiraEm` = `UltimaEm` = `agora`; `RegistrarDeNovo(agora)` só avança a `UltimaEm` (um instante anterior, de pedidos gravados fora de ordem, não a faz voltar). `ViaLeitura`: `PORTAL` (conta do portal) ou `LINK` (sessão do link da solicitação, em nome do contato do link). Guarda só o `ContatoId`: nada de nome, e-mail, IP, navegador ou token; o nome vem do cadastro na hora de mostrar (design D10). Rastro no só leitura (a leitura grava na empresa VENCIDA ou CANCELADA). Dura enquanto a solicitação existir: não segue a retenção da trilha (ADR 0008).
- **Regra entre as duas** ("entrega com leitura não se desmarca", e só uma "primeira leitura"): conferida depois de travar a linha da `EntregaFormal` (convenções §1, "Regra entre uma raiz da empresa e uma de rastro"; design D2), na Application (`Entregas/ComandosEntrega`, F17b; `Entregas/RegistroDeLeitura`, chamado pelo download do portal `Portal/DownloadPortal`, F17d) e num ponto revisado da Infrastructure (`Persistence/Entregas/EntregasFormais.TravarAsync`, F17b). As leituras são lidas numa consulta depois da trava, nunca na mesma: em READ COMMITTED, só um comando posterior à trava vê o que a transação que a segurava gravou. O registro da leitura (F17d): anexo que não é entrega não abre transação; entrega → trava, procura a leitura do contato pela via numa consulta posterior e grava a primeira ou chama `RegistrarDeNovo`; entrega que sumiu depois da trava (a desmarcação venceu) → o pedido é de anexo comum, sem leitura. O instante é lido com a trava na mão. A `LeituraEntrega` sinaliza a `solicitacao` no tempo real, como a `EntregaFormal`. Sem leitura do contato pela via, o registro confere, ainda com a trava, se a entrega tem alguma leitura (`LidaAsync`, outra consulta): se não tem, a leitura é a primeira da entrega (`Registrar(..., primeiraDaEntrega: true)`) e emite `EntregaLida` (§7; F17e). Como a trava põe as leituras da mesma entrega em fila, só uma é a primeira e só um aviso sai (F17-36).

### 4.6 Tarefa
- **Transições:** A_FAZER → FAZENDO → CONCLUIDA; FAZENDO → A_FAZER (`Retornar`, decidido em 21/10 para o quadro do F3: mover de volta e desfazer o "Iniciar"); A_FAZER/FAZENDO → CANCELADA; CONCLUIDA → FAZENDO (`Reabrir`).
- **`ConcluidaEm`** (21/10): gravado por `Concluir(agora)` e zerado por `Reabrir`; o quadro mostra só as concluídas recentes. Tarefas concluídas antes da migration ficam sem a data.
- **Invariantes:** título obrigatório; tarefa de solicitação ou projeto exige `ClienteId`; `VisivelCliente` só pode ser verdadeiro se houver `ClienteId` (vale também para tarefa de recorrência, que aparece no extrato — read side §4); estimativa > 0 se informada; `(RecorrenciaId, DataReferencia)` preenchidos juntos ou nenhum.
- `ClienteId` é herdado da solicitação/projeto/recorrência na criação pela Application (desnormalizado para o filtro do portal).
- Checklist: no máximo 50 itens, texto não vazio (≤ 500). O Id do item é gerado pela tarefa (`Guid.CreateVersion7`).
- Edições e checklist são permitidas em qualquer estado exceto CANCELADA (final); `Concluir` só a partir de FAZENDO.
- `MoverParaProjeto(projeto)` (F11d): vincula, troca ou tira (`null`) o projeto. Lê o projeto sem alterá-lo: precisa ser do mesmo tenant e cliente (`ProjetoDeOutroClienteException`; tarefa sem cliente não entra) e EM_ANDAMENTO (`ProjetoEncerradoException`). O mesmo projeto não emite nada. Apontamentos já feitos mantêm o contrato (ADR 0004).
- `PlanejadaPara` (marco 13): dia em que a tarefa está planejada para ser feita, independente do `Prazo`; `Planejar` muda só ele. Tarefa de recorrência nasce sem dia planejado.
- **Emite:** `TarefaCriada` (com o responsável; também na recorrência), `TarefaAtribuida` (só quando o responsável muda), `TarefaStatusAlterada` (toda transição, com uma `Ocorrencia` própria), `TarefaProjetoAlterado` (de/para, F11d) e `TarefaConcluida`. `ComentarioTarefa.Registrar` emite `ComentarioTarefaRegistrado`.

### 4.6.1 ComentarioTarefa (marco 14a)
- Agregado próprio (cresce sem limite), só do tenant: sem `ClienteId` e invisível no contexto de Cliente.
- `Registrar(id, tenantId, tarefaId, autorId, texto?, anexos, politica, agora)`: texto (≤ 10 000) ou ao menos um anexo; anexos validados pela mesma `PoliticaAnexos` da interação (`Anexo.Criar`, compartilhado).
- Imutável; a exclusão é só do autor, regra na Application (que conhece quem age).

### 4.7 Projeto
- Transições: EM_ANDAMENTO → CONCLUIDO / CANCELADO (finais). Progresso (tarefas concluídas, horas × estimativa) é read model.
- `Inicio` (marco 13) opcional; com `Prazo`, `Inicio ≤ Prazo`.
- `Editar` e `AlterarContrato` só em EM_ANDAMENTO. Trocar o contrato não reescreve apontamentos já feitos (contrato congelado no apontamento).
- Ação conjunta (F11e, convenções §4): criar o projeto levando tarefas e concluir/cancelar com as tarefas abertas são casos de uso da Application (`ComandosProjeto` com `TarefasAbertas`), numa transação; o projeto não mexe nas tarefas.

### 4.8 Apontamento
- **Invariantes:**
  - `Duracao > 0` e ≤ 24h.
  - `Data` não pode estar num **período fechado** do contrato (RF-APT-05). A Application passa os meses fechados (`MesReferencia`) do contrato congelado; sem contrato não há fechamento. Editar verifica a data atual **e** a nova; excluir verifica a data atual (`PeriodoFechadoException`).
  - Descrição obrigatória (≤ 2.000). `DescricaoExterna` só com `VisivelCliente` (senão `ArgumentException`); `VisivelCliente` exige `ClienteId`.
  - `Excluir` só valida e registra `ApontamentoExcluido`; a remoção é da Application. `ApontamentoAlterado` carrega a data anterior e a nova (o consumo dos dois meses é recalculado).
  - `ContratoId` é resolvido na Application a partir da solicitação/projeto/recorrência da tarefa e **congelado** no registro: mudar o contrato da solicitação depois não reescreve horas já apontadas. Na tarefa gerada por recorrência por etiqueta (F18d, design do F18 D4), a Application pede os contratos do tipo da recorrência do cliente da tarefa que cobrem a data e não estão SUSPENSOS e escolhe pela `ContratoDaOcorrencia` (o ATIVO, depois o de início mais recente; nenhum → avulso; recorrência "sem contrato" → avulso).
  - **Vigência (marco 12):** o contrato da origem só vale se a data do apontamento cai na vigência dele e ele não está SUSPENSO; senão o apontamento entra como avulso. Encerrado conta até o fim da vigência.
  - Padrão (RF-APT-04): `VisivelCliente = Faturavel && tarefa visível ao cliente` (e com `ClienteId`), ajustável. A Application passa a visibilidade da tarefa (`tarefaVisivelCliente`) ao `Registrar`; o apontamento de tarefa não visível nasce não visível (#295), salvo se vier com `DescricaoExterna` (que só existe no visível: quem a escreveu quer mostrá-la); o valor informado no registro ou na edição prevalece.
- Autorização (autor ou permissão `apontamento.editar_todos`) é da Application.
- **Emite:** `ApontamentoRegistrado`, `ApontamentoAlterado`, `ApontamentoExcluido` → recalcular consumo e checar limiares (RF-CTR-07).

### 4.9 RecorrenciaTarefa
- `ModeloTarefa` (VO): título, descrição, responsável, checklist (≤ 50 itens), estimativa, visível ao cliente.
- `RegraRecorrencia` (VO): periodicidade (SEMANAL/MENSAL/TRIMESTRAL/ANUAL), dia de referência (1–7 no SEMANAL, ISO com segunda = 1; 1–31 nos demais), antecedência em dias (0–365), **início** e fim opcional (≥ início).
- **Âncora (`Inicio`):** nenhuma ocorrência antes dele; o mês dele define o ciclo TRIMESTRAL (mês do início, +3, +6…) e ANUAL (sempre o mês do início). Se o dia de referência já passou no mês do início, a primeira ocorrência é no ciclo seguinte.
- `ProximaDevida(hoje)`: a `ProximaData` se ela já é devida (`dataReferencia − antecedência ≤ hoje`) e a recorrência está ATIVA, ou nula; não muda nada. `ConcluirOcorrencia(data)`: dá a ocorrência por gerada e avança a `ProximaData` para a seguinte (encerra quando a regra acaba); recusa data diferente da `ProximaData` (`ArgumentException`) e a ENCERRADA. Os dois são puros: quem cria as tarefas (`Tarefa.CriarDeRecorrencia`) e decide quando a data avança é a Application (F18b, design D3; substituíram o `GerarDevidas`, que gerava e avançava de uma vez). Fora de ATIVA nada é devido. `MaximoOcorrenciasPorChamada` (100) é o teto de ocorrências de uma recorrência numa execução da geração, contando as que passam sem tarefa (agendador parado por muito tempo); o restante sai na execução seguinte.
- **Fim da regra:** quando não há mais ocorrência (`ProximaData` nula), a recorrência passa sozinha a ENCERRADA.
- `Criar(..., regra, hoje)`: a primeira ocorrência é a primeira ≥ início e ≥ hoje — início no passado só ancora o ciclo, sem retroativas (mesma regra do `Retomar`).
- `AlterarRegra(regra, hoje)`: a próxima data vira a primeira ocorrência da nova regra a partir de hoje. `AlterarContrato(contratoId?)` troca o contrato das próximas tarefas (a Application garante o mesmo cliente). Edições não são permitidas em ENCERRADA.
- **Geração** (`GeracaoRecorrencias`, Application, no `tick`; F18b, design D3): as ocorrências devidas de todas as recorrências do tenant entram numa fila pela data de referência (e pelo Id): a primeira é sempre a mais antiga. Para cada ocorrência, os clientes no alvo **agora** (por cliente: o cliente, se ativo; por etiqueta: os ativos do tenant com a etiqueta pela grafia exata, `IConsultasRecorrencia.ClientesNoAlvoAsync`), menos os que já têm a tarefa daquela recorrência e data (`ClientesComTarefaAsync`, pelo índice único), recebem a tarefa. As tarefas pendentes, de uma ou mais ocorrências, vão ao banco em lotes de 100 (`OpcoesGeracaoRecorrencias.TarefasPorLote`), e o `ConcluirOcorrencia` vem depois da última tarefa da ocorrência, então entra no commit que a leva (ou no seguinte, quando nenhum cliente falta). Interrompida no meio, a ocorrência fica com a `ProximaData` parada e a execução seguinte cria só as que faltam, com o alvo do momento dela. Cada execução cria até `TarefasPorEmpresa` (1.000) tarefas na empresa e até o que resta do orçamento do tick (`OrcamentoGeracao`, 5.000 no passo inteiro, repartido entre as empresas; F18c): o teto que acaba no meio de uma ocorrência para a empresa ali, com a data parada, como na interrupção. Cliente inativo, alvo vazio e data anterior à volta do só leitura passam a data sem criar tarefas e sem acumular.
- **Responsável da tarefa gerada** (`ResponsavelDaOcorrencia.Escolher`, F18 pergunta 2): na por etiqueta, o responsável interno do cliente (RF-CLI-06) se é da equipe, senão o da recorrência se é da equipe, senão nenhum; na por cliente, o da recorrência se é da equipe, senão nenhum (como antes). A tarefa já nasce com ele (`Tarefa.CriarDeRecorrencia`), sem `Atribuir` depois.
- `Tarefa.CriarDeRecorrencia(id, recorrencia, dataReferencia, clienteId, responsavelId?)`: copia o modelo (com checklist nova, itens não feitos), herda o tenant, prazo = data de referência. O cliente e o responsável vêm da Application; na recorrência por cliente, o cliente tem de ser o dela (senão `ArgumentException`). Toda tarefa gerada tem cliente.
- **Idempotência** (RF-REC-03): garantida em duas camadas — `ProximaData` só avança no commit que leva a última tarefa da ocorrência (e a ocorrência pela metade cria só as que faltam), e índice único `(RecorrenciaId, DataReferencia, ClienteId)` em `Tarefa` barra duplicata numa corrida (na por cliente o cliente da tarefa é sempre o da recorrência, então barra o mesmo que o índice antigo `(RecorrenciaId, DataReferencia)`; na por etiqueta, uma tarefa por cliente em cada data).
- **Alvo** (F18, design D1; convenção "Raiz com cliente opcional"): um **cliente** (`ClienteId`, com o contrato pelo `ContratoId`, fábrica `Criar`) ou uma **etiqueta** (`Etiqueta`, com o `TipoContrato` MENSAL_FIXO, BANCO_HORAS, AVULSO ou nulo = sem contrato, fábrica `CriarPorEtiqueta`), exatamente um dos dois, fixado na criação. A recorrência por etiqueta não herda `RaizComCliente`: `ClienteId` nulo, invisível ao contato (filtro `cliente`) e não gravável por ele (`ClienteDe`). A etiqueta passa por `Etiquetas.Normalizar` (a mesma do `Cliente.DefinirEtiquetas`: aparada, espaços internos simples, até 30 caracteres) e não pode ficar vazia (`Etiquetas.Obrigatoria`). `AlterarEtiqueta` e `AlterarTipoContrato` só na por etiqueta, `AlterarContrato` só na por cliente (do contrário `InvalidOperationException`: a Application recusa antes, no campo `alvo`); todas recusam a ENCERRADA. No banco, o `CHECK` `ck_recorrencias_alvo` repete: um e só um de `cliente_id` e `etiqueta`, `contrato_id` só com cliente, `tipo_contrato` só com etiqueta.
- **Retomar(hoje):** recalcula `ProximaData` para a primeira ocorrência ≥ hoje (sem retroativas — RF-REC-05).
- Fim de mês: clamp ao último dia (RF-REC-04), via `GeradorDeDatas`.

### 4.10 AcessoPortal
- `Emitir` gera token aleatório de 32 bytes, guarda **só o hash** (SHA-256) e devolve o token em claro uma única vez (vai no e-mail).
- `Validar`: hash confere (comparação em tempo constante) e `EstaValido` (não revogado, `agora < ExpiraEm`; conferido a cada requisição da sessão de link). Escopo: uma solicitação (RNF-SEG-06).
- Token: 32 bytes do `RandomNumberGenerator`, base64url (43 caracteres); `TokenHash` = SHA-256 do token em hex minúsculo, usado também para localizar o acesso na troca do link por sessão (índice único).
- A validade vem da Application (padrão de 30 dias, segurança §5.3). Emitir outro à mão revoga os anteriores; revogar os links ao trocar, inativar ou anonimizar o contato também é orquestrado pela Application. `Revogar` é idempotente e mantém o primeiro instante.
- **Ordem dos links** (F23b): o `EmitidoEm` de um link novo fica sempre depois do último da mesma solicitação e contato (`ultimaEmissao`: o do relógio ou, se não for maior, o último mais 1 microssegundo), contando os revogados, os vencidos e os substituídos. `EmitidoAntesDe` compara por (`EmitidoEm`, Id). A Application lê o último depois da trava da solicitação (convenções §1), num ponto só (`LinksDoContato`), para os avisos e para o link à mão.
- **Link substituído** (F23b; design do F23, D1): `Substituir(agora)` fecha o link sem derrubar a sessão que ele já abriu, sem coluna própria. O `TokenHash` vira um texto de 64 caracteres que não é hash de token nenhum (`substituido:` e o Id), então o token não acha mais o acesso, em qualquer versão da API; e o `ExpiraEm` encurta para no máximo `SobrevidaDaSessao` (61 min: os 60 da sessão e a tolerância de relógio). Não mexe num revogado nem num já substituído, e nunca estende a validade. Substituído não é revogado: `EstaValido` segue verdadeiro até expirar, e `Revogar` ainda o corta na hora.

### 4.10.1 ConvitePortal
- Convite do contato para o portal com conta (segurança §4). Raiz própria, ligada ao cliente (filtro por cliente como as demais).
- **Nasce sem token.** `GerarToken` é chamado no envio do e-mail (manipulador pós-commit), guarda só o hash e reinicia a validade de 7 dias a partir dali; chamado de novo, invalida o token anterior. Assim o token nunca fica em claro no banco nem na outbox, e uma reentrega da outbox só troca o link.
- `Validar`: pendente (nem aceito nem revogado), já enviado, `agora < ExpiraEm` e hash conferido em tempo constante. `Aceitar` exige token válido (senão `AcessoPortalException`) e guarda o usuário.
- `AlterarEscopo` e `GerarToken` só com o convite pendente. `Revogar` só afeta pendente: aceito é histórico.
- Um pendente por contato: reconvidar revoga o anterior (Application). O escopo do convite vira o do `Vinculo` no aceite.
- O aceito guarda para sempre quem o aceitou, mesmo sem acesso: é por ele que a anonimização do contato (§4.1, F22) acha as contas que ele usou. A que não tem outro uso é apagada (F22c) e o convite fica, com o Id de uma conta que não existe mais: `UsuarioId` não tem chave estrangeira, e é o que mantém o rótulo no que ela fez. Convite aceito por outro contato conta como outro uso só enquanto esse contato não for anonimizado (F22-83): a última anonimização apaga a conta, e cada contato mantém o seu rótulo.
- Evento `ConvitePortalCriado` → `EnvioConvitePortal` (pós-commit) gera o token e manda o e-mail.

### 4.10.2 ConviteEquipe
- Convite para a equipe com um papel INTERNO (papel CLIENTE → `EquipeException`). Raiz só do tenant (some no contexto de Cliente). E-mail normalizado por `Common.Email` (o mesmo dos contatos).
- Mesmo ciclo do `ConvitePortal`: nasce sem token, `GerarToken` no envio (7 dias), `Validar`, `Aceitar`, `Revogar` (só pendente). Evento `ConviteEquipeCriado` → `EnvioConviteEquipe` (pós-commit).
- Guarda "≥ 1 Dono" é regra entre agregados, na Application: conta vínculos com `Papel.EhDono` (o papel padrão Dono).

### 4.11 CalendarioUtil
- Um por tenant, semeado no cadastro (seg–sex 08:00–18:00, fuso `America/Sao_Paulo`, sem feriados).
- **Invariantes:** fuso IANA válido; janelas diárias com início < fim; ao menos um dia útil na semana; feriados sem duplicata.
- Intervalo de almoço fica fora do v1 (uma janela por dia).

### 4.11.1 Configurações do portal no Tenant
- `Tenant.NomePortal` (opcional, ≤ 200; nulo usa o nome do tenant) e `Tenant.DiasFechamentoAutomatico` (1 a 60, padrão 5; RF-SOL-09). Uma configuração por tenant: não justifica agregado próprio. `ConfigurarPortal(nome, dias)`.
- `Tenant.LogoChave` (opcional, ≤ 512): chave do logotipo no object storage (RF-POR-09). `DefinirLogo(chave?)`; a Application valida a imagem, envia antes e apaga a anterior depois do commit.

### 4.11.2 Criador e liberação do envio (RF-AUT-06, F9)
- `Tenant.CriadoPorUsuarioId`: quem registrou a empresa (`Criar(id, nome, agora, criadoPor, duracaoDoTeste, documento)`, §4.11.3 e §4.11.4). Sem FK: a identidade fica fora do domínio. Nulo só em empresa anterior ao F9 sem Dono.
- `Tenant.EnvioLiberadoEm` (e `EnvioLiberado`): a primeira vez que o e-mail do criador ficou confirmado, pelo link de confirmação ou pela redefinição de senha. Gravada só na primeira vez (a Infrastructure atualiza com `EnvioLiberadoEm IS NULL`, fora do rastreamento: a confirmação é rota pública); nunca volta a nulo, nem se o criador sair ou mudar de papel. Sem ela, convites e links são recusados (`EnvioATerceiros` na Application).

### 4.11.3 Situação da empresa (RF-EMP-01 a RF-EMP-03, F14)
- `Tenant.Situacao` (`SituacaoEmpresa`: TESTE, ATIVA, VENCIDA, CANCELADA). VENCIDA e CANCELADA são **só leitura** (`SomenteLeitura`, RF-EMP-02). É configuração por tenant, como §4.11.1 e §4.11.2: não pede agregado; o histórico fica na trilha (design do F14, D1 e D14).
- **Só leitura não é regra dos agregados** (F14b, ADR 0015): nenhum método de domínio olha a situação. A guarda de gravação do contexto (Infrastructure) recusa, no fim do caso de uso, incluir, alterar ou remover o que é da empresa num tenant só leitura (`EmpresaSomenteLeituraException`, `422 empresa-somente-leitura`), e deixa passar o que é da pessoa ou rastro (sino, preferências de aviso, link da agenda, seguidores, sessões, trilha, feed, outbox). A classificação de cada entidade com `TenantId` fica em `ClassificacaoSomenteLeitura`, conferida por teste; o próprio `Tenant` é da empresa.
- Datas, todas instantes UTC:
  - `FimDoTeste`: `Criar(..., duracaoDoTeste)` põe o instante do cadastro mais a duração (da configuração, `Empresas__DiasDeTeste`, padrão 30). Fica como estava quando a empresa vence; nulo nas empresas anteriores ao F14;
  - `SomenteLeituraDesde`: início do só leitura atual (vencimento ou cancelamento); nulo enquanto a empresa grava;
  - `CanceladaEm`: quando foi cancelada.
  - `GravavelDesde`: instante da última saída do só leitura (`Ativar` ou `Prorrogar` de uma VENCIDA, ou `Reativar`; F14l); nulo se a empresa nunca voltou do só leitura. Ativar ou prorrogar uma empresa em TESTE não mexe nele (ela não estava só leitura). A geração de recorrências não cria as ocorrências com data anterior ao dia dele no fuso do tenant: o que passou no só leitura passa sem gerar, como no cliente inativo (F14-24). O SLA não usa: os prazos correm durante o só leitura (decisão 19 do G2, F14-111).
- **Data prevista do expurgo** (RF-EMP-03): calculada, não gravada. `ExpurgoPrevistoEm(prazo)` = `SomenteLeituraDesde` + prazo (`Empresas__DiasAteExpurgo`, padrão 30); nula fora do só leitura.
- **Expurgo** (RF-EMP-03, F14i): `ExpurgoDevido(agora, prazo)` é verdadeiro quando a data prevista já chegou (só leitura há o prazo ou mais); TESTE e ATIVA nunca. O passo `expurgo-empresas` do job diário (deploy-ci §5) filtra pela mesma regra no banco e apaga a empresa inteira pela Infrastructure (`ApagadorDeEmpresa`, fora das guardas), com as contas sem presença em outra empresa. O registro do documento (§4.14) fica.
- **Avisos de situação aos Donos** (RF-EMP-04, F14j; design do F14, D7). `AvisoDeSituacaoDevido(agora, fuso, prazos)` devolve o aviso devido no diário, ou nulo. O momento de cada aviso é um **dia civil no fuso da empresa**, a mesma conta da faixa da SPA: o de N dias antes do fim é devido quando hoje ≥ último dia do teste − N (`UltimoDiaDoTeste`: o dia do instante logo antes do fim), e o de antes do expurgo quando hoje ≥ dia do expurgo − N. Assim o diário (uma vez por dia, 06:40 UTC) manda cada aviso no dia certo, qualquer que seja a hora do cadastro; `PrazosAvisosSituacao` traz os dias antes do fim (`Empresas__AvisosAntesDoFim`, padrão 7 e 1), os dias antes do expurgo (`Empresas__AvisoAntesDoExpurgo`, padrão 7) e o prazo até o expurgo. Regras:
  - um aviso por empresa e por diário, só com a data de referência (fim do teste ou data prevista do expurgo) ainda à frente: empresa cujo expurgo já passou não recebe nada (F14-113), e ATIVA (inclusive a demonstração) nunca;
  - TESTE: dos momentos "N dias antes do fim" já alcançados, sai o mais próximo do fim (menor N), e os maiores são marcados junto e não saem depois (F14-103); o atrasado sai uma vez, e o texto diz os dias que de fato faltam (F14-102);
  - VENCIDA sem a marca do vencimento: sai o do vencimento (F14-41), que já traz a data do expurgo, e o de antes do expurgo é marcado junto se também for devido; depois, VENCIDA ou CANCELADA recebe o de antes do expurgo no dia dele (F14-42). CANCELADA não tem aviso de vencimento;
  - `AvisosSituacao` (coluna `avisos_situacao`, `text[]`) guarda as marcas `tipo:referência` (ex.: `fim-do-teste-7:2026-11-05T13:00:00Z`, `vencimento:…`, `expurgo-7:…`, com o instante UTC). A referência na marca faz o aviso sair de novo depois de uma prorrogação (F14-101). `RegistrarAviso` grava as do aviso e tira as de outra referência.
  - O passo `avisos-situacao` do diário (Infrastructure, `AvisosDeSituacao`, deploy-ci §5) tem laço próprio (as só leitura também recebem) e grava a marca por `ExecuteUpdate` condicionado à versão (`xmin`) da linha lida, fora da guarda de só leitura (é rastro do aviso, ADR 0015, item 3); o e-mail sai logo depois, fora da outbox, aos Donos (papel padrão Dono) ou, antes da liberação do envio, só ao criador (F14-43, RF-AUT-06). Os destinatários são buscados antes de marcar: sem nenhum, nada é marcado e o aviso continua devido. Falha do envio conta em `falhas` e devolve as marcas de antes, para o próximo diário tentar.
- **Transições** (o domínio recebe o instante; não lê o relógio):

| De \ Para | ATIVA | VENCIDA | CANCELADA | TESTE |
|---|---|---|---|---|
| TESTE | `Ativar` | `Vencer(agora)` | `Cancelar` | `Prorrogar` |
| VENCIDA | `Ativar` | — | `Cancelar` | `Prorrogar` |
| ATIVA | — | — | `Cancelar` | — |
| CANCELADA | `Reativar` | — | — | — |

  - `Vencer(agora)` (F14a): só em TESTE e com `agora ≥ FimDoTeste`; grava `SomenteLeituraDesde = agora`, que é a data do vencimento. Quem chama é o passo `vencimento-testes` do job diário (deploy-ci §5), que não toca a empresa fora dessa condição: rodar de novo não muda nada.
  - `Ativar(agora)`, `Prorrogar(ultimoDia, fuso, agora)`, `Cancelar(agora)` e `Reativar(agora)` (F14l) são chamadas pelas ações da área de operação (contrato §17), num escopo com o tenant fixado e marcado para a mudança de situação: a guarda de só leitura deixa passar o `Tenant` alterado só nos campos da situação (`Situacao`, `FimDoTeste`, `SomenteLeituraDesde`, `CanceladaEm`, `GravavelDesde`; ADR 0015, item 2).
  - `Ativar`: TESTE ou VENCIDA → ATIVA, com `FimDoTeste` e `SomenteLeituraDesde` nulos.
  - `Prorrogar`: TESTE ou VENCIDA → TESTE. Prorrogar até o dia D grava em `FimDoTeste` o início de D+1 no fuso do tenant (o calendário dele; numa meia-noite que não existe pelo horário de verão, o primeiro instante válido do dia), que precisa estar à frente de `agora`: D pode ser hoje, nunca um dia já passado. Da VENCIDA, `SomenteLeituraDesde` vira nulo.
  - `Cancelar`: TESTE, ATIVA ou VENCIDA → CANCELADA, com `CanceladaEm = agora`. VENCIDA → CANCELADA mantém `SomenteLeituraDesde` (o só leitura e a data do expurgo contam do vencimento); das demais, `SomenteLeituraDesde = agora`.
  - `Reativar`: CANCELADA → ATIVA, com `SomenteLeituraDesde`, `CanceladaEm` e `FimDoTeste` nulos (o histórico fica na trilha). A empresa já expurgada não existe mais: a área responde 404.
  - Saindo do só leitura (VENCIDA ativada ou prorrogada, CANCELADA reativada), `GravavelDesde = agora`.
  - Qualquer transição fora da tabela lança `TransicaoInvalidaException`.
- **Empresas anteriores ao F14** (decisão 13 do G2): a migration as põe em CANCELADA, com `CanceladaEm` e `SomenteLeituraDesde` em `2026-01-01T00:00:00Z` (já fora do prazo do expurgo) e sem `FimDoTeste`.
- **Demonstração** (RF-NEB-02): ATIVA com a marca `Tenant.Demonstracao` (coluna `demonstracao`, F14l), fora das transições: `Ativar`, `Prorrogar`, `Cancelar`, `Reativar` e `Vencer` lançam `TransicaoInvalidaException` nela (F14-69); por ser ATIVA, nunca vence nem é expurgada, e os passos do diário (vencimento, avisos, expurgos) ainda a excluem pela marca. Nasce só por `Tenant.CriarDemonstracao(id, nome, agora, criadoPor)` (F14s, F14-87): ATIVA, sem fim de teste nem documento, com o criador sendo a pessoa fictícia que é Dona, e o envio já liberado (`EnvioLiberadoEm` = criação) só para a tela não pedir a confirmação de um e-mail fictício. Nada sai dela: o `EnvioATerceiros` olha a marca antes da liberação (convite e link por e-mail → `DemonstracaoSemEnvioException`, avisos descartados, F14-89). `RestaurarDemonstracao(nome)` (F14-88) volta o nome e a configuração (portal, resposta, logotipo, SLA sugerido, fechamento automático) ao estado da criação, e só vale na demonstração. A carga dos dados fictícios inteiros (equipe, categorias, recorrências, cronômetro e portal, além do que é ligado a cliente) é a `SemeaduraDaDemonstracao` (Application), que descarta os eventos como a dos exemplos.

### 4.11.4 Documento da empresa (RF-AUT-09, F14g)
- `Tenant.Documento` (opcional, até 14 caracteres): CPF ou CNPJ de quem contratou o teste, normalizado pelo domínio (`Documento.Normalizar`: sem pontuação, letras do CNPJ alfanumérico em maiúsculas, dígitos verificadores conferidos). `Criar(..., documento)` o recebe; nulo só nas empresas anteriores ao F14g, e quem o exige no cadastro é a Application (F14-56). É o único lugar com o documento em claro, enquanto a empresa existe (design do F14, D8); o registro global guarda só o HMAC (§4.14).

### 4.11.5 Recebimento por e-mail (RF-SOL-11, F15b)
- `Tenant.CodigoEntrada` (até 8 caracteres): o código do endereço de entrada `{código}@{domínio de entrada}` (design do F15, D2 e D9; ADR 0016, item 3). Sorteado em `Criar` por `CodigoDeEntrada.Sortear()` (`RandomNumberGenerator`, 8 símbolos de `23456789abcdefghjkmnpqrstuvwxyz`, sem os ambíguos), não derivado do nome; único entre todas as empresas (índice único global, coluna `codigo_entrada`). É identificador de roteamento, não credencial: fica em claro. Nulo só na demonstração (`CriarDemonstracao` não sorteia, F15-96). As empresas anteriores ao F15 ganham o código na migration, com a aleatoriedade criptográfica do Postgres (`ScriptsDeDados.PreencherCodigoEntradaDasEmpresas`). O domínio não é do modelo: vem da configuração (`EmailEntrada__Dominio`), e a Application monta o endereço (`OpcoesEmailEntrada.EnderecoDe`).
- `SortearOutroCodigoEntrada()`: troca o código por outro sorteado, só na criação, quando o índice único recusa o primeiro (o cadastro grava de novo, até 5 vezes). Na demonstração → `TransicaoInvalidaException`. Não há troca do endereço pela empresa (spec do F15, fora de escopo).
- `Tenant.RecebimentoEmail` (padrão falso, coluna `recebimento_email`): só com ele ligado o e-mail ao endereço de entrada vira solicitação ou mensagem (a partir do F15d). `LigarRecebimentoEmail()` e `DesligarRecebimentoEmail()`; ligar o que já está ligado (ou desligar o desligado) não muda nada. Os dois lançam `TransicaoInvalidaException` na demonstração (F15-96), e ligar também sem código. A falta do domínio de entrada na configuração (F15-94) é conferida pela Application antes (`422 transicao-invalida`). Desligar não muda o código nem o que já entrou (F15-04). `RestaurarDemonstracao` deixa o recebimento desligado.
- Como o resto do `Tenant`, é dado da empresa: no só leitura, ligar e desligar são recusados (`422 empresa-somente-leitura`, F15-07; a Application confere antes da regra).

### 4.12 Categoria
- Nome obrigatório (≤ 100); `Renomear`, `Inativar`, `Reativar`. Inativa some da escolha em novas solicitações, mas continua nas antigas.
- Nome único por tenant é regra entre agregados: Application + índice único no banco.

### 4.13 Identidade e acesso
Desenho base do ADR 0001 (`Tenant`, `Usuario` global, `Vinculo` N-N, `Papel`, `Permissao`), com a extensão do ADR 0002: `Vinculo.ClienteId` e `Vinculo.EscopoPortal`, obrigatórios quando o papel é **Cliente** e proibidos nos demais.

`Vinculo.CapacidadeSemanal` (`Duracao?`, marco 13): horas por semana da pessoa no planejamento. Na equipe nasce com 40h e vai de 0 a 168h (zero tira a pessoa do planejamento); com papel Cliente é nula. Trocar entre papéis internos mantém o valor; virar Cliente zera para nulo.

---

### 4.14 Entidades globais (fora dos tenants)
Dados do fornecedor, não do prestador: sem `TenantId`, sem filtro global e sem entrar no expurgo por tenant (convenções §1). Cada uma só é usada pela feature que a grava e, quando houver, pela área de operação (ADR 0014, item 7), o que um teste de arquitetura confere.

#### Sugestao (RF-SUG-01, F13e)
- Sugestão de melhoria de alguém da equipe **para o fornecedor**: global, fora dos tenants (sem filtro global; não é dado do prestador). Campos: `Numero` (sequencial global, do banco), `EmpresaId` e `PessoaId` só como referência (não se chamam `TenantId`, para não entrarem no filtro nem no expurgo do tenant), `Texto` (10 a 2.000 caracteres, sem os espaços das pontas), `Tela` (rota modelo, até 200), `CriadaEm`, `AvisadaEm` (nulo enquanto não saiu em #sugestoes).
- Expurgo de cadastro abandonado e da empresa só leitura (F14i): a sugestão fica, com `EmpresaId` e `PessoaId` nulos (RNF-PRIV-01). Nenhuma rota lista ou devolve sugestões.

#### DocumentoTeste: registro de documento (RF-AUT-09, F14g; design do F14, D8)
- Registro de que um CPF ou CNPJ já teve teste, para valer "um teste por documento" mesmo depois do expurgo da empresa. Tabela `documentos_teste`, **sem referência à empresa nem à pessoa**. Campos: `Hash` (chave; HMAC-SHA256 do documento normalizado, em hexadecimal minúsculo, 64 caracteres; a chave fica fora do banco, `Documentos__ChaveHmac`), `PrimeiroTesteEm`, `LiberadoEm` e `LiberacaoUsadaEm` (nulos sem liberação). Concorrência otimista por `xmin`.
- `Registrar(hash, agora)` no cadastro que passa (F14-57). `LiberacaoDisponivel` = liberado e ainda não usado; `UsarLiberacao(agora)` no cadastro que a usa (F14-59), fora disso `TransicaoInvalidaException`: a liberação vale para um cadastro só. `Liberar(agora)` (F14l, F14-71 e F14-108) é chamada pela área de operação, que acha o registro pelo HMAC do documento digitado e não o guarda: grava `LiberadoEm = agora` e limpa `LiberacaoUsadaEm` (uma liberação já usada é substituída por uma nova); com uma liberação ainda disponível, `TransicaoInvalidaException`. Documento sem registro (nunca teve teste) não ganha registro: a área recusa.
- O cadastro (`ServicoAutenticacao.RegistrarAsync`, pelo `RegistroDocumentos` da Infrastructure) cria ou usa o registro na mesma transação da empresa: documento já registrado sem liberação disponível é recusado no campo `documento` (`400`), e nada é criado. Dois cadastros simultâneos com o mesmo documento: o segundo falha na chave ou na versão e recebe a mesma recusa.
- Sobrevive ao expurgo da empresa vencida ou cancelada (F14-37). O expurgo do cadastro abandonado (RF-AUT-07) apaga a linha que o próprio cadastro criou, achada pelo HMAC do `Tenant.Documento` e pelo instante do cadastro (`PrimeiroTesteEm` = `Tenant.CriadoEm`, gravados com o mesmo instante; decisão 16 do G2, F14-104, F14i). O cadastro que usou uma liberação não criou a linha: ela fica, e a liberação usada não volta (decisão do Daniel, 18/11). Por remoção direta, na transação do expurgo (`RegistroDocumentos`).

#### AceiteTexto: aceite dos textos legais (RF-AUT-11, F14h; design do F14, D10 e D16)
- Registro de que uma conta aceitou, ou marcou "ciente" de, uma versão de um texto legal. Tabela `aceites_textos`, global, **da conta** (sem empresa): `UsuarioId`, `Texto` (`TipoTextoLegal`: `Termos`, `Privacidade`), `Versao` (até 20 caracteres), `Fornecedor` (o nome do fornecedor que o texto trazia, até 200 caracteres, ADR 0017), `Forma` (`FormaAceiteTexto`: `Aceite` na caixa do cadastro ou do convite da equipe, `Ciente` no aviso de versão nova) e `RegistradoEm` (UTC). Chave (conta, texto, versão, fornecedor): a mesma versão com o mesmo fornecedor não duplica, e as anteriores ficam como histórico. Apagado com a conta (chave estrangeira em cascata para `usuarios`), no expurgo do cadastro abandonado e da empresa.
- `Registrar(usuarioId, texto, versao, fornecedor, forma, agora)`. As versões vigentes são a constante `TextosLegais` da Application (a mesma do arquivo do texto no SPA, convenções §4). **Pendente** = texto sem linha na versão vigente com o fornecedor configurado (`Fornecedor__Nome`; a falta de aceite também conta, F14-119, e trocar o nome deixa todos pendentes, ADR 0017); o `/auth/eu` lista os pendentes da equipe.
- Só com os textos publicados (`TextosLegais__Publicados`, D16): o cadastro e o aceite de convite da equipe gravam o aceite na mesma transação deles (só os textos ainda pendentes da conta), e o "ciente" grava a versão vigente de cada pendente. Desligada, nada é gravado nem listado. Não é gravação da empresa: segue no só leitura. Só o `RegistroAceites` da Infrastructure usa o tipo (teste de arquitetura).

#### ConviteEmpresa: convite de empresa do fornecedor (RF-AUT-08, F14n; design do F14, D12)
- Convite para uma empresa nova se cadastrar no modo convite (`Cadastro__Modo`, D11). Tabela `convites_empresa`, global (a empresa ainda não existe), **sem referência a empresa** (ADR 0014, item 7): `Id`, `Email` (normalizado por `Common.Email`), `CriadoEm`, `TokenHash` (SHA-256 do token do último envio, índice único), `EnviadoEm`, `ExpiraEm`, `UsadoEm`, `RevogadoEm` e `EntradaListaEsperaId` (a entrada da lista de espera de onde o convite saiu, F14o; nula no convite emitido direto). Concorrência otimista por `xmin`.
- `Emitir(id, email, validade, agora, entradaListaEsperaId?)` devolve o convite e o token em claro (só para o e-mail); `Reenviar(validade, agora)` gera outro token e reinicia a validade (o anterior para de valer), também no vencido; `Revogar(agora)`. Usado ou revogado → `TransicaoInvalidaException` nas duas. `Validar(token, agora)`: nem usado nem revogado, `agora < ExpiraEm` e o hash conferido em tempo constante. `EhDoEmail` compara o e-mail normalizado; `Usar(token, email, agora)` exige os dois (senão `TransicaoInvalidaException`) e grava `UsadoEm`: um cadastro só.
- `SituacaoEm(agora)` (`SituacaoConviteEmpresa`, não gravada): `USADO`, `REVOGADO`, `PENDENTE` ou `VENCIDO`. A validade vem de `Cadastro__DiasConvite` (7, decisão 7 do G2).
- A área de operação emite, reenvia e revoga (`Application.AreaOperacao`, com a trilha sem tenant); o cadastro (`ServicoAutenticacao.RegistrarAsync`) usa o convite pelo `RegistroConvitesEmpresa` da Infrastructure, na mesma transação da empresa, sem conhecer o tipo (teste de arquitetura). Uma linha por e-mail em aberto: a área recusa emitir outro enquanto houver um nem usado nem revogado.
- **Retenção (#213):** o passo `expurgo-convites` do job diário (`ExpurgoConvitesEmpresa`, no namespace do registro) apaga o convite 90 dias (`RetencaoDias`, constante) depois de `UsadoEm`, de `RevogadoEm` ou, sem os dois, de `ExpiraEm` (o vencimento do último envio); o pendente dentro da validade nunca sai, e o vencido reenviado conta do vencimento novo. A entrada da lista de espera de origem não muda (a chave estrangeira é do lado do convite) e fica até o descarte.

#### EntradaListaEspera: lista de espera (RF-AUT-08, F14o; decisão 5 do G2 do F14; design D12)
- Quem pediu para entrar enquanto o cadastro é por convite. Tabela `entradas_lista_espera`, global (a empresa ainda não existe), **sem referência a empresa** (ADR 0014, item 7): `Id`, `Nome` (até 200), `Email` (normalizado por `Common.Email`, **índice único**), `NomeEmpresa` (até 200), `Mensagem` (opcional, até 1.000; vazia vira nula), `CriadaEm` (a chegada, ordem da lista) e `ConvidadaEm` (nula enquanto aguarda). Concorrência otimista por `xmin`.
- `Registrar(id, nome, email, nomeEmpresa, mensagem, agora)` valida na ordem do formulário: obrigatório vazio ou e-mail inválido → `ArgumentException` no campo (F14-55). `Situacao` (`SituacaoEntradaListaEspera`, não gravada): `AGUARDANDO` sem `ConvidadaEm`, `CONVIDADA` com. `Convidar(agora)` grava `ConvidadaEm`; já convidada → `TransicaoInvalidaException`.
- A inscrição pública (`Application.ListaEspera`) grava pela `RegistroListaEspera` da Infrastructure, que insere e deixa o índice único decidir: e-mail que já está não duplica nem muda a entrada existente (F14-53). A área de operação (`Application.AreaOperacao`) convida a partir da entrada (o convite sai pelo mesmo caminho da emissão direta, com `EntradaListaEsperaId`, e a entrada fica convidada na mesma gravação; F14-76) e descarta, apagando a entrada (F14-77): a chave estrangeira do convite vira nula (`ON DELETE SET NULL`) e o convite continua. Só essas features e as consultas da área usam o tipo (teste de arquitetura).

### 4.15 Entrada por e-mail (RF-SOL-11, RF-SOL-15, F15d, F15h; design do F15, D6 e D10; ADR 0016, itens 4 e 8)

#### EmailRecebido: registro de entrada
- Raiz por tenant, **sem cliente** (o remetente pode nem ser contato), tabela `emails_recebidos`. Um por e-mail aceito para a empresa: `ChaveEntrada` (SHA-256 em hex minúsculo do `Message-ID` normalizado e do destino, ou do MIME inteiro e do destino quando não há `Message-ID`; índice único `(tenant_id, chave_entrada)`), `RemetenteHash` (SHA-256 do e-mail do `From` normalizado; nulo quando o `From` não tem um endereço só), `RecebidoEm` (o instante da recepção, em UTC; nunca o `Date` do e-mail) e `Resultado` (`ResultadoEntradaEmail`: `SOLICITACAO`, `MENSAGEM`, `TRIAGEM`, `IGNORADO`, `RETIDO`). Nada do assunto, do texto nem dos endereços em claro: `Registrar` recusa (`ArgumentException`) o que não for hash.
- Serve à idempotência (a repetição da mesma entrega esbarra no índice e não grava de novo; a corrida de duas é reconhecida pelo nome do índice) e às contagens dos limites (F15n; índice `(tenant_id, recebido_em)`; contrato §18). Da abertura (F15g) e da resposta na conversa (F15i): `SolicitacaoId` (obrigatório com `SOLICITACAO` e `MENSAGEM` e proibido nos outros resultados; sem FK; na resposta, a base da contagem por solicitação do F15n) e `Recusados` (`AnexosRecusados`: nome e `MotivoRecusaAnexo` de cada anexo que não entrou, `GRANDE_DEMAIS`, `TIPO_NAO_PERMITIDO`, `ALEM_DO_LIMITE`, na ordem do MIME; `jsonb`, nulo sem recusados; com `SOLICITACAO` pelo `Registrar`, que o aviso de recebida lê, e com `MENSAGEM` pelo `RegistrarResposta`, F15j). Da triagem (F15h): `ItemTriagemId` (obrigatório com `TRIAGEM` e proibido nos outros; sem FK). O id da mensagem não é guardado: o aviso dos recusados da resposta lê o próprio registro.
- `RegistrarResposta(..., solicitacaoId, contatoId, recusados?)` (F15j; F15-34): o registro `MENSAGEM` da resposta que entrou na conversa; com recusados, guarda a lista e emite `AnexosDoEmailRecusados` (Id do registro, solicitação e **quem respondeu**, o contato da solicitação ou o colega), que leva ao aviso a ele (§7). `contatoId` vazio → `ArgumentException`.
- `Reter(..., remetenteHash, agora, primeiroDaHora)` (F15n; F15-90 a F15-92; D12): o registro `RETIDO` do e-mail acima de um limite (por remetente, por empresa ou por solicitação, contados pela Application em `LimitesDeEntrada`), sem solicitação, item nem recusados. Com `primeiroDaHora` (a Application confere que não há outro `RETIDO` na hora cheia, em UTC; o Domain não lê o relógio), emite `EmailsRetidosPeloLimite`, que leva ao aviso no sino (§7). O `RETIDO` e o `IGNORADO` não contam em limite nenhum.
- Gravado pela Application (`ComandosEntradaEmail`) num escopo com o tenant do destino fixado, depois da admissão (`AdmissaoDeEntrada`): empresa desconhecida, só leitura ou com o recebimento desligado não ganha registro (F15-05, F15-19, F15-22). O e-mail novo de remetente conhecido abre a solicitação e fica `SOLICITACAO` (F15f); o não identificado vai à triagem e fica `TRIAGEM` (F15h); a resposta de um contato ativo do cliente da solicitação ao endereço da conversa entra na conversa e fica `MENSAGEM` (F15i, F15j: o token procurado só na empresa do código; sem conversa com ele, o e-mail segue como e-mail novo, F15-40); a de quem não é contato do cliente vai à triagem e fica `TRIAGEM` (F15-39); a resposta a uma solicitação encerrada abre outra e fica `SOLICITACAO` (F15-33); a resposta só com a citação fica `IGNORADO` (F15-36). O automático, o laço e o filtro do provedor (`DescarteDeEntrada`, função pura da Application; F15e, D11 e D12) também ficam `IGNORADO`: o registro mantém a idempotência, e nada mais é criado.
- Dado da empresa no só leitura (a guarda recusa) e dado no expurgo do cadastro; some no contexto de contato. Retenção de 7 dias (`EmailEntrada__DiasRegistro`, de 1 a 90) pelo passo `expurgo-email-entrada` do diário (`ExpurgoEmailEntrada`, em `Persistence.EntradaEmail`; F15e, D16): `ExecuteDelete` sem os filtros, em todas as empresas de uma vez, inclusive as só leitura, porque o prazo é de dado pessoal, não de operação (ADR 0015, itens 3 e 4).

#### ItemTriagemEmail: e-mail na triagem (F15h; RF-SOL-15; design D10; ADR 0016, item 4)
- Raiz por tenant, **sem cliente** (ADR 0002: o remetente pode nem ser contato), tabela `itens_triagem_email`, índice `(tenant_id, recebido_em)`. Nasce na chegada do e-mail de remetente não identificado (`Receber`) e **nunca é editado**: sai inteiro numa das ações da equipe (converter, juntar, descartar; F15k a F15m) ou no expurgo do diário (30 dias, F15k). Não registra evento: a chegada à triagem não avisa nem responde ninguém.
- Campos: `RemetenteEmail` (o `From` normalizado como o e-mail dos contatos, nulo sem um endereço só), `RemetenteNome` (o nome do `From`, ≤ 200), `Assunto` (numa linha, ≤ 998), `Texto` (só texto, ≤ 10.000), `RecebidoEm` (UTC, o da recepção), `Motivo` (`MotivoTriagem`: `DESCONHECIDO`, `CONTATO_INATIVO`, `MAIS_DE_UM_CLIENTE`, `REMETENTE_NAO_CONFIRMADO`, `NAO_CONTATO_DA_SOLICITACAO`, este da resposta à conversa, F15j), `ClientesPossiveis` (`uuid[]`, dois ou mais, sem repetir, só com `MAIS_DE_UM_CLIENTE`; vazio nos outros), `Anexos` (`Anexo`, filhos na tabela `anexos_triagem_email`, até 5, validados pela política como os da interação; chave `{tenantId}/triagem/{itemId}/{anexoId}`) `Recusados` (`AnexosRecusados`, `jsonb`, nulo sem recusados) e `SolicitacaoRespondidaId` (F15-39: a solicitação a cuja conversa o e-mail respondeu, sem FK; obrigatória com `NAO_CONTATO_DA_SOLICITACAO`, aceita com `REMETENTE_NAO_CONFIRMADO`, proibida nos outros; `ArgumentException`). Versão por `xmin`.
- Quem decide o motivo é a Application (`IdentificacaoDoRemetente.Classificar`): sem contato com o e-mail → `DESCONHECIDO`; com contato, mas sem a autenticidade → `REMETENTE_NAO_CONFIRMADO`; ativos em dois ou mais clientes ativos → `MAIS_DE_UM_CLIENTE`; nenhum ativo de cliente ativo → `CONTATO_INATIVO`. Na resposta à conversa (`IdentificacaoDoRemetente.DaSolicitacao`, F15j): contato ativo do cliente da solicitação sem a autenticidade → `REMETENTE_NAO_CONFIRMADO`; quem não é contato ativo dele, de cliente ativo → `NAO_CONTATO_DA_SOLICITACAO`; o texto do item é o texto novo, sem a citação.
- Dado da empresa no só leitura e dado no expurgo do cadastro (e nos exemplos: um item na triagem conta como dado próprio); some no contexto de contato, e a guarda recusa gravá-lo nele (não tem cliente). Apagado com a empresa, com os anexos no storage (`ApagadorDeEmpresa`).
- **Saída (F15k, F15l, F15m):** descartar (`ComandosTriagemEmail.DescartarAsync`, com `solicitacao.criar`) remove o item pela unidade de trabalho, com a versão lida: os anexos saem do banco em cascata e do storage depois do commit, e a trilha `triagem.descarte` guarda só o motivo. Dois tratamentos ao mesmo tempo: o `DELETE ... WHERE xmin = ...` do segundo não acha a linha, e a falha de versão vira `TriagemJaTratadaException` (`409 triagem-ja-tratada`); quem chega depois não acha o item (`404`). Sem `If-Match`: o item não muda. Converter (F15l; `ConversaoTriagemEmail.ConverterAsync`, com `solicitacao.criar` e, para cadastrar o remetente, `cliente.gerenciar`): a solicitação nasce pelo núcleo da abertura pelo contato (`AberturaPeloContato`), como a aberta por e-mail (origem EMAIL, título do assunto sem os prefixos, o texto como descrição, o contato escolhido, prioridade MÉDIA, sem responsável, contrato como no portal); os anexos do item são copiados para a chave da solicitação e viram a primeira mensagem EXTERNA do contato no canal E-mail; os recusados na chegada viram a nota do sistema; o contato é um ativo do cliente ativo escolhido ou o remetente, cadastrado por `Cliente.AdicionarContato` (RF-CLI-02); o item sai na mesma transação, com a trilha `triagem.conversao`, e a corrida com outro tratamento cai no mesmo `409`. Juntar (F15m; `JuncaoTriagemEmail.JuntarAsync`, com `solicitacao.criar` e `solicitacao.comentar`): o texto e os anexos do item entram na solicitação escolhida (aberta à conversa, de cliente ativo; FECHADA ou CANCELADA → `SolicitacaoEncerradaException`) como mensagem EXTERNA de um contato ativo do cliente dela, no canal E-mail, pelo núcleo da resposta do contato (`RespostaPeloContato`), com o mesmo `InteracaoRegistrada` (retomada de AGUARDANDO_CLIENTE, avisos à equipe, nada ao contato); os anexos copiados para a chave da solicitação, os recusados na nota do sistema, o item fora na mesma transação, com a trilha `triagem.juncao`. Na conversão e na junção, a cópia que falha porque o item já saiu (os arquivos dele foram apagados por quem tratou antes) também é a corrida: `409`. **Retenção:** o passo `expurgo-email-entrada` do diário (`ExpurgoEmailEntrada.ExpurgarTriagemAsync`, o mesmo ponto revisado do registro de entrada) apaga o item com mais de `EmailEntrada__DiasTriagem` dias (padrão 30, de 1 a 90), sem os filtros, em todas as empresas, inclusive as só leitura (F15-77, F15-107; D16), lendo antes as chaves dos anexos e tirando-as do storage depois do `DELETE`.

## 5. Value objects

| VO | Composição | Regras |
|---|---|---|
| `Duracao` | `Minutos: int` | ≥ 0 (negativo só em `AjusteSaldo`, via `DuracaoAssinada`); soma/subtração retornam nova instância; `FromHoras(h, m)`; formatação "3h20" só na apresentação. |
| `Periodo` | `Inicio: DateOnly`, `Fim: DateOnly?` | fim ≥ início; `Contem(data)`. |
| `MesReferencia` | `Ano`, `Mes` | mês civil de apuração e de fechamento; `De(data)`, `Contem(data)`; formato `yyyy-MM`. |
| `PoliticaSla` | 4 × `PrazoSla` (`Prioridade`, `PrimeiraResposta: Duracao`, `Resolucao: Duracao`) | exatamente um por prioridade; prazos > 0; resolução ≥ primeira resposta (`SlaIncompletoException`); igualdade independe da ordem. |
| `RelogioSla` | ver §4.4 | só muda via métodos de `Solicitacao`. |
| `Solucao` | `Problema?`, `Causa?`, `Texto` | texto obrigatório (≤ 10.000); problema e causa ≤ 2.000; textos aparados, vazio vira nulo. |
| `ModeloTarefa`, `RegraRecorrencia` | ver §4.9 | igualdade por valor (inclusive a checklist do modelo). |
| `JanelaDiaria` | `DiaSemana`, `Inicio: TimeOnly`, `Fim: TimeOnly` | início < fim. |
| `PoliticaAnexos` | `TamanhoMaximoBytes`, `TiposPermitidos`, `MaximoPorInteracao` | limites > 0; ao menos um tipo; tipos sem diferenciar maiúsculas. |
| `NovoAnexo` | `NomeArquivo`, `TipoConteudo`, `TamanhoBytes`, `ChaveArmazenamento` | validado em `Interacao.Registrar`. |
| `AnexosRecusados` | `Itens: AnexoRecusado[]` (`NomeArquivo`, `Motivo: MotivoRecusaAnexo`) | ao menos um; nome obrigatório (≤ 255); igualdade pela sequência (F15g, registro de entrada). |

---

## 6. Serviços de domínio

Puros e determinísticos — principal alvo dos testes unitários.

### 6.1 CalculadoraSla
- `Somar(calendario, inicio: DateTimeOffset, minutosUteis: int): DateTimeOffset` — anda pelo expediente no fuso do tenant, pulando fora do horário, fins de semana e feriados.
- `MinutosUteisEntre(calendario, de, ate): int`.
- A situação do SLA é calculada pelo próprio `RelogioSla` (§4.4), que usa estas duas operações.
- Regras de borda: início fora do expediente começa a contar na próxima abertura; horário de verão resolvido pela conversão de fuso (o cálculo anda em hora local e converte de volta para UTC).

### 6.2 GeradorDeDatas
- `Proxima(regra, aPartirDe: DateOnly): DateOnly?` (nula depois do fim) e `Ocorrencias(regra, de, ate)`.
- Clamp de fim de mês sem "contaminar" os meses seguintes: dia 31 gera 31/01, 28/02, 31/03.

---

## 7. Eventos de domínio

| Evento | Disparado por | Reação (handler na Application) |
|---|---|---|
| `SolicitacaoAberta` | `Solicitacao.Abrir` | E-mail "recebida #N" ao contato (`AvisosAoContato`, 7c1); e-mail/notificação interna. |
| `SolicitacaoStatusAlterado` | toda transição (inclusive resolver, reabrir, fechar, cancelar) | Notificar contato quando o status **externo** muda (`ExternoMudou`), exceto onde um evento específico já notifica (resolvida). |
| `SolicitacaoAtribuida` | `Atribuir` (só quando muda) | E-mail interno de atribuição (RF-NOT-02). |
| `SolicitacaoContatoAlterado` | `TrocarContato` (só quando muda; F23a) | Auditoria `solicitacao.contato`, na mesma transação. |
| `SolicitacaoReaberta` | `Reabrir` | Notificar responsável (motivo no evento). |
| `SolicitacaoResolvida` | `Resolver` | E-mail ao contato com link de aprovação; agenda fechamento automático (RF-SOL-09). |
| `InteracaoRegistrada` | `Interacao.Registrar` | Primeira resposta (§3.1); retomar se cliente respondeu; notificar a outra parte. |
| `TarefaCriada`, `TarefaAtribuida`, `ComentarioTarefaRegistrado` | `Tarefa`, `ComentarioTarefa` | Seguimento automático (`SeguimentoAutomatico`, RF-COL-03); o comentário avisa quem segue. |
| `TarefaStatusAlterada` | toda transição da tarefa | Aviso SEGUIDAS a quem segue (`AvisosAosSeguidores`). |
| `TarefaProjetoAlterado` | `Tarefa.MoverParaProjeto` (só quando muda) | Linha `TAREFA_PROJETO` no feed (`RegistroDeAtividades`). |
| `PessoasMencionadas` | `Interacao.Registrar` (INTERNA), `ComentarioTarefa.Registrar` | Aviso de menção no sino e por e-mail (`AvisosDeMencao`, RF-COL-02). |
| `ApontamentoRegistrado/Alterado/Excluido` | `Apontamento` | Checar limiares de consumo (RF-CTR-07). |
| `TarefaConcluida` | `Tarefa.Concluir` | (v1) nada obrigatório; (v2) sugerir resolver a solicitação se todas as tarefas concluíram. |
| `ConvitePortalCriado` | `ConvitePortal.Criar` | Gera o token e envia o e-mail de aceite (§4.10.1). |
| `AnexosDoEmailRecusados` | `EmailRecebido.RegistrarResposta` com recusados (F15j) | Aviso `aviso-anexos-recusados` a quem respondeu por e-mail (contato da solicitação ou colega), com a lista lida do registro, só com o número da solicitação (sem o título) e sem link (`AvisosAoContato`; F15-34). |
| `EntregaLida` | `LeituraEntrega.Registrar(..., primeiraDaEntrega: true)`: a primeira leitura da entrega, conferida depois da trava (F17e) | Aviso `ENTREGAS` no sino e por e-mail a quem marcou e ao responsável de agora, sem repetir, só a quem ainda é da equipe e tem `solicitacao.ver`; chave `entrega-lida:{entregaId}` (`AvisosDeEntrega`; F17-34 a F17-39). No só leitura a outbox descarta (F17-53). |
| `EmailsRetidosPeloLimite` | `EmailRecebido.Reter` do primeiro retido da hora na empresa (F15n) | Aviso no sino (sem e-mail) a quem tem `solicitacao.criar`, com a chave da hora cheia, no máximo um por hora na empresa, sem nada do e-mail (`AvisoDeEmailsRetidos`; F15-90 a F15-92). |

**Avisos ao contato (7c1, RF-NOT-01):** `AvisosAoContato` reage a `SolicitacaoAberta`, `InteracaoRegistrada` (EXTERNA da equipe), `SolicitacaoStatusAlterado` (só para AGUARDANDO_CLIENTE) e `SolicitacaoResolvida`. Destinatário: o contato da solicitação, ativo, de cliente ativo; o que leva link relê o contato depois da trava da solicitação (convenções §1), então o aviso que cruza com a troca vai ao novo (F23a). Reage também a `AnexosDoEmailRecusados` (F15j), com o destinatário do evento (quem respondeu) e sem link. Link: portal para quem tem conta; sem conta, link de acesso novo a cada e-mail (decidido em 13/10). Depois que o e-mail sai, ele substitui os emitidos antes para a mesma solicitação e contato (F23b, §4.10); recusado pelo provedor, só o novo é revogado; sem saber se saiu, nenhum muda.

**Avisos à equipe (7c2, RF-NOT-02):** `SolicitacaoAberta.AbertaPor` e `SolicitacaoAtribuida.AtribuidoPor` levam quem agiu (opcionais; `Abrir(..., abertaPor)` e `Atribuir(responsavel, atribuidoPor)`), para não avisar quem abriu nem quem se atribuiu. Alertas de SLA: `AlertasSla` no `tick`, com marcador (`marcadores_aviso`) por solicitação e chave `sla:{início do ciclo}:{situação}`.

Despacho **dentro da mesma transação** para efeitos de estado (primeira resposta, retomada) e **após o commit** para efeitos externos (e-mail), via outbox simples na Infrastructure — e-mail nunca sai de uma transação que falhou.

**Como funciona (Infrastructure, `UnitOfWork`):**
1. `SalvarAsync` recolhe os eventos das raízes rastreadas e chama os `IManipuladorEvento<T>` (Application). Eventos gerados por eles são despachados na rodada seguinte; mais de 5 rodadas é tratado como ciclo e aborta.
2. Todos os eventos despachados vão para `outbox_mensagens` (JSON + tipo + tenant da raiz) na mesma transação; salva e faz commit. Qualquer falha desfaz tudo, inclusive a outbox.
3. O `ProcessadorOutbox` entrega cada mensagem aos `IManipuladorPosCommit<T>` num escopo com o contexto fixado no tenant dela, na ordem de gravação. Entrega "pelo menos uma vez" (manipuladores idempotentes); falha reagenda com espera de 1, 2, 4, 8 min e, na 5ª, tira da fila com o erro guardado. Mensagem de empresa só leitura (VENCIDA ou CANCELADA) não é entregue: sai da fila marcada como descartada (`erro` com o motivo), sem nova tentativa, e a quantidade vai ao log (F14d, ADR 0015, item 5). O descarte tira da fila o evento inteiro, inclusive o feed e o sino que ele ainda não gerou: perde-se o que foi gravado entre o commit e o vencimento e ainda não tinha sido entregue, e o descartado não volta se a empresa voltar a gravar. Só eventos de domínio do tenant passam por aqui; os e-mails da conta e os avisos de situação aos Donos saem fora da outbox e não são descartados.

---

## 8. Consequências para o read side

Não são estado de domínio; vivem como queries na Application (`read-side-acordu-v1.md`):

- **Consumo do contrato** no período e **saldo do banco de horas**.
- **Extrato do portal** (apontamentos visíveis agrupados por solicitação).
- **Fila, SLA em risco/violado** (dashboard) — a situação é recalculada pela `CalculadoraSla` a partir do `RelogioSla` persistido.
- **Progresso de projeto**.
- **Solicitações semelhantes resolvidas** (full-text + trigramas).

---

## 9. Diretrizes de codificação do domínio

- Vale tudo de `convencoes-codigo-acordu.md`.
- `Duracao` em todo lugar onde há tempo gasto/previsto; nenhum `int minutos` solto em assinatura pública.
- Nenhum `DateTime.Now`/`UtcNow` no `Acordu.Domain`: o instante entra por parâmetro; a Application usa `TimeProvider` (.NET) para obtê-lo, o que também permite testes com relógio falso.
- Exceções de domínio específicas: `TransicaoInvalidaException`, `PeriodoFechadoException`, `ContratoIncoerenteException`, `SlaIncompletoException`.
- DTOs de portal ficam em namespace separado (`Acordu.Application.Portal`) e nunca reaproveitam DTOs internos (RNF-SEG-03).

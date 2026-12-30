# F22 — notas do analista (29/12/2026)

Levantamento no código, base `3cf363c`. "Alcança" = muda na anonimização; "expurgo" = sai sozinho; "fica" = permanece.

## Achados que mudam o desenho

1. **O autor de mensagem de quem tem conta é a conta, não o contato.** `ComandosPortal`, `ComandosEntradaEmail` e `ConversaoTriagemEmail` gravam `AutorId = UsuarioId ?? ContatoId`, e `Nomes.DeAutoresAsync` procura primeiro em `usuarios`. O nome mostrado é `usuarios.nome`, que pode diferir de `contatos.nome` (o aceite do convite deixa escolher). Trocar só `contatos` não anonimiza essas mensagens. A premissa do F17 (D10, "nome pelo cadastro atual") vale só para leituras e para quem não tem conta.
2. **Revogar o acesso limpa `contatos.usuario_id`.** Depois disso a ligação entre a conta e o contato só está em `convites_portal` (`contato_id`, `usuario_id`, `aceito_em`). `convites_portal` não tem expurgo próprio. A demonstração liga a conta sem convite (`SemeaduraDaDemonstracao`).
3. **Conta apagada deixa autor sem nome:** `Nomes` devolve texto vazio e a trilha, "Usuário removido".
4. **Um vínculo por conta e empresa:** os períodos em que uma conta foi de contatos diferentes não se sobrepõem (F22-14).
5. **`TemRastroForaAsync`** (`ApagadorDeEmpresa`) só olha outras empresas. Aqui é preciso olhar também esta: horas e tarefas de quem já foi da equipe, e outro contato que usou a conta (F22-26).
6. **Não há como trocar o contato de uma solicitação:** `Solicitacao.ContatoId` só é definido em `Abrir`.
7. **`If-Match` é opcional**, e a edição de contato sem ele pode gravar por cima (F22-48). `ControleVersao.Esperar` só marca a raiz quando a versão vem.
8. **`outbox_mensagens` não tem expurgo** (só sai com a empresa). Guarda ids; exceção: `SolicitacaoReaberta.Motivo`, texto livre. Fora do marco; candidata a issue.
9. A ficha esconde as ações quando o cliente está inativo (`editavel`); F22-53 pede a ação também nesse caso.

## Onde o dado do contato fica ou aparece

| Lugar (tabela.coluna) | Código | Conteúdo | Destino |
|---|---|---|---|
| `contatos.nome`, `email`, `telefone`, `cargo` | `Domain/Entities/Contato.cs` | dado direto | alcança |
| `contatos.usuario_id` | idem | ligação com a conta | alcança (sai) |
| `usuarios.nome`, `email`, `normalized_email`, `user_name`, `normalized_user_name`, `password_hash` | `Infrastructure/Seguranca/Usuario.cs` | conta global | apaga sem outro uso; senão fica |
| `usuario_claims`, `usuario_logins`, `usuario_tokens` | `IdentidadeConfiguration.cs` | Identity | seguem a conta |
| `sessoes_conta.navegador`, `sistema` | `SessaoConta.cs` | sessões | encerradas nesta empresa; somem com a conta ou 30 dias depois do fim |
| `refresh_tokens.hash` | `RefreshToken.cs` | hash | revogados; idem |
| `tokens_conta.hash` | `TokenConta.cs` | hash | segue a conta |
| `trocas_email.email_novo` | `TrocaEmail.cs` | só equipe troca e-mail | segue a conta |
| `segundos_fatores`, `codigos_recuperacao` | `SegundoFator.cs`, `CodigoRecuperacao.cs` | segredo cifrado, hash | seguem a conta |
| `aceites_textos.usuario_id` | `Domain/Entities/AceiteTexto.cs` | contato não aceita textos; só de quem também é equipe | segue a conta |
| `vinculos` | `Vinculo.cs` | acesso | alcança (sai) |
| `convites_portal.contato_id`, `usuario_id`, `token_hash` | `ConvitePortal.cs` | só ids e hash | pendente revogado; a linha fica |
| `acessos_portal.contato_id`, `token_hash` | `AcessoPortal.cs` | só ids e hash | revogado; a linha fica |
| `solicitacoes.contato_id` | `Solicitacao.cs` | id; nome na hora (`ConsultasSolicitacao`) | rótulo |
| `solicitacoes.titulo`, `descricao`, `solucao_*`, `motivo_cancelamento`, `busca_tsv` | `Solicitacao.cs`, `SolicitacaoConfiguration.cs` | texto livre e índice de semelhantes | fica |
| `interacoes.autor_id` | `Interacao.cs` | contato ou conta | rótulo |
| `interacoes.texto` (e nota do sistema com nomes de anexos) | `Interacao.cs`, `AnexosDaEntrada.cs` | texto livre, assinatura de e-mail | fica |
| `anexos.nome_arquivo` e o arquivo no storage | `Anexo.cs`, `ArmazenamentoS3.cs` | livre | fica; a chave não tem nome |
| `entregas_formais` | `EntregaFormal.cs` | ids da equipe | nada |
| `leituras_entrega.contato_id` | `LeituraEntrega.cs` | id; nome na hora (`ConsultasEntrega`) | rótulo |
| `atividades.autor_id` | `Atividades/RegistroAtividades.cs` | id; nome na hora | rótulo; expurgo 90 dias |
| `notificacoes.titulo` (chave `entrega-lida:{entregaId}`) | `AvisosDeEntrega.cs` | nome copiado no título | alcança; expurgo 90 dias |
| `notificacoes.titulo` (demais) | `AvisosAEquipe.cs` etc. | título da solicitação, texto livre | fica até 90 dias |
| `outbox_mensagens.conteudo`, `autor_id`, `erro` | `MensagemOutbox.cs`, `EventosSolicitacao.cs` | ids; `Motivo` da reabertura; erro sem destinatário no Resend | fica (achado 8); avisos leem o contato na hora do envio |
| `conversas_por_email.message_id_origem`, `assunto_origem` | `ConversaPorEmail.cs` | id técnico do e-mail (pode trazer o domínio) e assunto | fica: mantém o fio dos avisos ao colega; texto livre |
| `emails_recebidos.remetente_hash`, `recusados` | `EmailRecebido.cs` | SHA-256 do e-mail, nomes de arquivos | expurgo 7 dias |
| `itens_triagem_email.remetente_email`, `remetente_nome`, `assunto`, `texto`, `recusados`; `anexos_triagem_email` | `ItemTriagemEmail.cs` | dado direto | aviso; expurgo 30 dias ou ao tratar |
| `auditoria.dados` | `AcoesAuditoria.cs` e usos | `portal.*` e `triagem.*` só com ids | nada |
| `auditoria.dados` de `login.falha` (sem tenant) | `ServicoAutenticacao.FalhaNoLoginAsync` | e-mail digitado | expurgo 12 meses |
| `auditoria.usuario_id`, `ip` (`login.sucesso`, `portal.link.troca`) | `ConsultasAuditoria.cs` | nome da conta na hora, IP | nome não aparece; IP 12 meses |
| `clientes.*`, `clientes.observacoes` | `Cliente.cs` | dados do cliente (pode ser a pessoa), texto livre | fica, com aviso |
| `tarefas`, `itens_checklist`, `comentarios_tarefa`, `anexos_comentario_tarefa`, `apontamentos`, `projetos`, `recorrencias`, `contratos`, `ajustes_saldo` | entidades respectivas | só texto livre da equipe | fica |
| `sugestoes.texto` | `Sugestao.cs` | texto da equipe, fora dos tenants | fica |
| `convites_equipe.email`, `convites_empresa.email`, `entradas_lista_espera` | entidades respectivas | só se a pessoa também foi convidada por outra via | fica: outra finalidade, prazos próprios |
| `preferencias_notificacao`, `assinaturas_agenda`, `seguidores` | Infrastructure | só equipe | nada |
| `ocorrencias_erro`, `marcas_operacao` | `Operacao/` | sem dado pessoal | nada |
| Exportações CSV | `CsvSolicitacoes`, `CsvClientes`, `CsvProjetos`, `CsvContratos`, `CsvRecorrencias`, `CsvRelatorioHoras` | sem contato | nada |
| CSV da auditoria | `CsvAuditoria.cs` | "Quem" | rótulo ou sem nome |
| CSV importado e recusadas (F21) | `Clientes/Importacao/` | não é guardado | nada |
| Tempo real (SSE) | `TempoReal/` | sinais | nada; conferir no design |
| Logs | `EnviadorEmailResend`, `RecebedorDeEmail`, `ManipuladorExcecoes` | categoria, desfecho e ids; o conteúdo do e-mail só no envio por log de desenvolvimento | nada |
| E-mails enviados (caixas, Resend) | — | fora do banco | fora do alcance |
| Backups (R2) | `backup.yml` | banco inteiro | 14 dias |

Não existem no código: bloqueio de entrega de e-mail (*bounce*), união de contatos e filtro ou busca por contato. A lista de clientes procura só nome, razão social e documento do cliente; por isso não há cenário de busca pelo nome antigo. Os textos livres continuam no índice de solicitações semelhantes.

## Escolhas da spec

- Edição e reativação recusadas depois de anonimizar: consequência de "sem volta" (issue). A repetição não faz nada (F22-07).
- F22-04: o contato de exemplo não tem regra própria.
- F22-28: a confirmação descreve as duas possibilidades da conta com o mesmo texto; não pode dizer qual aconteceu.
- F22-48 e F22-49 descrevem só o resultado; trava ou versão é do design.

## Para o arquiteto

- Segurança §6 ("exclusão de contato anonimiza nome/e-mail nas interações") e contrato §4.2 (`DELETE` "A conta global dele continua existindo") precisam ser corrigidos.
- F22-66 pede uma fonte dos identificadores fora do banco, porque a trilha volta com o backup; o log da API só com ids serviria. Conferir a retenção do log.
- Tamanho estimado: cerca de 4 PRs (domínio e nomes; acesso, conta e trilha; tela; textos e guia).
- Falta a linha do F22 no `docs/specs/README.md`: o handoff limitou os arquivos desta etapa.

## Devolução da etapa 2 (F22-67 a F22-81)

Conferido no código:

- **Sino:** `AvisosDeEntrega.Titulo` monta `Entrega lida em #N: {arquivo}, por {contato}` numa coluna só; o nome do arquivo é livre e pode conter ", por ". Cortar no primeiro ", por " estragaria o título (F22-80). A entrega e quem leu saem da chave `entrega-lida:{entregaId}` e de `leituras_entrega`. Na troca de versão, a anterior ainda grava o título com o nome depois da migration (F22-79).
- **Auditoria:** nas ações `conta.*`, `alvo_id` é a própria conta. `CsvAuditoria.Item` escreve "Pessoa {Id}", e `RegistroAuditoriaDto.Usuario.Id` também leva o Id. O F22-51 fala só do nome; o F22-81 cobre o Id.
- **Solicitação sem o contato (pergunta 8):** `AguardarCliente` pausa o prazo de resolução; a equipe pode retomar, resolver ou cancelar. `FechamentoAutomatico` fecha a RESOLVIDA depois de `DiasFechamentoAutomatico`, sem olhar se há contato, e FECHADA não reabre. "Ninguém do cliente" não é absoluto: o colega com escopo `TODAS_DO_CLIENTE` responde, aprova e reprova, e `ComandosLinkPortal.EmitirAsync` aceita link para qualquer contato ativo do cliente. Os avisos, porém, só vão ao contato da solicitação.
- **Inativar não apaga a conta** (`RevogacaoAcessoPortal`): só vínculo, sessões, convites e links. Base da frase nova da pergunta 1.
- **Só leitura:** a guarda do `AcorduDbContext` recusa no `SaveChanges`. O expurgo já passa fora dela como ação do sistema (`ApagadorDeEmpresa`, ADR 0015, item 3).

Para o arquiteto:

- **D2:** o registro precisa também do número do rótulo. Só com Ids e instante, o mesmo N depende de refazer em ordem e de todos os contatos existirem na cópia; o contato cadastrado depois dela some e deslocaria os seguintes (F22-74). O número não é dado pessoal.
- **D2:** "pelo mesmo caso de uso" esbarra na guarda de só leitura (F22-73), e o autor e o instante da trilha têm de ser os originais (F22-68), não os do job. Conferir se o ADR 0015, item 3, cobre ou precisa de nota.
- **D2:** a retenção do log precisa ser maior que 14 dias, conferida, não suposta (F22-67).
- **D6:** a migration e a leitura precisam cobrir F22-79 e F22-80.

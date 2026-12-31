# F23 — notas do analista (31/12/2026)

Fatos do código, base `9b8c248`. Sem proposta de solução. Caminhos a partir de `src/`.

**Issues:** o analista não pôde ler os corpos da #319 e da #411. O orquestrador comparou os dois com a spec em 31/12/2026: nada contraria nem falta.

## Espera e contagem

1. **Não há "aguardando desde" para toda solicitação.** `Solicitacao` (`Acordu.Domain/Entities/Solicitacao.cs:70-81`) guarda abertura, primeira resposta, resolução, fechamento e cancelamento. `RelogioSla.PausadoDesde` só existe com contrato (`Solicitacao.cs:66`, `:246`), e `TrocarContrato` no meio da espera põe nele o instante da troca (`:219-222`). F23-14 pede lembrete sem SLA. A auditoria (`solicitacao.status`, 12 meses) e o feed (90 dias) têm a mudança, com prazo.
2. Entram em AGUARDANDO_CLIENTE: `AguardarClienteAsync` e "Enviar e aguardar" (`Acordu.Application/Solicitacoes/ComandosSolicitacao.cs:192` e `:296-303`), só de ABERTA ou EM_ANDAMENTO (`Solicitacao.cs:245`). Em AGUARDANDO_CLIENTE a tela oferece só a mensagem comum (`apps/web/src/features/solicitacoes/Conversa.tsx:190`), que mantém o status: é o caso do F23-07.
3. A resposta do cliente retoma por `PrimeiraRespostaERetomada.cs:44-45`, em todos os canais e também pela de um colega.
4. O e-mail só com anexos recusados não vira mensagem (`EntradaEmail/ComandosEntradaEmail.cs:226-231`): a espera continua.
5. `CalendarioUtil.JanelaDe(data)` responde se o dia é útil (`Acordu.Domain/Entities/CalendarioUtil.cs:100`). `CalculadoraSla` soma minutos úteis, não dias; não achei contagem de dias úteis pronta.
6. Existem os instantes `Tenant.GravavelDesde` (`Tenant.cs:101`) e `EnvioLiberadoEm` (`:54`). Não existe instante de reativação de contato; o F23-35 não precisa dele.

## Rotina

7. `acordu-tick` roda a cada 15 min, 7h00 a 19h45, **segunda a sábado**, horário de São Paulo; `acordu-diario`, às 6h40 (deploy-ci §5). Empresa em outro fuso, com expediente noturno ou só aos domingos pode não ter execução com o expediente aberto no dia: F23-05 fixa o resultado.
8. `ExecutorPorTenant` pula só leitura e isola a falha por empresa (`Acordu.Infrastructure/Agendamento/ExecutorPorTenant.cs:39-62`), mas **não** pula a demonstração, que é ATIVA (`Tenant.cs:191`), nem os clientes de exemplo; `CandidatasAAlertaDeSlaAsync` filtra estes à mão (`Persistence/Consultas/ConsultasSolicitacao.cs:210-217`).
9. Precedente de não repetir: `AlertasSla` marca antes de enviar e desmarca na falha (`Notificacoes/AlertasSla.cs:74-85`), com `marcadores_aviso`. Se o processo cair entre marcar e enviar, o aviso não sai.
10. A falha de um passo do tick entra na lista de `avisos.FalhasAsync` (`Acordu.Api/Jobs/JobsEndpoints.cs`), uma a uma: passo novo precisa entrar ali (F23-22).
11. Não achei limite de envio do Resend documentado no repositório. Vale conferir o do plano em uso: ligar numa empresa com muitas esperas faz todas vencerem no mesmo dia (F23-20, F23-21).

## Avisos ao contato

12. `AvisosAoContato.AvisarAsync` (`Acordu.Application/Notificacoes/AvisosAoContato.cs:236-272`) já confere cliente e contato ativos, exemplo e envio liberado, e monta link, conversa e fio. É acionado por eventos da outbox e lê o contato **na hora do envio** (`:244-248`): aviso na fila na hora da troca sai para o novo.
13. **Cada aviso a contato sem conta revoga o link anterior e emite outro** (`:298-323`), o que derruba a sessão aberta por ele (`PortalAtual.cs:58-63`). Um lembrete automático pode cair enquanto o contato escreve a resposta; hoje isso só acontece por ação da equipe.
14. O texto de resolvida diz "Sem resposta em N dias" (`:201`); na troca em RESOLVIDA o prazo já está correndo (F23-91). O fechamento conta dias corridos de `ResolvidaEm` (`FechamentoAutomatico.cs:45`).
15. Na origem EMAIL, o assunto e o `In-Reply-To` são os do e-mail do antigo (`CanalEmail.cs:52-59`). O novo não tem aquela mensagem na caixa.
16. `PodeAvisarAsync` fora da outbox usa o estado atual da empresa (`Common/EnvioATerceiros.cs:64-83`) e registra o bloqueio a cada chamada.
17. **Não existe opção de o contato desligar avisos.** `RF-NOT-04` e `CategoriaAviso` são só da equipe. O e-mail do contato é obrigatório: "sem e-mail" só ocorre no anonimizado (`Contato.cs:29-30`). `ContatoRequest` (`Clientes/ClienteDtos.cs:94`) é o formulário inteiro: campo novo ausente, vindo da tela velha, não pode mudar o valor.
18. O mesmo vale para `ConfiguracaoPortalRequest` (`Configuracoes/ConfiguracaoDtos.cs:28`) e os outros `PUT` de configuração (F23-52). A mudança da configuração do portal não é auditada hoje (`ComandosConfiguracao.AtualizarPortalAsync`); a do recebimento por e-mail é. `RestaurarDemonstracao` (`Tenant.cs:203`) volta cada configuração ao padrão, campo a campo.
30. **Preferências de aviso:** salvar regrava a lista inteira com as categorias que aquela versão conhece (`Acordu.Infrastructure/Persistence/Notificacoes/RegistroNotificacoes.cs`, `PreferenciasNotificacao.SalvarAsync`), e a ausente no corpo volta ao padrão (`Notificacoes/ComandosNotificacoes.cs`, `SalvarPreferenciasAsync`). Uma versão ou tela que não conhece a categoria apagaria a escolha (F23-125); só pular o desconhecido na leitura não basta.

## Troca

19. `Solicitacao.ContatoId` só é definido em `Abrir` (`Solicitacao.cs:138`). Precedente mais próximo: `TrocarContrato`, com rota própria, `If-Match` opcional, evento e auditoria, que não permite RESOLVIDA; a troca de contato permite (F23-64). `SolicitacaoContratoAlterado` vai à auditoria mas não ao feed (`Atividades/RegistroDeAtividades.cs:15-24`).
20. O portal decide pelo contato atual: `ContatoDoPortal.Ve` (`Portal/IPortalAtual.cs:27-30`) e `Visiveis` (`ConsultasPortal.cs:189-196`). F23-80 a F23-82 saem dessa regra.
21. A sessão de link **não** olha o contato da solicitação, só se o link vale e se o contato dele está ativo (`PortalAtual.cs:58-71`). Sem revogar, o link do antigo continuaria abrindo (F23-83). `LinksNaoRevogadosAsync(contatoId)` traz os de todas as solicitações dele (`AcessosDoPortal.cs`): só os desta saem (F23-84).
22. O `xmin` da solicitação é conferido só quando ela é gravada. A resposta do contato em EM_ANDAMENTO grava só a interação; em AGUARDANDO_CLIENTE grava também a solicitação e pode dar `409` ao contato se a troca passar no meio (F23-77).
23. O contato fica no agregado `Cliente`: trocar grava a solicitação, e inativar ou anonimizar grava o cliente. Nada hoje serializa os dois (F23-79).
24. Aprovar e reprovar passam por `CarregarAsync` com `Ve` (`Portal/ComandosPortal.cs:160-195`): o antigo sem acesso recebe `404`.
25. Por e-mail, responde qualquer contato ativo do cliente da solicitação (`ComandosEntradaEmail.cs:254-263`): F23-95 e F23-96 já são o comportamento de hoje.
26. O detalhe da equipe devolve o contato só com id e nome (`ConsultasSolicitacao.cs:93`, `:115`), sem dizer se está ativo (F23-61).
27. A prévia do F22 conta pelo contato atual (`ConsultasCliente.cs:127`): F23-103 sai de graça.
28. `FraseAuditoria.Montar` só recebe nomes da equipe (`Auditoria/FraseAuditoria.cs:67`).
29. `JanelaLinkPortal.tsx:72` já trata quem não tem `cliente.ver`; a lista de contatos vem do cliente.

## Documentos que o marco toca

Domínio §4.1, §4.3, §4.10, §4.11 e §7; segurança §3.1, §3.2 ("Só as que ele abriu ou em que é o contato" deixa de valer para a que ele abriu e foi trocada) e §5.3; contrato da API; read side; deploy-ci §5 (passo da rotina); `scripts/gerar-fluxo-bpmn.py`, se o fluxo mostrar a espera.

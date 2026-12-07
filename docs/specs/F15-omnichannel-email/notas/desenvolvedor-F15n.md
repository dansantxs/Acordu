# Notas do desenvolvedor — F15n (etapa 4)

Premissas técnicas do PR dos limites de entrada e do log de todos os resultados (F15-90, F15-91, F15-92, F15-109; design D6, D12 e §3; pergunta 10 do G2; ADR 0016, item 9; ressalva 7 do `plano-2.md`). Sessão com o SDK .NET 10 e Docker: build e a suíte rodaram aqui; o Worker com `pnpm test` e `pnpm typecheck`. Nada do front mudou; nenhuma rota, DTO nem enum do OpenAPI mudou.

## O que conta em cada limite (`LimitesDeEntrada`, Application)

- **Janelas deslizantes**, terminando na recepção (`TimeProvider`): "nesta hora" = a última hora; "no dia" = as últimas 24 horas. Premissa: o dia civil no fuso da empresa deixaria a empresa receber 600 e-mails em poucos minutos em volta da meia-noite e exigiria o calendário dela na entrada; as janelas cabem nos 7 dias do registro (D6).
- **Por empresa (F15-91):** os registros `SOLICITACAO`, `MENSAGEM` e `TRIAGEM` (o que criou algo). **`IGNORADO` não conta** (ressalva 7: "o IGNORADO conta nos 300/dia?"): um laço de respostas automáticas ou de spam não pode tirar da empresa a vaga dos e-mails de verdade, e o descarte já não cria nada. **`RETIDO` não conta** em limite nenhum: senão quem insiste ficaria retido para sempre. Conferido logo depois do automático, do laço e do filtro e antes de tudo o mais (ordem do D12), inclusive antes de procurar a conversa da resposta.
- **Por remetente (F15-90):** os registros `SOLICITACAO` e `TRIAGEM` do mesmo `RemetenteHash` na empresa. Premissa: "solicitações novas" (D12) é o e-mail novo, que abre solicitação ou vai à triagem; contar também a triagem responde ao teto de volume da triagem de remetente não identificado (ressalva 7) sem número novo, e o cenário segue valendo (quem abriu o máximo é retido). Conferido **antes de abrir ou de ir à triagem**, em todos os caminhos: o e-mail novo, a continuação da encerrada (F15-33, é uma solicitação nova) e a triagem da resposta de quem não é contato (F15-39). Sem um endereço só no `From` (hash nulo) não há remetente a contar: vale o limite da empresa.
- **Por solicitação (F15-92):** os registros `MENSAGEM` da `SolicitacaoId`. Conferido **antes de a resposta entrar**, depois de "quem responde" e da resposta vazia: a resposta de quem não é contato vai à triagem (e passa pelo limite do remetente), e a vazia não cria nada (continua `RespostaVazia`, sem retido). A resposta retida não leva a nota do sistema dos recusados nem o `aviso-anexos-recusados` ("nenhum aviso sai").
- O limite é atingido quando a contagem chega ao máximo (o máximo entra; o seguinte é retido).

## Retido (Domain e registro)

- `EmailRecebido.Reter(..., primeiroDaHora)`: resultado `RETIDO` (o enum já existia desde o F15d), com o hash do remetente, sem solicitação, item nem recusados. "Nada gravado" do F15-91 lido como o F15-90 ("não abre solicitação nem vai à triagem"): o registro de entrada é o que o D6 e o D12 mandam gravar (sem conteúdo), base do aviso e da idempotência — a repetição do retido continua `Repetida` (ressalva 7).
- Nada sobe ao storage: o limite é conferido antes de enviar os anexos.

## Aviso no sino

- **"Primeiro retido da hora"** (D12) = nenhum `RETIDO` na empresa desde o início da hora cheia, em UTC (`LimitesDeEntrada.InicioDaHora`); a Application confere (`IContagensDeEntrada.HouveRetidoAsync`) e passa `primeiroDaHora` ao Domain, que emite `EmailsRetidosPeloLimite` (o Domain não lê o relógio). Premissa: "no máximo uma vez por hora" é por hora cheia; dois avisos podem sair com poucos minutos entre si na virada da hora, mas nunca dois na mesma hora. A janela deslizante "nenhum retido na última hora" calaria o aviso para sempre com um retido a cada 59 minutos.
- **Corrida** de dois "primeiros" ao mesmo tempo: os dois emitem o evento, mas a chave do sino (`emails-retidos:{yyyyMMddHH}`) é única por pessoa (`ON CONFLICT DO NOTHING` do `RegistroNotificacoes`), então sai um aviso só. Sem migration para marcar o aviso.
- `AvisoDeEmailsRetidos` (Application.Notificacoes, pós-commit): a quem tem `solicitacao.criar`, **só no sino** (a spec diz "avisado no sino"; e-mail à equipe a cada hora de enxurrada seria outra enxurrada), sem link (não há tela dos retidos; a triagem não os mostra) e sem nada do e-mail (nem remetente, nem assunto, nem qual limite). Categoria `NOVA_SOLICITACAO` (é sobre o que chega à empresa): uma categoria nova mudaria o enum do OpenAPI, os tipos do front e a tela de preferências, por um aviso que nem tem e-mail para desligar. Texto: "E-mails recebidos foram retidos pelo limite de recebimento: não abriram solicitação nem foram à triagem" (sem o fornecedor, ADR 0017).

## Configuração

- `EmailEntrada__NovasPorRemetentePorHora` (10, de 1 a 1.000), `EmailEntrada__PorEmpresaPorDia` (300, de 1 a 100.000) e `EmailEntrada__RespostasPorSolicitacaoPorHora` (30, de 1 a 1.000); os tetos são escolha do PR (só para barrar valor sem sentido). Valor presente e inválido impede a subida, como os outros de `OpcoesEmailEntrada`. Fora do `deploy.yml`, como o `DiasRegistro` e o `DiasTriagem`: os padrões são os do G2.

## Índice

- Migration `IndiceDosLimitesDeEntrada` (só `CreateIndex` em `emails_recebidos (tenant_id, recebido_em)`), gerada aqui com `dotnet ef migrations add`. Cada e-mail aceito faz até três contagens; sob enxurrada, os retidos ficam no registro por 7 dias e as contagens varreriam todos eles sem o índice (o F15e e o F15g deixaram o índice para cá).

## Log (F15-109)

- A API já registrava uma linha por e-mail (`Entrada por e-mail: {Desfecho}.`, EventId 410, desde o F15d). Entram os desfechos `RetidaPeloRemetente`, `RetidaPelaEmpresa` e `RetidaPelaSolicitacao` ("contagem por resultado e motivo", D12). Faltava a linha nos dois `413` que a rota dá antes do `RecebedorDeEmail` (pelo `Content-Length` e o do limite do servidor): agora saem como `GrandeDemais` (`RecebedorDeEmail.RegistrarRecusa`). O `404` sem token continua sem linha: não é e-mail do adaptador.
- O Worker não mudou (já logava só o resultado); o teste novo percorre todos os resultados do repasse (repassada, recusada antes e pela API, `5xx`, `404`, rede fora, sem segredo) e confere também a mensagem dos erros lançados, que o runtime registra.

## Fora do escopo, anotado

- O teto da lista de recusados no registro (`jsonb`), que o registro do F15g e a nota do testador do F15g deixaram "para o F15n se preocupar": não é cenário do F15n. O tamanho total do e-mail (25 MiB) já limita a lista, e o registro vive 7 dias; com os limites, o volume por empresa também fica limitado. Fica para um PR próprio, se o decisor quiser.
- Tela de Configurações e ações da triagem: F15o.

## Documentos

Contrato §18 (ordem, limites, `RETIDO`, aviso, desfechos do log); segurança §9 (limites e log); deploy-ci §7 (as três variáveis); modelo de domínio (diagrama, §4.15 `Reter`, evento `EmailsRetidosPeloLimite`); read side §8d (contagens); ERS RNF-SEG-11 (os valores do G2 no lugar de "a confirmar") e a lista de isolamento; convenções §5; estrutura do repositório; coluna Teste da spec (F15-90, F15-91, F15-92, F15-109). BPMN sem mudança (nenhum passo, papel ou status do fluxo muda: o retido não aparece para ninguém além do sino). OpenAPI e tipos do front sem mudança (a rota de entrada está fora do OpenAPI; nenhum DTO nem enum público mudou).

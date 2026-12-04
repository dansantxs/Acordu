# Notas do desenvolvedor — F15j (etapa 4)

Premissas técnicas do PR da resposta completa por e-mail (F15-33, F15-34, F15-35, F15-36, F15-38, F15-39, F15-46; design D6, D13 e §3; pergunta 7 e 8). Sessão com o SDK .NET 10 e Docker: build e a suíte rodaram aqui. Nada do front mudou; nenhuma rota nem DTO novo (sem OpenAPI).

## Citação (D13)

- **Onde:** `Application.EntradaEmail.CitacaoDaResposta`, função pura, como o `DescarteDeEntrada`. O `ConteudoDaAbertura.TextoDaResposta` passa por ela antes da limpeza e do corte em 10.000.
- **Corte:** na primeira linha, de cima para baixo, que casar com uma regra: a marcadora (`CanalEmail.LinhaMarcadora`, comparada sem espaços, traços da categoria DashPunctuation e maiúsculas, mesmo citada com `>`; F15-46), a atribuição "Em|On … escreveu|wrote:" com ao menos um algarismo (numa linha ou quebrada em duas), o separador "-----Mensagem original-----"/"Original Message" e o bloco "De:/From:" com "Enviado/Enviada em/Sent:" até 4 linhas abaixo. Depois do corte saem do fim as linhas vazias, as citadas com `>` e a linha só de sublinhados/hífens (5+) que o Outlook põe antes do cabeçalho; o "--" da assinatura fica. A atribuição que o programa põe acima da marcadora sai por ser a primeira regra a casar.
- **Exigir o algarismo** na atribuição evita cortar texto do contato como "Em resposta ao que o técnico escreveu:". **Limitação aceita:** resposta intercalada (texto do contato entre trechos citados) perde o que vem depois da primeira citação.
- **HTML sem parte em texto:** o `LeitorMime` passa `MensagemDeEntrada.TextoSemCitacaoHtml`, o HTML sem `blockquote`, sem os blocos de classe `gmail_quote*` e sem o `#divRplyFwdMsg` (MimeKit `HtmlToHtml` com callback), convertido em texto. Só a resposta usa esse texto (e ainda passa pelas regras acima); a abertura e a triagem de e-mail novo continuam com o texto inteiro.

## Ordem da resposta (`ComandosEntradaEmail.ResponderAsync`)

Quem responde → vazia → encerrada → entra.

- **Quem responde** (`IdentificacaoDoRemetente.DaSolicitacao`): exatamente um contato ativo, de cliente ativo, **do cliente da solicitação** (o colega entra, F15-38). Com autenticidade `pass`, é ele; sem ela, triagem `REMETENTE_NAO_CONFIRMADO`. Qualquer outro caso (outro cliente, desconhecido, contato ou cliente inativo — ressalva 6 do `plano-2.md` —, `From` com vários endereços ou inválido) → triagem `NAO_CONTATO_DA_SOLICITACAO`.
- **Triagem da resposta:** vai mesmo se a resposta for vazia (quem não é contato não pode decidir que nada aconteceu); o item guarda o texto **sem a citação** e a `SolicitacaoRespondidaId` (coluna nova `solicitacao_respondida_id`, sem FK, como os outros ids do registro). O domínio a exige com `NAO_CONTATO_DA_SOLICITACAO`, aceita com `REMETENTE_NAO_CONFIRMADO` (o motivo também vale para e-mail novo) e a recusa nos outros motivos.
- **Vazia** (F15-36): sem texto novo, sem anexo válido e sem recusado → registro `IGNORADO`, desfecho `RespostaVazia` (o `Registrada` do F15i deixou de existir: era o estado provisório).
- **Encerrada** (F15-33): FECHADA ou CANCELADA → nada entra nela; abre-se outra pelo núcleo da abertura (`AberturaPeloContato`), de quem respondeu, com a descrição "Em continuação à solicitação #N" + o texto novo (cortada no limite da descrição). Título: na rodada 1, "Continuação: <título da anterior>" (abaixo). A conversa da nova segue o fio da resposta. Os recusados vão à nota e ao aviso de recebida da nova (como o F15g); registro `SOLICITACAO`, desfecho `Aberta`.
- **Entra:** sobem os válidos; a mensagem só é registrada se houver texto ou anexo válido; com recusados, a nota do sistema (`AnexosDaEntrada.TextoDaNota`). Registro `MENSAGEM` pelo `EmailRecebido.RegistrarResposta`, que guarda os recusados e emite `AnexosDoEmailRecusados`. Só recusados: nota e aviso, sem mensagem do contato.

## Aviso dos anexos recusados (F15-34)

- `AvisosAoContato` trata `AnexosDoEmailRecusados`: o `aviso-anexos-recusados` vai **a quem respondeu** (o contato do evento, que pode ser o colega), não ao contato da solicitação. Premissa: o termo "Aviso" da spec só enumera os quatro avisos do RF-NOT-01 (ressalva 5 do `plano-2.md`); este é o aviso ao remetente previsto no D13/F15-34.
- Respeita o `EnvioATerceiros.PodeAvisarAsync` (empresa não liberada, só leitura ou demonstração: nada sai; F15-41) e o contato ativo. Sai **sem link** do portal: o colega pode ter visibilidade PROPRIAS e não ver a solicitação; nenhum `AcessoPortal` é emitido.
- Os recusados são lidos do registro pelo Id do evento (`IEmailsRecebidos.RecusadosAsync`), sem migration no `EmailRecebido` (a coluna dos recusados é do F15g).

## Migration

- `20261204171402_SolicitacaoRespondidaNaTriagem`: só `AddColumn` nulável em `itens_triagem_email`. Gerada aqui com `dotnet ef migrations add`.

## Testes anteriores que mudaram

Os que fixavam o estado provisório "até o F15j" (resposta só no registro, `Registrada`):

- Application (`ComandosEntradaEmailTests`): removidos `ReceberAsync_RespostaQueOF15jTrata_SoRegistraSemMensagem` (desenvolvedor F15i), `ReceberAsync_RespostaComValidosERecusados_SoOsValidosEntramSemNotaNemRecusadosNoRegistro` e `ReceberAsync_RespostaComVariosEnderecosNoFrom_SoRegistra` (testador F15i); substituídos pelos do comportamento novo (o `From` múltiplo agora vai à triagem, coberto no teste da triagem da resposta).
- Api (`RespostaPorEmailTests`): removido `Responder_QuemOuOQueOF15jTrata_SoNoRegistroSemMensagemNemTriagem` (testador F15i), substituído pelos cenários F15-33, F15-36, F15-38 e F15-39.
- `IdentificacaoDoRemetenteTests.DaSolicitacao_*` reescritos para a regra nova (colega, não confirmado, não contato).
- `ItemTriagemEmailTests`: a teoria dos motivos sem cliente passou a passar a solicitação respondida quando o motivo a exige.
- A coluna Teste do F15-30 na spec deixou de citar os removidos; o texto dos cenários não mudou.

## Documentos

Contrato §12a e §18; modelo de domínio (diagrama, §4.3, §4.15, §7); segurança §9; ERS (exceção do RNF-SEG-02: decidida no G2, entregue no F15j); `estado.md`; coluna Teste da spec. Read side, OpenAPI, convenções e BPMN sem mudança (`gerar-fluxo-bpmn.py --conferir` sem diferença).

## Rodada 1 (04/12, revisão do PR #259: "aceito suas recomendações, ajuste o 2 e o 3")

- **Título da continuação (F15-33):** `ConteudoDaAbertura.TituloEmContinuacao(tituloAnterior)` = "Continuação: " + o título atual da anterior (o da solicitação, não o assunto original da conversa: se a equipe o editou, vale o editado), cortado em `LimitesTexto.Titulo` (200) pelo mesmo `Cortar` (sem partir emoji, sem espaço no fim). O título da anterior já é uma linha só e aparado (invariante do domínio), então não passa pela limpeza do assunto. O `AbrirAsync` passou a receber o título pronto: o e-mail novo segue com `Titulo(assunto)` (F15-11), a continuação com o novo. A descrição não mudou.
- **Aviso dos recusados (F15-34):** o texto passa a "Recebemos o seu e-mail na solicitação #N." (sem " — título"); o assunto já era só com o número. Segue a quem respondeu, sem link, com `PodeAvisarAsync`.
- **Assunto no fio:** na solicitação de origem EMAIL o assunto do aviso continua o do fio (`Re: <assunto original> (#N)`, D4), como em todos os avisos dela. Premissa: o assunto original não é o título (pode diferir após edição) e quem respondeu já o tem, pois respondeu a esse fio; mudar isso tiraria o aviso do fio. Fica para o decisor se quiser outra coisa.
- **Testes:** `ConteudoDaAberturaTests.TituloEmContinuacao_TituloCurto_*` e `_TituloAnteriorLongo_CortadoEm200`; `ComandosEntradaEmailTests.ReceberAsync_RespostaAEncerradaComTituloLongo_TituloDaNovaCortadoEm200` (novo) e o título conferido em `ReceberAsync_RespostaASolicitacaoEncerrada_*` (com o assunto da resposta trocado por "Re: Recebemos sua solicitação #7", para o teste distinguir do F15-11); `AvisosAoContatoConversaTests.AnexosRecusados_RespostaDoColega_AvisoAEleSoComONumeroEAListaSemLink` (renomeado; cobre o `AnexosRecusados_*` da spec); funcionais `RespostaPorEmailTests.Responder_SolicitacaoEncerrada_*` (título) e `Responder_ComAnexoRecusado_*` (só o número, sem o título). Coluna Teste do F15-33 passou a citar os testes novos; texto dos cenários intacto.
- **Documentos:** contrato §12a e §18, modelo de domínio (§4.3 e eventos), segurança §9, `estado.md`. Design não mexido (registro é do orquestrador).

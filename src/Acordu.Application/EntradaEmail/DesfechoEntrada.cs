namespace Acordu.Application.EntradaEmail;

/// <summary>
/// Como terminou um e-mail que chegou à rota de entrada (design do F15, D12; ADR 0016, item 2). Vai ao log só como
/// contagem (convenções §5); a rota responde <c>202</c> para todos, sem dizer qual, menos <see cref="GrandeDemais"/>
/// (<c>413</c>).
/// </summary>
public enum DesfechoEntrada
{
    /// <summary>O destino não é de empresa nenhuma (F15-22). Nada gravado.</summary>
    Desconhecida = 1,

    /// <summary>A empresa está só leitura (F15-19). Nada gravado.</summary>
    SomenteLeitura = 2,

    /// <summary>A empresa está com o recebimento desligado (F15-05). Nada gravado.</summary>
    Desligada = 3,

    /// <summary>Acima do tamanho máximo (F15-89): <c>413</c>, nada gravado.</summary>
    GrandeDemais = 4,

    /// <summary>O corpo não é um e-mail legível. Nada gravado; <c>202</c>, para o servidor de origem não repetir.</summary>
    Malformada = 5,

    /// <summary>A mesma entrega já foi registrada na empresa (idempotência, D6). Nada gravado.</summary>
    Repetida = 6,

    /// <summary>
    /// Resposta ao endereço da conversa só com a citação, sem texto novo nem anexo (F15-36; D13): registrada como
    /// <c>IGNORADO</c>, nenhuma mensagem criada.
    /// </summary>
    RespostaVazia = 7,

    /// <summary>E-mail automático (F15-85, F15-86; D12): registrado como <c>IGNORADO</c>, nada criado nem respondido.</summary>
    Automatica = 8,

    /// <summary>Remetente do próprio Acordu (laço, F15-88; D12): registrado como <c>IGNORADO</c>, nada respondido.</summary>
    Laco = 9,

    /// <summary>Spam ou vírus pelo filtro do provedor (F15-87; D11): registrado como <c>IGNORADO</c>, sem triagem.</summary>
    Filtrada = 10,

    /// <summary>
    /// Remetente conhecido: abriu uma solicitação de origem EMAIL (F15-10; registro <c>SOLICITACAO</c>), inclusive a que
    /// continua uma FECHADA ou CANCELADA respondida (F15-33).
    /// </summary>
    Aberta = 11,

    /// <summary>
    /// Remetente não identificado, ou resposta à conversa de quem não é contato do cliente dela (F15-39): foi à triagem da
    /// empresa (F15-70; registro <c>TRIAGEM</c>), nada respondido.
    /// </summary>
    Triagem = 12,

    /// <summary>
    /// Resposta de um contato do cliente ao endereço da conversa: entrou como mensagem EXTERNA dele, no canal E-mail
    /// (F15-30, F15-38), e os anexos recusados numa nota do sistema (F15-34; registro <c>MENSAGEM</c>).
    /// </summary>
    Respondida = 13,

    /// <summary>
    /// O remetente já mandou, na última hora, o máximo de e-mails novos à empresa (F15-90; D12): registrado como
    /// <c>RETIDO</c>, nada criado nem respondido.
    /// </summary>
    RetidaPeloRemetente = 14,

    /// <summary>
    /// A empresa já recebeu, nas últimas 24 horas, o máximo de e-mails (F15-91; D12): registrado como <c>RETIDO</c>, nada
    /// criado nem respondido.
    /// </summary>
    RetidaPelaEmpresa = 15,

    /// <summary>
    /// A solicitação já recebeu, na última hora, o máximo de respostas por e-mail (F15-92; D12): registrado como
    /// <c>RETIDO</c>, a resposta não entra e nenhum aviso sai.
    /// </summary>
    RetidaPelaSolicitacao = 16,
}

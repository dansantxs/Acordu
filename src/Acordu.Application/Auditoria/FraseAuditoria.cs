using System.Globalization;
using System.Text.Json;

namespace Acordu.Application.Auditoria;

/// <summary>
/// O que aconteceu num registro da trilha, numa frase sem o autor ("trocou o papel de Ana de Membro para Leitor"; decisão 6
/// do F5). Nasce aqui e vai no <c>frase</c> do <see cref="RegistroAuditoriaDto"/>: a tela e o CSV a usam, o SPA não monta
/// frase (F19, design D5; convenções §3, "Frase da trilha"). Pura: os nomes de quem é citado vêm de quem chama, só das
/// pessoas que estão na equipe; quem saiu vira "uma pessoa que já saiu da equipe" (na remoção, "removeu da equipe uma pessoa
/// que já saiu", para não repetir "da equipe"; issue #302). Ação sem frase cai no próprio código. Ação
/// auditada nova ganha o caso aqui e na fixture <c>tests/fixtures/frases-auditoria.json</c> no mesmo PR.
/// </summary>
public static class FraseAuditoria
{
    private const string QuemSaiu = "uma pessoa que já saiu da equipe";

    private static readonly Dictionary<string, string> Status = new(StringComparer.Ordinal)
    {
        ["ABERTA"] = "Aberta",
        ["EM_ANDAMENTO"] = "Em andamento",
        ["AGUARDANDO_CLIENTE"] = "Aguardando cliente",
        ["AGUARDANDO_TERCEIRO"] = "Aguardando terceiro",
        ["RESOLVIDA"] = "Resolvida",
        ["FECHADA"] = "Fechada",
        ["CANCELADA"] = "Cancelada",
    };

    private static readonly Dictionary<string, string> TiposContrato = new(StringComparer.Ordinal)
    {
        ["MENSAL_FIXO"] = "Mensal fixo",
        ["BANCO_HORAS"] = "Banco de horas",
        ["AVULSO"] = "Avulso",
    };

    private static readonly Dictionary<string, string> MotivosTriagem = new(StringComparer.Ordinal)
    {
        ["DESCONHECIDO"] = "Remetente desconhecido",
        ["CONTATO_INATIVO"] = "Contato ou cliente inativo",
        ["MAIS_DE_UM_CLIENTE"] = "Contato em mais de um cliente",
        ["REMETENTE_NAO_CONFIRMADO"] = "Remetente não confirmado",
        ["NAO_CONTATO_DA_SOLICITACAO"] = "Resposta de quem não é contato",
    };

    /// <summary>
    /// Pessoas que a frase do registro cita pelo nome (o alvo das ações da equipe, o novo responsável da solicitação), para
    /// quem chama buscar os nomes de uma vez para a página inteira.
    /// </summary>
    public static IEnumerable<Guid> PessoasCitadas(string acao, Guid? alvoId, JsonElement? dados)
    {
        ArgumentNullException.ThrowIfNull(acao);
        switch (acao)
        {
            case AcoesAuditoria.EquipePapelTroca or AcoesAuditoria.EquipeCapacidade or AcoesAuditoria.EquipeRemocao:
                if (alvoId is { } alvo)
                    yield return alvo;
                break;
            case AcoesAuditoria.SolicitacaoResponsavel:
                if (Campo(dados, "para") is { ValueKind: JsonValueKind.String } para && Guid.TryParse(para.GetString(), out var id))
                    yield return id;
                break;
        }
    }

    /// <summary>A frase do registro. <paramref name="nomes"/>: nome de cada pessoa que está na equipe, pelo Id.</summary>
    public static string Montar(string acao, Guid? alvoId, JsonElement? dados, IReadOnlyDictionary<Guid, string> nomes)
    {
        ArgumentNullException.ThrowIfNull(acao);
        ArgumentNullException.ThrowIfNull(nomes);
        var nomeDoAlvo = alvoId is { } a && nomes.TryGetValue(a, out var nome) ? nome : null;
        var alvo = nomeDoAlvo ?? (alvoId is null ? "ninguém" : QuemSaiu);
        string Pessoa(JsonElement? id) => id is { ValueKind: JsonValueKind.String } texto
            ? Guid.TryParse(texto.GetString(), out var g) && nomes.TryGetValue(g, out var n) ? n : QuemSaiu
            : "ninguém";
        JsonElement? C(string nome) => Campo(dados, nome);

        switch (acao)
        {
            case AcoesAuditoria.LoginSucesso:
                return "entrou no Acordu";
            case AcoesAuditoria.LinkPortalTroca:
                return "abriu o portal por um link de solicitação";
            case AcoesAuditoria.ContaSessaoEncerramento:
                return "encerrou uma sessão aberta da própria conta";
            case AcoesAuditoria.ContaSenhaTroca:
                return "trocou a senha da própria conta";
            case AcoesAuditoria.ContaEmailPedido:
                return "pediu a troca do e-mail da própria conta";
            case AcoesAuditoria.ContaEmailConfirmacao:
                return "confirmou a troca do e-mail da própria conta pelo link enviado ao endereço novo";
            case AcoesAuditoria.ContaEmailCancelamento:
                return Texto(C("origem")) == "nao-fui-eu"
                    ? "cancelou a troca do e-mail da própria conta pelo aviso enviado ao e-mail atual"
                    : "cancelou a troca do e-mail da própria conta";
            case AcoesAuditoria.ContaSegundoFatorAtivacao:
                return "ligou o segundo fator da própria conta";
            case AcoesAuditoria.ContaSegundoFatorDesativacao:
                return "desligou o segundo fator da própria conta";
            case AcoesAuditoria.ContaSegundoFatorCodigos:
                return "gerou códigos de recuperação novos para a própria conta";
            case AcoesAuditoria.ContaSegundoFatorRecuperacao:
                var restantes = Numero(C("restantes"));
                return restantes switch
                {
                    0 => "usou o último código de recuperação da própria conta",
                    1 => "usou um código de recuperação da própria conta (resta um)",
                    _ => $"usou um código de recuperação da própria conta (restam {NumeroComoTexto(restantes)})",
                };
            case AcoesAuditoria.ContaSessaoEncerramentoOutras:
                var quantas = Numero(C("quantas"));
                return quantas switch
                {
                    0 => "encerrou as outras sessões da própria conta (não havia nenhuma aberta)",
                    1 => "encerrou a outra sessão aberta da própria conta",
                    _ => $"encerrou as outras {NumeroComoTexto(quantas)} sessões abertas da própria conta",
                };
            case AcoesAuditoria.EquipeConvite:
                return $"convidou {Texto(C("email"))} como {Texto(C("papel"))}";
            case AcoesAuditoria.EquipeConviteRevogacao:
                return $"cancelou o convite de {Texto(C("email"))}";
            case AcoesAuditoria.EquipePapelTroca:
                var de = Texto(C("de"));
                return $"trocou o papel de {alvo} de {(de.Length > 0 ? de : "—")} para {Texto(C("para"))}";
            case AcoesAuditoria.EquipeCapacidade:
                return $"mudou a capacidade de {alvo} de {Duracao(Numero(C("de")))} para {Duracao(Numero(C("para")))} por semana";
            case AcoesAuditoria.EquipeRemocao:
                var era = Verdadeiro(C("papel")) ? $" (era {Texto(C("papel"))})" : string.Empty;
                return nomeDoAlvo is null && alvoId is not null
                    ? $"removeu da equipe uma pessoa que já saiu{era}"
                    : $"removeu {alvo} da equipe{era}";
            case AcoesAuditoria.AgendaLinkEmissao:
                return $"criou o link da agenda{(Verdadeiro(C("discreta")) ? " em modo discreto" : string.Empty)}";
            case AcoesAuditoria.AgendaLinkRevogacao:
                return "revogou o link da agenda";
            case AcoesAuditoria.PortalAcessoConcessao:
                return $"convidou um contato para o portal ({Escopo(C("escopo"))})";
            case AcoesAuditoria.PortalAcessoEscopo:
                return $"mudou o acesso de um contato para {Escopo(C("escopo"))}";
            case AcoesAuditoria.PortalAcessoRevogacao:
                return "revogou o acesso de um contato ao portal";
            case AcoesAuditoria.PortalLinkEmissao:
                return $"enviou um link da solicitação válido por {NumeroComoTexto(Numero(C("validadeDias")))} dias";
            case AcoesAuditoria.PortalLinkRevogacao:
                return "revogou um link da solicitação";
            case AcoesAuditoria.ClienteImportacao:
                return Importacao(Texto(C("tipo")), Numero(C("gravadas")), Numero(C("puladas")), Numero(C("recusadas")));
            case AcoesAuditoria.ContatoAnonimizacao:
                return "anonimizou um contato";
            case AcoesAuditoria.ContratoCriacao:
                return $"criou um contrato {Rotulo(TiposContrato, C("tipo"))?.ToLowerInvariant()}".Trim();
            case AcoesAuditoria.ContratoEdicao:
                return "editou os termos do contrato";
            case AcoesAuditoria.ContratoSuspensao:
                return "suspendeu o contrato";
            case AcoesAuditoria.ContratoReativacao:
                return "reativou o contrato";
            case AcoesAuditoria.ContratoEncerramento:
                return $"encerrou o contrato{(Verdadeiro(C("fim")) ? $" em {Invertida(Texto(C("fim")))}" : string.Empty)}";
            case AcoesAuditoria.ContratoAjusteSaldo:
                var minutos = Numero(C("quantidadeMinutos"));
                return $"{(minutos < 0 ? "descontou" : "adicionou")} {Duracao(Math.Abs(minutos))} no saldo: \"{Texto(C("motivo"))}\"";
            case AcoesAuditoria.ContratoFechamentoPeriodo:
                return $"fechou o mês {Invertida(Texto(C("periodo")))}";
            case AcoesAuditoria.ApontamentoEdicao:
                return "editou um apontamento";
            case AcoesAuditoria.ApontamentoExclusao:
                var antes = C("antes");
                return $"excluiu um apontamento de {Duracao(Numero(Campo(antes, "duracaoMinutos")))} em {Invertida(Texto(Campo(antes, "data")))}";
            case AcoesAuditoria.SolicitacaoStatus:
                return $"mudou a solicitação de {StatusEmTexto(C("de"))} para {StatusEmTexto(C("para"))}";
            case AcoesAuditoria.SolicitacaoResponsavel:
                return Verdadeiro(C("para")) ? $"passou a solicitação para {Pessoa(C("para"))}" : "tirou o responsável da solicitação";
            case AcoesAuditoria.SolicitacaoContrato:
                return Verdadeiro(C("para")) ? "trocou o contrato da solicitação" : "tirou a solicitação do contrato";
            case AcoesAuditoria.SolicitacaoContato:
                return "trocou o contato da solicitação";
            case AcoesAuditoria.EntregaMarcacao:
                return "marcou um arquivo da conversa como entrega formal";
            case AcoesAuditoria.EntregaDesmarcacao:
                return "desmarcou a entrega formal de um arquivo da conversa";
            case AcoesAuditoria.TriagemConversao:
                return Verdadeiro(C("contatoCadastrado"))
                    ? "converteu um e-mail da triagem em solicitação, cadastrando o remetente como contato"
                    : "converteu um e-mail da triagem em solicitação";
            case AcoesAuditoria.TriagemJuncao:
                return "juntou um e-mail da triagem a uma solicitação";
            case AcoesAuditoria.TriagemDescarte:
                return Rotulo(MotivosTriagem, C("motivo")) is { } motivo
                    ? $"descartou um e-mail da triagem ({motivo.ToLowerInvariant()})"
                    : "descartou um e-mail da triagem";
            case AcoesAuditoria.ExemplosCarga:
                return $"carregou os dados de exemplo ({NumeroComoTexto(Numero(C("clientes")))} clientes)";
            case AcoesAuditoria.ExemplosRemocao:
                return $"apagou os dados de exemplo ({NumeroComoTexto(Numero(C("clientes")))} clientes)";
            case AcoesAuditoria.ConfiguracaoRecebimentoEmail:
                return Verdadeiro(Campo(C("depois"), "recebimentoEmail"))
                    ? "ligou o recebimento por e-mail"
                    : "desligou o recebimento por e-mail";
            default:
                return acao;
        }
    }

    /// <summary>"importou 40 clientes (1 linha pulada e 2 recusadas)"; sem puladas nem recusadas, só a primeira parte.</summary>
    private static string Importacao(string tipo, double gravadas, double puladas, double recusadas)
    {
        var item = tipo == "CONTATOS" ? "contato" : "cliente";
        var resto = new List<string>();
        if (puladas > 0)
            resto.Add(Quantos(puladas, "linha pulada", "linhas puladas"));
        if (recusadas > 0)
            resto.Add(resto.Count > 0 ? Quantos(recusadas, "recusada", "recusadas") : Quantos(recusadas, "linha recusada", "linhas recusadas"));
        return $"importou {Quantos(gravadas, item, item + "s")}{(resto.Count > 0 ? $" ({string.Join(" e ", resto)})" : string.Empty)}";
    }

    private static string Quantos(double quantos, string um, string varios) => $"{NumeroComoTexto(quantos)} {(quantos == 1 ? um : varios)}";

    /// <summary>O campo de um objeto JSON; nulo se não for objeto ou não tiver o campo (o <c>undefined</c> do JS).</summary>
    private static JsonElement? Campo(JsonElement? objeto, string nome) =>
        objeto is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(nome, out var valor) ? valor : null;

    private static string Texto(JsonElement? valor) =>
        valor is { ValueKind: JsonValueKind.String } texto ? texto.GetString() ?? string.Empty : string.Empty;

    /// <summary>Número do campo: ausente ou nulo é zero; texto com número vale o número; o resto, zero.</summary>
    private static double Numero(JsonElement? valor) => valor switch
    {
        { ValueKind: JsonValueKind.Number } n => n.GetDouble(),
        { ValueKind: JsonValueKind.String } s when double.TryParse(
            s.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lido) => lido,
        { ValueKind: JsonValueKind.True } => 1,
        _ => 0,
    };

    /// <summary>Verdade como no JS: texto não vazio, número diferente de zero, <c>true</c>, objeto ou lista.</summary>
    private static bool Verdadeiro(JsonElement? valor) => valor switch
    {
        null => false,
        { ValueKind: JsonValueKind.String } s => (s.GetString() ?? string.Empty).Length > 0,
        { ValueKind: JsonValueKind.Number } n => n.GetDouble() != 0,
        { ValueKind: JsonValueKind.True or JsonValueKind.Object or JsonValueKind.Array } => true,
        _ => false,
    };

    private static string? Rotulo(Dictionary<string, string> rotulos, JsonElement? valor) =>
        valor is { ValueKind: JsonValueKind.String } s && rotulos.TryGetValue(s.GetString()!, out var rotulo) ? rotulo : null;

    private static string StatusEmTexto(JsonElement? valor) =>
        (Rotulo(Status, valor) ?? Texto(valor)).ToLowerInvariant();

    private static string Escopo(JsonElement? valor) => Texto(valor) switch
    {
        "PROPRIAS" => "só as próprias",
        "TODAS_DO_CLIENTE" => "todas do cliente",
        _ => string.Empty,
    };

    /// <summary>"2026-12-31" → "31/12/2026"; "2026-11" → "11/2026".</summary>
    private static string Invertida(string data) => string.Join('/', data.Split('-').Reverse());

    private static string NumeroComoTexto(double numero) =>
        numero == Math.Floor(numero) && Math.Abs(numero) < 1e15
            ? ((long)numero).ToString(CultureInfo.InvariantCulture)
            : numero.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Minutos inteiros → "1h30", "45min", "2h", "0min", como o <c>formatarDuracao</c> do SPA (convenções §4).</summary>
    private static string Duracao(double minutos)
    {
        if (minutos != Math.Floor(minutos) || double.IsInfinity(minutos))
            return NumeroComoTexto(minutos) + "min";
        var inteiro = (long)minutos;
        var sinal = inteiro < 0 ? "−" : string.Empty;
        var total = Math.Abs(inteiro);
        var horas = total / 60;
        var resto = total % 60;
        if (horas == 0)
            return string.Create(CultureInfo.InvariantCulture, $"{sinal}{resto}min");
        return resto == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{sinal}{horas}h")
            : string.Create(CultureInfo.InvariantCulture, $"{sinal}{horas}h{resto:00}");
    }
}

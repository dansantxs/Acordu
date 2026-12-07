using Acordu.Domain.Enums;

namespace Acordu.Application.EntradaEmail;

/// <summary>
/// Os limites de entrada por e-mail (design do F15, D12; pergunta 10 do G2; ADR 0016, item 9), contados pelo registro de
/// entrada (<see cref="Domain.Entities.EmailRecebido"/>, D6), sem tabela nova, em janelas que terminam agora:
/// <list type="bullet">
/// <item><b>por empresa</b> (F15-91): os e-mails que a empresa recebeu nas últimas 24 horas e que criaram algo
/// (<see cref="ContamNaEmpresa"/>); conferido logo depois dos descartes (automático, laço, filtro) e antes de tudo o mais;</item>
/// <item><b>por remetente</b> (F15-90): os e-mails novos (que abriram solicitação ou foram à triagem,
/// <see cref="ContamNoRemetente"/>) do mesmo remetente (pelo hash) na empresa, na última hora; conferido antes de abrir ou
/// de ir à triagem, inclusive a continuação da encerrada (F15-33) e a triagem da resposta (F15-39);</item>
/// <item><b>por solicitação</b> (F15-92): as respostas por e-mail que entraram na conversa da solicitação na última hora
/// (<see cref="ResultadoEntradaEmail.Mensagem"/>); conferido antes de a resposta entrar.</item>
/// </list>
/// O excedente vira <see cref="ResultadoEntradaEmail.Retido"/>: nada é criado nem respondido, e o retido não conta em
/// limite nenhum (senão o remetente que insiste ficaria preso para sempre). Os descartes
/// (<see cref="ResultadoEntradaEmail.Ignorado"/>) também não contam: não criam nada, e um laço de respostas automáticas
/// não pode tirar da empresa a vaga dos e-mails de verdade. O aviso no sino sai no primeiro retido da hora cheia (UTC) na
/// empresa (<see cref="InicioDaHora"/>).
/// </summary>
public static class LimitesDeEntrada
{
    /// <summary>A janela dos limites por remetente e por solicitação.</summary>
    public static readonly TimeSpan Hora = TimeSpan.FromHours(1);

    /// <summary>A janela do limite por empresa.</summary>
    public static readonly TimeSpan Dia = TimeSpan.FromDays(1);

    /// <summary>Os resultados que contam no limite por empresa: o que o e-mail criou.</summary>
    public static readonly IReadOnlyList<ResultadoEntradaEmail> ContamNaEmpresa =
        [ResultadoEntradaEmail.Solicitacao, ResultadoEntradaEmail.Mensagem, ResultadoEntradaEmail.Triagem];

    /// <summary>Os resultados que contam no limite por remetente: o e-mail novo, que abriu solicitação ou foi à triagem.</summary>
    public static readonly IReadOnlyList<ResultadoEntradaEmail> ContamNoRemetente =
        [ResultadoEntradaEmail.Solicitacao, ResultadoEntradaEmail.Triagem];

    /// <summary>A contagem chegou ao máximo: o próximo é retido.</summary>
    public static bool Atingido(int contagem, int maximo) => contagem >= maximo;

    /// <summary>O início da hora cheia (UTC) de <paramref name="agora"/>: a hora do aviso no sino.</summary>
    public static DateTimeOffset InicioDaHora(DateTimeOffset agora)
    {
        var utc = agora.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
    }
}

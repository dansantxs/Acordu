using System.Globalization;
using System.Text.RegularExpressions;
using Acordu.Domain.Entities;

namespace Acordu.Application.EntradaEmail;

/// <summary>
/// Configuração da entrada por e-mail (design do F15, D2 e §1.2): <c>EmailEntrada__Dominio</c>, o domínio dos endereços de
/// entrada (em produção <c>entrada.acordu.app.br</c>, variável <c>EMAIL_ENTRADA_DOMINIO</c> do <c>deploy.yml</c>). Sem ele
/// (desenvolvimento sem entrada de e-mail), nenhuma empresa tem endereço e ligar o recebimento é recusado (F15-94); e
/// <c>EmailEntrada__TamanhoMaximoBytes</c>, o tamanho máximo do e-mail recebido (padrão 25 MiB, o teto do provedor; D12,
/// F15-89); <c>EmailEntrada__DiasRegistro</c>, a retenção do registro de entrada (padrão 7 dias; D6, F15-108); e
/// <c>EmailEntrada__DiasTriagem</c>, a retenção do item não tratado da triagem (padrão 30 dias; D10, F15-77). Valor
/// presente e inválido impede a subida. Os limites de entrada (D12, F15-90 a F15-92): <c>EmailEntrada__NovasPorRemetentePorHora</c>
/// (padrão 10), <c>EmailEntrada__PorEmpresaPorDia</c> (padrão 300) e <c>EmailEntrada__RespostasPorSolicitacaoPorHora</c>
/// (padrão 30), também com o valor presente e inválido impedindo a subida. O domínio do remetente dos avisos (<c>Email__Remetente</c>) entra aqui só para
/// reconhecer o laço (D12, F15-88).
/// </summary>
public sealed record OpcoesEmailEntrada
{
    public const string ChaveDominio = "EmailEntrada__Dominio";

    public const string ChaveTamanhoMaximo = "EmailEntrada__TamanhoMaximoBytes";

    public const string ChaveDiasRegistro = "EmailEntrada__DiasRegistro";

    public const string ChaveDiasTriagem = "EmailEntrada__DiasTriagem";

    public const string ChaveNovasPorRemetente = "EmailEntrada__NovasPorRemetentePorHora";

    public const string ChavePorEmpresa = "EmailEntrada__PorEmpresaPorDia";

    public const string ChaveRespostasPorSolicitacao = "EmailEntrada__RespostasPorSolicitacaoPorHora";

    /// <summary>10 por hora: e-mails novos de um remetente numa empresa (pergunta 10 do G2; F15-90).</summary>
    public const int NovasPorRemetentePadrao = 10;

    /// <summary>Teto configurável dos e-mails novos por remetente e hora.</summary>
    public const int NovasPorRemetenteMaximo = 1000;

    /// <summary>300 por dia: e-mails que a empresa recebe (pergunta 10 do G2; F15-91), com folga no plano do provedor.</summary>
    public const int PorEmpresaPadrao = 300;

    /// <summary>Teto configurável dos e-mails por empresa e dia.</summary>
    public const int PorEmpresaMaximo = 100_000;

    /// <summary>30 por hora: respostas por e-mail que uma solicitação recebe (pergunta 10 do G2; F15-92).</summary>
    public const int RespostasPorSolicitacaoPadrao = 30;

    /// <summary>Teto configurável das respostas por solicitação e hora.</summary>
    public const int RespostasPorSolicitacaoMaximo = 1000;

    /// <summary>25 MiB: o maior e-mail que o Cloudflare Email Routing entrega (design D1 e D12; pergunta 10 do G2).</summary>
    public const long TamanhoMaximoPadrao = 25L * 1024 * 1024;

    /// <summary>
    /// 7 dias: o reenvio dos servidores de origem costuma parar em 5, e a janela mais longa dos limites é de 1 dia (D6).
    /// </summary>
    public const int DiasRegistroPadrao = 7;

    /// <summary>Teto da retenção do registro de entrada: é dado da empresa sobre quem escreveu, com prazo curto.</summary>
    public const int DiasRegistroMaximo = 90;

    /// <summary>30 dias: o item da triagem é dado pessoal de quem talvez nem seja cliente (pergunta 9 do G2; F15-77).</summary>
    public const int DiasTriagemPadrao = 30;

    /// <summary>Teto da retenção da triagem: o prazo prometido na política de privacidade não cresce sem limite.</summary>
    public const int DiasTriagemMaximo = 90;

    /// <param name="dominio">Já normalizado (minúsculas, sem espaços); nulo = sem entrada de e-mail.</param>
    /// <param name="tamanhoMaximoBytes">De 1 byte a <see cref="TamanhoMaximoPadrao"/> (acima dele o provedor não entrega).</param>
    /// <param name="diasRegistro">De 1 a <see cref="DiasRegistroMaximo"/> dias.</param>
    /// <param name="dominioDosAvisos">O domínio do remetente dos avisos, já normalizado; nulo = sem essa conferência.</param>
    /// <param name="diasTriagem">De 1 a <see cref="DiasTriagemMaximo"/> dias.</param>
    /// <param name="novasPorRemetentePorHora">De 1 a <see cref="NovasPorRemetenteMaximo"/>.</param>
    /// <param name="porEmpresaPorDia">De 1 a <see cref="PorEmpresaMaximo"/>.</param>
    /// <param name="respostasPorSolicitacaoPorHora">De 1 a <see cref="RespostasPorSolicitacaoMaximo"/>.</param>
    public OpcoesEmailEntrada(
        string? dominio = null,
        long tamanhoMaximoBytes = TamanhoMaximoPadrao,
        int diasRegistro = DiasRegistroPadrao,
        string? dominioDosAvisos = null,
        int diasTriagem = DiasTriagemPadrao,
        int novasPorRemetentePorHora = NovasPorRemetentePadrao,
        int porEmpresaPorDia = PorEmpresaPadrao,
        int respostasPorSolicitacaoPorHora = RespostasPorSolicitacaoPadrao)
    {
        if (dominio is not null && !FormatoDoDominio.Valido().IsMatch(dominio))
            throw new ArgumentException("Domínio de entrada inválido.", nameof(dominio));
        if (dominioDosAvisos is not null && !FormatoDoDominio.Valido().IsMatch(dominioDosAvisos))
            throw new ArgumentException("Domínio do remetente dos avisos inválido.", nameof(dominioDosAvisos));
        ArgumentOutOfRangeException.ThrowIfLessThan(tamanhoMaximoBytes, 1L);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tamanhoMaximoBytes, TamanhoMaximoPadrao);
        ArgumentOutOfRangeException.ThrowIfLessThan(diasRegistro, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(diasRegistro, DiasRegistroMaximo);
        ArgumentOutOfRangeException.ThrowIfLessThan(diasTriagem, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(diasTriagem, DiasTriagemMaximo);
        ArgumentOutOfRangeException.ThrowIfLessThan(novasPorRemetentePorHora, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(novasPorRemetentePorHora, NovasPorRemetenteMaximo);
        ArgumentOutOfRangeException.ThrowIfLessThan(porEmpresaPorDia, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(porEmpresaPorDia, PorEmpresaMaximo);
        ArgumentOutOfRangeException.ThrowIfLessThan(respostasPorSolicitacaoPorHora, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(respostasPorSolicitacaoPorHora, RespostasPorSolicitacaoMaximo);
        Dominio = dominio;
        TamanhoMaximoBytes = tamanhoMaximoBytes;
        DiasRegistro = diasRegistro;
        DominioDosAvisos = dominioDosAvisos;
        DiasTriagem = diasTriagem;
        NovasPorRemetentePorHora = novasPorRemetentePorHora;
        PorEmpresaPorDia = porEmpresaPorDia;
        RespostasPorSolicitacaoPorHora = respostasPorSolicitacaoPorHora;
    }

    /// <summary>O domínio dos endereços de entrada, ou nulo sem entrada de e-mail.</summary>
    public string? Dominio { get; }

    /// <summary>
    /// Tamanho máximo do e-mail recebido, em bytes (o MIME inteiro): o Worker recusa a entrega acima dele, e a rota de
    /// entrada responde <c>413</c> sem gravar (F15-89).
    /// </summary>
    public long TamanhoMaximoBytes { get; }

    /// <summary>
    /// Dias que o registro de entrada (<c>EmailRecebido</c>) fica antes do passo <c>expurgo-email-entrada</c> do diário
    /// apagá-lo, em qualquer empresa, inclusive as só leitura (F15-108; design D16).
    /// </summary>
    public int DiasRegistro { get; }

    /// <summary>
    /// Dias que o item não tratado fica na triagem antes do passo <c>expurgo-email-entrada</c> do diário apagá-lo, com os
    /// anexos, em qualquer empresa, inclusive as só leitura (F15-77, F15-107; design D10 e D16).
    /// </summary>
    public int DiasTriagem { get; }

    /// <summary>
    /// Quantos e-mails novos (que abrem solicitação ou vão à triagem) um remetente manda a uma empresa numa hora; o
    /// excedente é retido (F15-90; <see cref="LimitesDeEntrada"/>).
    /// </summary>
    public int NovasPorRemetentePorHora { get; }

    /// <summary>Quantos e-mails a empresa recebe num dia; o excedente é retido (F15-91; <see cref="LimitesDeEntrada"/>).</summary>
    public int PorEmpresaPorDia { get; }

    /// <summary>
    /// Quantas respostas por e-mail entram numa solicitação numa hora; o excedente é retido (F15-92;
    /// <see cref="LimitesDeEntrada"/>).
    /// </summary>
    public int RespostasPorSolicitacaoPorHora { get; }

    /// <summary>
    /// O domínio do remetente dos avisos do Acordu (<c>Email__Remetente</c>): o e-mail que vem dele, como o que vem do
    /// domínio de entrada, é laço e é ignorado (F15-88). Nulo quando o remetente não tem um domínio reconhecível.
    /// </summary>
    public string? DominioDosAvisos { get; }

    /// <summary>Há domínio de entrada: as empresas com código têm endereço e podem ligar o recebimento.</summary>
    public bool Disponivel => Dominio is not null;

    /// <summary>O endereço de entrada da empresa (<c>{código}@{domínio}</c>), ou nulo sem domínio ou sem código (demonstração).</summary>
    public string? EnderecoDe(Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        return Dominio is null || tenant.CodigoEntrada is null ? null : tenant.CodigoEntrada + "@" + Dominio;
    }

    /// <summary>
    /// Os avisos da empresa respondem para o endereço da conversa (F15-51, F15-52): há domínio, a empresa tem código e o
    /// recebimento por e-mail está ligado.
    /// </summary>
    public bool AvisosPelaConversa(Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        return Dominio is not null && tenant.CodigoEntrada is not null && tenant.RecebimentoEmail;
    }

    /// <summary>
    /// O endereço da conversa (<c>{código}+{token}@{domínio}</c>, design do F15, D3), ou nulo sem domínio ou sem código.
    /// </summary>
    public string? EnderecoDaConversa(Tenant tenant, ConversaPorEmail conversa)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(conversa);
        if (conversa.TenantId != tenant.Id)
            throw new ArgumentException("A conversa é de outra empresa.", nameof(conversa));
        return Dominio is null || tenant.CodigoEntrada is null ? null : tenant.CodigoEntrada + "+" + conversa.Token + "@" + Dominio;
    }

    /// <summary>
    /// Domínio ausente ou vazio → sem entrada de e-mail; um nome de domínio (rótulos de letras, dígitos e hífen, com ao
    /// menos um ponto), aparado e sem diferenciar maiúsculas → o próprio, em minúsculas. Tamanho ausente → o padrão; um
    /// inteiro de 1 a <see cref="TamanhoMaximoPadrao"/> → o próprio. Dias do registro ausentes → 7; um inteiro de 1 a
    /// <see cref="DiasRegistroMaximo"/> → o próprio. Dias da triagem ausentes → 30; um inteiro de 1 a
    /// <see cref="DiasTriagemMaximo"/> → o próprio. Cada limite de entrada ausente → o padrão; um inteiro de 1 ao teto dele
    /// → o próprio. Outro valor, em qualquer um, impede a subida. O remetente dos
    /// avisos (<c>Email__Remetente</c>, já com o padrão do e-mail) só dá o domínio, se tiver um; ele não é desta
    /// configuração, então não impede a subida.
    /// </summary>
    public static OpcoesEmailEntrada DaConfiguracao(
        string? dominio,
        string? tamanhoMaximoBytes = null,
        string? diasRegistro = null,
        string? remetenteDosAvisos = null,
        string? diasTriagem = null,
        string? novasPorRemetentePorHora = null,
        string? porEmpresaPorDia = null,
        string? respostasPorSolicitacaoPorHora = null) =>
        new(
            LerDominio(dominio),
            LerTamanhoMaximo(tamanhoMaximoBytes),
            LerDiasRegistro(diasRegistro),
            DominioDoRemetente(remetenteDosAvisos),
            LerDias(diasTriagem, ChaveDiasTriagem, DiasTriagemPadrao, DiasTriagemMaximo),
            LerLimite(novasPorRemetentePorHora, ChaveNovasPorRemetente, NovasPorRemetentePadrao, NovasPorRemetenteMaximo),
            LerLimite(porEmpresaPorDia, ChavePorEmpresa, PorEmpresaPadrao, PorEmpresaMaximo),
            LerLimite(
                respostasPorSolicitacaoPorHora, ChaveRespostasPorSolicitacao, RespostasPorSolicitacaoPadrao,
                RespostasPorSolicitacaoMaximo));

    private static string? LerDominio(string? dominio)
    {
        var texto = dominio?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(texto))
            return null;
        if (texto.Length > 253 || !FormatoDoDominio.Valido().IsMatch(texto))
            throw new InvalidOperationException($"{ChaveDominio} precisa ser um nome de domínio (ex.: entrada.acordu.app.br).");
        return texto;
    }

    private static long LerTamanhoMaximo(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return TamanhoMaximoPadrao;
        return long.TryParse(texto.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes)
            && bytes is >= 1 and <= TamanhoMaximoPadrao
            ? bytes
            : throw new InvalidOperationException(
                $"{ChaveTamanhoMaximo} precisa ser um número inteiro de bytes de 1 a {TamanhoMaximoPadrao.ToString(CultureInfo.InvariantCulture)}.");
    }

    private static int LerDiasRegistro(string? texto) => LerDias(texto, ChaveDiasRegistro, DiasRegistroPadrao, DiasRegistroMaximo);

    private static int LerDias(string? texto, string chave, int padrao, int maximo)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return padrao;
        return int.TryParse(texto.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var dias)
            && dias >= 1 && dias <= maximo
            ? dias
            : throw new InvalidOperationException(
                $"{chave} precisa ser um número inteiro de dias de 1 a {maximo.ToString(CultureInfo.InvariantCulture)}.");
    }

    private static int LerLimite(string? texto, string chave, int padrao, int maximo)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return padrao;
        return int.TryParse(texto.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var limite)
            && limite >= 1 && limite <= maximo
            ? limite
            : throw new InvalidOperationException(
                $"{chave} precisa ser um número inteiro de 1 a {maximo.ToString(CultureInfo.InvariantCulture)}.");
    }

    /// <summary>O domínio depois do último "@" (sem "&gt;" de um "Nome &lt;e-mail&gt;"), em minúsculas, se for um nome de domínio.</summary>
    private static string? DominioDoRemetente(string? remetente)
    {
        var arroba = remetente?.LastIndexOf('@') ?? -1;
        if (arroba < 0)
            return null;
        var dominio = remetente![(arroba + 1)..].Trim().TrimEnd('>').Trim().ToLowerInvariant();
        return dominio.Length <= 253 && FormatoDoDominio.Valido().IsMatch(dominio) ? dominio : null;
    }
}

/// <summary>Nome de domínio em minúsculas: rótulos de letras, dígitos e hífen (sem hífen nas pontas), com ao menos um ponto.</summary>
internal static partial class FormatoDoDominio
{
    [GeneratedRegex(@"^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$", RegexOptions.CultureInvariant)]
    public static partial Regex Valido();
}

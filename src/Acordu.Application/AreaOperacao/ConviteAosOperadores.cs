namespace Acordu.Application.AreaOperacao;

/// <summary>
/// Convite de empresa aos operadores que ainda não têm conta (ADR 0017): depois de zerar o banco, ninguém entra na área
/// de operação nem, no modo convite, se cadastra. A rota interna <c>POST /internal/jobs/convite-operadores</c>, chamada
/// pelo workflow "Resetar banco", emite o convite de sempre (<see cref="ConvitesEmpresaOperacao"/>) para cada e-mail de
/// <c>Operacao__Operadores</c> sem conta e sem convite em aberto, com a trilha do sistema (sem operador). Idempotente:
/// chamada de novo, não repete o convite.
/// </summary>
public sealed class ConviteAosOperadores
{
    private readonly IServicoOperacao _servico;
    private readonly IConvitesEmpresa _convites;
    private readonly ConvitesEmpresaOperacao _emissao;

    public ConviteAosOperadores(IServicoOperacao servico, IConvitesEmpresa convites, ConvitesEmpresaOperacao emissao)
    {
        ArgumentNullException.ThrowIfNull(servico);
        ArgumentNullException.ThrowIfNull(convites);
        ArgumentNullException.ThrowIfNull(emissao);
        _servico = servico;
        _convites = convites;
        _emissao = emissao;
    }

    public async Task<ResultadoConviteOperadores> ConvidarAsync(CancellationToken cancellationToken = default)
    {
        int convidados = 0, emAberto = 0, semEmail = 0;
        foreach (var email in await _servico.OperadoresSemContaAsync(cancellationToken))
        {
            if (await _convites.HaEmAbertoAsync(email, cancellationToken))
            {
                emAberto++;
                continue;
            }

            var enviado = await _emissao.EmitirAsync(new ConviteEmpresaRequest(email), cancellationToken);
            convidados++;
            if (!enviado.EmailEnviado)
                semEmail++;
        }

        return new ResultadoConviteOperadores(convidados, emAberto, semEmail);
    }
}

/// <summary>
/// Quantos convites saíram, quantos operadores sem conta já tinham convite em aberto (nada feito) e quantos convites
/// ficaram sem o e-mail (o envio falhou: o convite existe e é reenviado pela área, como os outros). Sem os e-mails.
/// </summary>
public sealed record ResultadoConviteOperadores(int Convidados, int ComConviteEmAberto, int EmailNaoEnviado);

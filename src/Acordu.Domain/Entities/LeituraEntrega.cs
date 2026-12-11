using Acordu.Domain.Common;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;

namespace Acordu.Domain.Entities;

/// <summary>
/// A leitura de uma <see cref="EntregaFormal"/> por um contato do cliente (RF-POR-10; F17, design D1 e D4; modelo de
/// domínio §4.5.2): uma por (entrega, contato, via), com a primeira e a última vez que o portal liberou o arquivo. Guarda só
/// o contato, nunca o nome, o e-mail, o IP, o navegador nem o token (F17-47): o nome vem do cadastro na hora de mostrar
/// (D10). Rastro no só leitura (ADR 0015): a prova da entrega não tem buraco na empresa VENCIDA ou CANCELADA (F17-28).
/// Dura enquanto a solicitação existir; não segue a retenção da trilha (F17-48).
/// </summary>
public sealed class LeituraEntrega : RaizComCliente
{
    private LeituraEntrega(Guid id, Guid tenantId, Guid clienteId)
        : base(id, tenantId, clienteId)
    {
    }

    /// <summary>Usado só pela materialização do EF Core.</summary>
    private LeituraEntrega()
    {
    }

    public Guid SolicitacaoId { get; private set; }

    public Guid EntregaId { get; private set; }

    public Guid ContatoId { get; private set; }

    public ViaLeitura Via { get; private set; }

    public DateTimeOffset PrimeiraEm { get; private set; }

    public DateTimeOffset UltimaEm { get; private set; }

    /// <summary>
    /// A primeira leitura da <paramref name="entrega"/> (só leitura) pelo <paramref name="contatoId"/> pela
    /// <paramref name="via"/>: herda tenant, cliente e solicitação da entrega; a primeira e a última são o
    /// <paramref name="agora"/>. Com <paramref name="primeiraDaEntrega"/> (a entrega não tinha nenhuma leitura, conferido
    /// com a trava dela; design D2 e D7), emite <see cref="EntregaLida"/>: só a primeira leitura da entrega avisa (F17-34 a
    /// F17-36).
    /// </summary>
    public static LeituraEntrega Registrar(
        Guid id, EntregaFormal entrega, Guid contatoId, ViaLeitura via, DateTimeOffset agora, bool primeiraDaEntrega = false)
    {
        ArgumentNullException.ThrowIfNull(entrega);
        Ids.Obrigatorio(contatoId, nameof(contatoId));
        if (!Enum.IsDefined(via))
            throw new ArgumentOutOfRangeException(nameof(via), via, "Via de leitura inválida.");

        var momento = agora.ToUniversalTime();
        var leitura = new LeituraEntrega(id, entrega.TenantId, entrega.ClienteId)
        {
            SolicitacaoId = entrega.SolicitacaoId,
            EntregaId = entrega.Id,
            ContatoId = contatoId,
            Via = via,
            PrimeiraEm = momento,
            UltimaEm = momento,
        };
        if (primeiraDaEntrega)
            leitura.Registrar(new EntregaLida(entrega.TenantId, entrega.Id, entrega.SolicitacaoId, contatoId, momento));
        return leitura;
    }

    /// <summary>
    /// O mesmo contato pediu o arquivo de novo pela mesma via (F17-17): só a última leitura muda; a primeira, que é a prova,
    /// fica. Um <paramref name="agora"/> anterior à última (pedidos simultâneos gravados fora de ordem) não a faz voltar.
    /// </summary>
    public void RegistrarDeNovo(DateTimeOffset agora)
    {
        var momento = agora.ToUniversalTime();
        if (momento > UltimaEm)
            UltimaEm = momento;
    }
}

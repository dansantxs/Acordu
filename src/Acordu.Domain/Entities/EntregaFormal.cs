using Acordu.Domain.Common;
using Acordu.Domain.Enums;
using Acordu.Domain.Exceptions;

namespace Acordu.Domain.Entities;

/// <summary>
/// A marca de <b>entrega formal</b> de um anexo enviado pela equipe ao cliente (RF-POR-10; F17, design D1; modelo de
/// domínio §4.5.2). Raiz própria ao lado da <see cref="Interacao"/>, que continua imutável: marcar cria a raiz, desmarcar
/// a remove. Uma por anexo (índice único). Dado da empresa no só leitura (ADR 0015). As leituras ficam em outra raiz,
/// <see cref="LeituraEntrega"/>, de rastro; a regra que liga as duas ("entrega com leitura não se desmarca") é conferida
/// depois de travar a linha desta (convenções §1, "Regra entre uma raiz da empresa e uma de rastro").
/// </summary>
public sealed class EntregaFormal : RaizComCliente
{
    private EntregaFormal(Guid id, Guid tenantId, Guid clienteId)
        : base(id, tenantId, clienteId)
    {
    }

    /// <summary>Usado só pela materialização do EF Core.</summary>
    private EntregaFormal()
    {
    }

    public Guid SolicitacaoId { get; private set; }

    public Guid InteracaoId { get; private set; }

    public Guid AnexoId { get; private set; }

    /// <summary>O momento da mensagem (<see cref="Interacao.RegistradaEm"/>), copiado: a marca posterior não o muda (F17-02).</summary>
    public DateTimeOffset EnviadaEm { get; private set; }

    public Guid MarcadaPorId { get; private set; }

    public DateTimeOffset MarcadaEm { get; private set; }

    /// <summary>
    /// Marca o anexo <paramref name="anexoId"/> da <paramref name="interacao"/> (só leitura; convenções §2, "agregado que
    /// precisa validar outro") como entrega. Recusa com <see cref="EntregaNaoPermitidaException"/> a nota INTERNA (inclusive
    /// a nota do sistema), a mensagem do contato e o anexo que não é da mensagem. Herda tenant, cliente e solicitação da
    /// interação e copia o momento dela como "enviada em".
    /// </summary>
    public static EntregaFormal Marcar(Guid id, Interacao interacao, Guid anexoId, Guid marcadaPorId, DateTimeOffset agora)
    {
        Ids.Obrigatorio(marcadaPorId, nameof(marcadaPorId));
        GarantirPermitida(interacao, anexoId);

        return new EntregaFormal(id, interacao.TenantId, interacao.ClienteId)
        {
            SolicitacaoId = interacao.SolicitacaoId,
            InteracaoId = interacao.Id,
            AnexoId = anexoId,
            EnviadaEm = interacao.RegistradaEm,
            MarcadaPorId = marcadaPorId,
            MarcadaEm = agora.ToUniversalTime(),
        };
    }

    /// <summary>
    /// A regra de quem pode ser entrega (design D1; F17-06, F17-07), sem criar nada: o <see cref="Marcar"/> a usa, e a
    /// desmarcação a confere antes das demais (design D6, a mesma ordem nas duas rotas). Recusa com
    /// <see cref="EntregaNaoPermitidaException"/> a nota INTERNA (inclusive a nota do sistema), a mensagem do contato e o anexo
    /// que não é da mensagem.
    /// </summary>
    public static void GarantirPermitida(Interacao interacao, Guid anexoId)
    {
        ArgumentNullException.ThrowIfNull(interacao);
        Ids.Obrigatorio(anexoId, nameof(anexoId));
        if (interacao.Visibilidade != Visibilidade.Externa || AutoresDoSistema.Eh(interacao.AutorId))
            throw new EntregaNaoPermitidaException("Nota interna não é enviada ao cliente e não pode ser entrega.");
        if (interacao.AutorEhCliente)
            throw new EntregaNaoPermitidaException("Arquivo enviado pelo cliente não pode ser entrega.");
        if (!interacao.Anexos.Any(a => a.Id == anexoId))
            throw new EntregaNaoPermitidaException("O arquivo não é desta mensagem.");
    }

    /// <summary>
    /// A regra de desmarcar (F17-03, F17-04): entrega com ao menos uma leitura recusa com <see cref="EntregaLidaException"/>.
    /// Quem chama sabe se há leitura depois de travar a linha da entrega (design D2) e, sem leitura, remove a raiz.
    /// </summary>
    public static void GarantirDesmarcavel(bool lida)
    {
        if (lida)
            throw new EntregaLidaException();
    }
}

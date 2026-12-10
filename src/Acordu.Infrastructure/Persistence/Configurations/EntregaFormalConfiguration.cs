using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Acordu.Infrastructure.Persistence.Configurations;

/// <summary>
/// Entrega formal (F17, design D1 e D8): uma por anexo (índice único, que também resolve a marcação simultânea, F17-05) e
/// o índice por solicitação do filtro "entrega não lida". Sem chave estrangeira para a interação, o anexo ou as leituras:
/// raízes não se ligam por FK (convenções §1, "Regra entre uma raiz da empresa e uma de rastro").
/// </summary>
internal sealed class EntregaFormalConfiguration : IEntityTypeConfiguration<EntregaFormal>
{
    public void Configure(EntityTypeBuilder<EntregaFormal> builder)
    {
        ConfiguracaoRaiz.Aplicar(builder, "entregas_formais");
        ConfiguracaoRaiz.AplicarCliente(builder);
        builder.HasIndex(e => new { e.TenantId, e.AnexoId }).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.SolicitacaoId });
    }
}

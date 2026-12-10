using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Acordu.Infrastructure.Persistence.Configurations;

/// <summary>
/// Leitura de entrega (F17, design D4 e D8): uma por (entrega, contato, via), pelo índice único, que também serve ao filtro
/// "entrega não lida" (<c>NOT EXISTS</c> por entrega). Sem chave estrangeira para a entrega (design D2).
/// </summary>
internal sealed class LeituraEntregaConfiguration : IEntityTypeConfiguration<LeituraEntrega>
{
    public void Configure(EntityTypeBuilder<LeituraEntrega> builder)
    {
        ConfiguracaoRaiz.Aplicar(builder, "leituras_entrega");
        ConfiguracaoRaiz.AplicarCliente(builder);
        builder.HasIndex(l => new { l.TenantId, l.EntregaId, l.ContatoId, l.Via }).IsUnique();
    }
}

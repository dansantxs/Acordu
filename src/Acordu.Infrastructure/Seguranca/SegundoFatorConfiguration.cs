using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Acordu.Infrastructure.Seguranca;

internal sealed class SegundoFatorConfiguration : IEntityTypeConfiguration<SegundoFator>
{
    public void Configure(EntityTypeBuilder<SegundoFator> builder)
    {
        builder.ToTable("segundos_fatores");
        builder.HasKey(f => f.UsuarioId);
        builder.Property(f => f.UsuarioId).ValueGeneratedNever();
        builder.Ignore(f => f.Ligado);
    }
}

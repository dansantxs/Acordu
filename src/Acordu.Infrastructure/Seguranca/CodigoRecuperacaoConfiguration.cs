using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Acordu.Infrastructure.Seguranca;

internal sealed class CodigoRecuperacaoConfiguration : IEntityTypeConfiguration<CodigoRecuperacao>
{
    public void Configure(EntityTypeBuilder<CodigoRecuperacao> builder)
    {
        builder.ToTable("codigos_recuperacao");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Hash).HasMaxLength(64).IsFixedLength().IsRequired();
        // A procura do código digitado é pelo hash entre os da conta (D9); a contagem dos que restam, pela conta.
        builder.HasIndex(c => new { c.UsuarioId, c.Hash }).IsUnique();
    }
}

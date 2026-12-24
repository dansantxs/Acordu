using Acordu.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Acordu.Infrastructure.Seguranca;

internal sealed class TrocaEmailConfiguration : IEntityTypeConfiguration<TrocaEmail>
{
    public const string IndicePendente = "ix_trocas_email_pendente";

    public void Configure(EntityTypeBuilder<TrocaEmail> builder)
    {
        builder.ToTable("trocas_email");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.EmailNovo).HasMaxLength(LimitesTexto.Email).IsRequired();
        builder.Property(t => t.HashConfirmacao).HasMaxLength(64).IsFixedLength();
        builder.Property(t => t.HashNaoFuiEu).HasMaxLength(64).IsFixedLength();
        builder.Property(t => t.Fim).HasMaxLength(TrocaEmail.TamanhoFim);
        builder.HasIndex(t => t.HashConfirmacao).IsUnique();
        builder.HasIndex(t => t.HashNaoFuiEu).IsUnique();
        // Uma pendente por conta (D11, D14): o pedido novo substitui a anterior na mesma transação.
        builder.HasIndex(t => t.UsuarioId).IsUnique().HasFilter("terminada_em IS NULL").HasDatabaseName(IndicePendente);
        // Confirmar, cancelar e substituir o mesmo pedido ao mesmo tempo: quem grava depois perde, em vez de gravar por cima
        // de um fim já gravado (a confirmação depois do "não fui eu" mudaria o e-mail mesmo assim).
        builder.Property<uint>("Versao").IsRowVersion().HasColumnName("xmin").HasColumnType("xid");
    }
}

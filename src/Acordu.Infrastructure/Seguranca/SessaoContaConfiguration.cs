using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Acordu.Infrastructure.Seguranca;

internal sealed class SessaoContaConfiguration : IEntityTypeConfiguration<SessaoConta>
{
    public void Configure(EntityTypeBuilder<SessaoConta> builder)
    {
        builder.ToTable("sessoes_conta");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Navegador).HasMaxLength(SessaoConta.TamanhoTexto).IsRequired();
        builder.Property(s => s.Sistema).HasMaxLength(SessaoConta.TamanhoTexto).IsRequired();
        builder.Property(s => s.Motivo).HasMaxLength(SessaoConta.TamanhoMotivo);
        // A lista de Minha conta (read side, "Sessões da conta"): as abertas da conta. A conferência por requisição é pela chave.
        builder.HasIndex(s => new { s.UsuarioId, s.EncerradaEm });
        // Fins por empresa (remoção da equipe, acesso ao portal revogado, demonstração) e o expurgo da empresa.
        builder.HasIndex(s => s.TenantAtualId);
    }
}

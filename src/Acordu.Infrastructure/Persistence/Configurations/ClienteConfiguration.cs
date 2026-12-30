using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Acordu.Infrastructure.Persistence.Configurations;

internal sealed class ClienteConfiguration : IEntityTypeConfiguration<Cliente>
{
    /// <summary>
    /// O nome que o índice sempre teve, fixo: o contato gravado por outra pessoa no mesmo instante é reconhecido por
    /// ele (<c>ContatosSimultaneos</c>; F21e, #401).
    /// </summary>
    public const string IndiceContatoAtivo = "ix_contatos_cliente_id_email";

    /// <summary>O do número do rótulo, fixado pelo mesmo motivo (F22-47).</summary>
    public const string IndiceNumeroAnonimizacao = "ix_contatos_cliente_id_numero_anonimizacao";

    public void Configure(EntityTypeBuilder<Cliente> builder)
    {
        ConfiguracaoRaiz.Aplicar(builder, "clientes");
        builder.Property(c => c.Nome).HasMaxLength(LimitesTexto.Nome).IsRequired();
        builder.Property(c => c.Documento).HasMaxLength(14);
        builder.Property(c => c.Observacoes).HasMaxLength(LimitesTexto.Observacoes);
        builder.HasIndex(c => new { c.TenantId, c.Nome });
        // Dados de exemplo (F14r, design do F14 D13): as empresas anteriores ficam sem exemplo (padrão falso da migration).
        builder.Property(c => c.Exemplo);

        // Cadastro ampliado (16/10).
        builder.Property(c => c.RazaoSocial).HasMaxLength(LimitesTexto.Nome);
        builder.Property(c => c.InscricaoEstadual).HasMaxLength(LimitesTexto.InscricaoEstadual);
        builder.Property(c => c.Email).HasMaxLength(LimitesTexto.Email);
        builder.Property(c => c.Telefone).HasMaxLength(LimitesTexto.Telefone);
        builder.Property(c => c.ResponsavelId);
        builder.HasIndex(c => new { c.TenantId, c.ResponsavelId });
        builder.OwnsOne(c => c.Endereco, endereco =>
        {
            endereco.Property(e => e.Cep).HasColumnName("endereco_cep").HasMaxLength(8);
            endereco.Property(e => e.Logradouro).HasColumnName("endereco_logradouro").HasMaxLength(LimitesTexto.Logradouro);
            endereco.Property(e => e.Numero).HasColumnName("endereco_numero").HasMaxLength(LimitesTexto.NumeroEndereco);
            endereco.Property(e => e.Complemento).HasColumnName("endereco_complemento").HasMaxLength(LimitesTexto.ComplementoEndereco);
            endereco.Property(e => e.Bairro).HasColumnName("endereco_bairro").HasMaxLength(LimitesTexto.Bairro);
            endereco.Property(e => e.Cidade).HasColumnName("endereco_cidade").HasMaxLength(LimitesTexto.Cidade);
            endereco.Property(e => e.Uf).HasColumnName("endereco_uf").HasMaxLength(2);
        });
        builder.PrimitiveCollection(c => c.Etiquetas)
            .HasField("_etiquetas")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("etiquetas")
            .IsRequired();

        builder.OwnsMany(c => c.Contatos, contato =>
        {
            contato.ToTable("contatos");
            contato.WithOwner().HasForeignKey("ClienteId");
            contato.HasKey(c => c.Id);
            contato.Property(c => c.Id).ValueGeneratedNever();
            contato.Property(c => c.Nome).HasMaxLength(LimitesTexto.Nome).IsRequired();
            contato.Property(c => c.Email).HasMaxLength(LimitesTexto.Email).IsRequired();
            contato.Property(c => c.Telefone).HasMaxLength(LimitesTexto.Telefone);
            contato.Property(c => c.Cargo).HasMaxLength(LimitesTexto.Cargo);
            // Reforço no banco da regra do domínio: e-mail único entre os contatos ativos do cliente.
            contato.HasIndex("ClienteId", nameof(Contato.Email)).IsUnique().HasFilter("ativo")
                .HasDatabaseName(IndiceContatoAtivo);
            contato.HasIndex(c => c.UsuarioId);
            // Um número de rótulo por cliente, também na corrida (F22; design do F22, D3).
            contato.HasIndex("ClienteId", nameof(Contato.NumeroAnonimizacao)).IsUnique()
                .HasFilter("numero_anonimizacao IS NOT NULL").HasDatabaseName(IndiceNumeroAnonimizacao);
            // Versão própria, no xmin como nas raízes (F22; design do F22, D5): quem leu o contato antes de outra gravação dele
            // não o regrava, então os dados apagados na anonimização não voltam. A do cliente não muda com um contato.
            contato.Property<uint>(ConfiguracaoRaiz.Versao)
                .IsRowVersion()
                .HasColumnName("xmin")
                .HasColumnType("xid");
        });
        builder.Navigation(c => c.Contatos).HasField("_contatos").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

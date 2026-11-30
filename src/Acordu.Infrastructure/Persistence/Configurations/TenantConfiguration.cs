using Acordu.Domain.Common;
using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence.Conversores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Acordu.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenants");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Nome).HasMaxLength(LimitesTexto.Nome).IsRequired();
        builder.Property(t => t.NomePortal).HasMaxLength(LimitesTexto.Nome);
        builder.Property(t => t.DiasFechamentoAutomatico);
        builder.Property(t => t.LogoChave).HasMaxLength(Tenant.TamanhoLogoChave);
        builder.Property(t => t.ResponderPara).HasMaxLength(LimitesTexto.Email);
        // Conversor não genérico: o EF só converte valores não nulos, e a coluna aceita nulo (sem SLA próprio).
        builder.Property(t => t.SlaPadrao).HasConversion((ValueConverter)new PoliticaSlaConverter()).HasColumnType("jsonb");
        builder.Ignore(t => t.SlaSugerido);
        builder.Ignore(t => t.EnvioLiberado);
        // Sem FK para o usuário: a identidade fica fora do domínio, e o expurgo (F9d) apaga os dois juntos.
        builder.Property(t => t.CriadoPorUsuarioId);
        builder.Property(t => t.EnvioLiberadoEm);
        // Situação da empresa (F14a, modelo §4.11.3). A data do expurgo é calculada, não gravada.
        builder.Property(t => t.Situacao).IsRequired();
        builder.Property(t => t.FimDoTeste);
        builder.Property(t => t.SomenteLeituraDesde);
        builder.Property(t => t.CanceladaEm);
        // Última saída do só leitura (F14d lê nas recorrências; F14l grava nas ações da área de operação).
        builder.Property(t => t.GravavelDesde);
        // Marca da empresa de demonstração (D1 a1): fora das transições (F14l); criada pela área no F14s.
        builder.Property(t => t.Demonstracao);
        // CPF ou CNPJ normalizado (F14g); anulável pelas empresas anteriores. O registro global guarda só o HMAC (D8).
        builder.Property(t => t.Documento).HasMaxLength(Tenant.TamanhoDocumento);
        // Marcas dos avisos de situação aos Donos (F14j, design D7), gravadas pelo passo avisos-situacao do diário.
        builder.PrimitiveCollection(t => t.AvisosSituacao)
            .HasField("_avisosSituacao")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("avisos_situacao")
            .IsRequired();
        builder.Ignore(t => t.SomenteLeitura);
        // Endereço de entrada por e-mail (F15b, design do F15 D2 e D9): o código é único entre todas as empresas (a consulta
        // do destino, no F15d, procura por ele sem tenant); nulo só na demonstração. O recebimento nasce desligado.
        builder.Property(t => t.CodigoEntrada).HasMaxLength(CodigoDeEntrada.Tamanho);
        builder.HasIndex(t => t.CodigoEntrada).IsUnique();
        builder.Property(t => t.RecebimentoEmail);
        builder.Property<uint>(ConfiguracaoRaiz.Versao)
            .IsRowVersion()
            .HasColumnName("xmin")
            .HasColumnType("xid");
    }
}

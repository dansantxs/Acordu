using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IndiceDoRelatorioDeHoras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_apontamentos_tenant_id_data",
                table: "apontamentos",
                columns: new[] { "tenant_id", "data" })
                .Annotation("Npgsql:IndexInclude", new[] { "usuario_id", "cliente_id", "contrato_id", "duracao_minutos", "faturavel" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_apontamentos_tenant_id_data",
                table: "apontamentos");
        }
    }
}

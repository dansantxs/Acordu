using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IndiceDosLimitesDeEntrada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_emails_recebidos_tenant_id_recebido_em",
                table: "emails_recebidos",
                columns: new[] { "tenant_id", "recebido_em" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_emails_recebidos_tenant_id_recebido_em",
                table: "emails_recebidos");
        }
    }
}

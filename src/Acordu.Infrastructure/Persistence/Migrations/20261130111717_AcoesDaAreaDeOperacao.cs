using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AcoesDaAreaDeOperacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR 0017: o prefixo das ações da área de operação já gravadas na trilha (dado, o modelo não muda).
            migrationBuilder.Sql(ScriptsDeDados.RenomearAcoesDaOperacao);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // O código anterior lê as ações pelo prefixo antigo.
            migrationBuilder.Sql(ScriptsDeDados.DesfazerAcoesDaOperacao);
        }
    }
}

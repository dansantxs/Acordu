using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// F20a (ADR 0020, itens 1 e 5; design do F20, D1): sessões da conta no servidor. Aditiva para o código anterior
    /// (<c>sessao_id</c> nulo é aceito). Cria uma sessão para cada refresh token ativo, com o mesmo id do token, o navegador
    /// desconhecido e a abertura na emissão; os inativos ficam sem sessão até o expurgo de sessões apagá-los.
    /// </summary>
    public partial class SessoesDaConta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "sessao_id",
                table: "refresh_tokens",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sessoes_conta",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_atual_id = table.Column<Guid>(type: "uuid", nullable: false),
                    navegador = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    sistema = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    aberta_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ultimo_uso_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    encerrada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sessoes_conta", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_sessao_id",
                table: "refresh_tokens",
                column: "sessao_id");

            migrationBuilder.CreateIndex(
                name: "ix_sessoes_conta_tenant_atual_id",
                table: "sessoes_conta",
                column: "tenant_atual_id");

            migrationBuilder.CreateIndex(
                name: "ix_sessoes_conta_usuario_id_encerrada_em",
                table: "sessoes_conta",
                columns: new[] { "usuario_id", "encerrada_em" });

            // ADR 0020, item 5: os refresh tokens ativos continuam valendo, cada um na própria sessão.
            migrationBuilder.Sql(ScriptsDeDados.SessoesDosRefreshAtivos);

            migrationBuilder.AddForeignKey(
                name: "fk_refresh_tokens_sessoes_conta_sessao_id",
                table: "refresh_tokens",
                column: "sessao_id",
                principalTable: "sessoes_conta",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_refresh_tokens_sessoes_conta_sessao_id",
                table: "refresh_tokens");

            migrationBuilder.DropTable(
                name: "sessoes_conta");

            migrationBuilder.DropIndex(
                name: "ix_refresh_tokens_sessao_id",
                table: "refresh_tokens");

            migrationBuilder.DropColumn(
                name: "sessao_id",
                table: "refresh_tokens");
        }
    }
}

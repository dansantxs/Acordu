using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EntregasFormais : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "entregas_formais",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    solicitacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anexo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enviada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    marcada_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marcada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_entregas_formais", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "leituras_entrega",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    solicitacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entrega_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    via = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    primeira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ultima_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_leituras_entrega", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_entregas_formais_tenant_id_anexo_id",
                table: "entregas_formais",
                columns: new[] { "tenant_id", "anexo_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_entregas_formais_tenant_id_cliente_id",
                table: "entregas_formais",
                columns: new[] { "tenant_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "ix_entregas_formais_tenant_id_solicitacao_id",
                table: "entregas_formais",
                columns: new[] { "tenant_id", "solicitacao_id" });

            migrationBuilder.CreateIndex(
                name: "ix_leituras_entrega_tenant_id_cliente_id",
                table: "leituras_entrega",
                columns: new[] { "tenant_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "ix_leituras_entrega_tenant_id_entrega_id_contato_id_via",
                table: "leituras_entrega",
                columns: new[] { "tenant_id", "entrega_id", "contato_id", "via" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "entregas_formais");

            migrationBuilder.DropTable(
                name: "leituras_entrega");
        }
    }
}

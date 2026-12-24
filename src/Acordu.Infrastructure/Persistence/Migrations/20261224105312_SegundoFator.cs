using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SegundoFator : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "codigos_recuperacao",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    gerado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_codigos_recuperacao", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "segundos_fatores",
                columns: table => new
                {
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    segredo = table.Column<byte[]>(type: "bytea", nullable: true),
                    ligado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ultimo_passo = table.Column<long>(type: "bigint", nullable: true),
                    segredo_pendente = table.Column<byte[]>(type: "bytea", nullable: true),
                    pendente_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_segundos_fatores", x => x.usuario_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_codigos_recuperacao_usuario_id_hash",
                table: "codigos_recuperacao",
                columns: new[] { "usuario_id", "hash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "codigos_recuperacao");

            migrationBuilder.DropTable(
                name: "segundos_fatores");
        }
    }
}

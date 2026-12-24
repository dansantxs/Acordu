using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TrocasDeEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trocas_email",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email_novo = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    hash_confirmacao = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                    hash_nao_fui_eu = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    terminada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fim = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trocas_email", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_trocas_email_hash_confirmacao",
                table: "trocas_email",
                column: "hash_confirmacao",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trocas_email_hash_nao_fui_eu",
                table: "trocas_email",
                column: "hash_nao_fui_eu",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trocas_email_pendente",
                table: "trocas_email",
                column: "usuario_id",
                unique: true,
                filter: "terminada_em IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trocas_email");
        }
    }
}

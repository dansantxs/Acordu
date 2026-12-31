using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// F23a (design do F23, §1.4). Aditiva: a coluna nasce vazia, e a versão anterior da API a ignora.
    /// </summary>
    public partial class TrocaDeContato : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "contato_trocado_em",
                table: "solicitacoes",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "contato_trocado_em",
                table: "solicitacoes");
        }
    }
}

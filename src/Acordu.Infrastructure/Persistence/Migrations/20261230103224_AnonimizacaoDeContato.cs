using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// F22a (design do F22, D3, D5 e D6). Aditiva: a versão anterior da API ignora as colunas novas. A versão do contato é o
    /// <c>xmin</c>, coluna de sistema: o Npgsql não executa o <c>AddColumn</c> dela, como nas outras tabelas.
    /// </summary>
    public partial class AnonimizacaoDeContato : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "anonimizado_em",
                table: "contatos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "numero_anonimizacao",
                table: "contatos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "contatos",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "ix_contatos_cliente_id_numero_anonimizacao",
                table: "contatos",
                columns: new[] { "cliente_id", "numero_anonimizacao" },
                unique: true,
                filter: "numero_anonimizacao IS NOT NULL");

            // O nome do contato sai dos avisos "Entrega lida" já no sino. Só dados: o Down não o devolve, e a versão anterior lê
            // o título novo como qualquer outro.
            migrationBuilder.Sql(ScriptsDeDados.TirarContatoDoAvisoDeEntrega);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_contatos_cliente_id_numero_anonimizacao",
                table: "contatos");

            migrationBuilder.DropColumn(
                name: "anonimizado_em",
                table: "contatos");

            migrationBuilder.DropColumn(
                name: "numero_anonimizacao",
                table: "contatos");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "contatos");
        }
    }
}

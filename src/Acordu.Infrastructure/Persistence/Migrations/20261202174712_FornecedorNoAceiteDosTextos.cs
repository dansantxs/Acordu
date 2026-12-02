using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0017: o aceite dos textos legais guarda o nome do fornecedor que o texto trazia. As linhas anteriores ficam com o
    /// nome vazio, que não corresponde a nenhum fornecedor: essas contas recebem o aviso de "ciente" de novo.
    /// </summary>
    public partial class FornecedorNoAceiteDosTextos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_aceites_textos",
                table: "aceites_textos");

            migrationBuilder.AddColumn<string>(
                name: "fornecedor",
                table: "aceites_textos",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "pk_aceites_textos",
                table: "aceites_textos",
                columns: new[] { "usuario_id", "texto", "versao", "fornecedor" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ScriptsDeDados.UmAceitePorVersao);

            migrationBuilder.DropPrimaryKey(
                name: "pk_aceites_textos",
                table: "aceites_textos");

            migrationBuilder.DropColumn(
                name: "fornecedor",
                table: "aceites_textos");

            migrationBuilder.AddPrimaryKey(
                name: "pk_aceites_textos",
                table: "aceites_textos",
                columns: new[] { "usuario_id", "texto", "versao" });
        }
    }
}

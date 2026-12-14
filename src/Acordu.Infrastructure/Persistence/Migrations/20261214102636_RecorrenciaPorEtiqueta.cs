using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Acordu.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// F18 (design D1 e D2): recorrência com alvo cliente ou etiqueta. Aditiva para o código anterior enquanto não houver
    /// linha com cliente_id nulo (a primeira só pode ser criada pela API no F18e).
    /// </summary>
    public partial class RecorrenciaPorEtiqueta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "cliente_id",
                table: "recorrencias",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "etiqueta",
                table: "recorrencias",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo_contrato",
                table: "recorrencias",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            // Idempotência por recorrência, data e cliente (design D2): o índice novo barra na por cliente o mesmo que o
            // antigo barrava, porque o cliente da tarefa é sempre o da recorrência.
            migrationBuilder.CreateIndex(
                name: "ix_tarefas_recorrencia_id_data_referencia_cliente_id",
                table: "tarefas",
                columns: new[] { "recorrencia_id", "data_referencia", "cliente_id" },
                unique: true,
                filter: "recorrencia_id IS NOT NULL");

            migrationBuilder.DropIndex(
                name: "ix_tarefas_recorrencia_id_data_referencia",
                table: "tarefas");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recorrencias_alvo",
                table: "recorrencias",
                sql: "(cliente_id IS NOT NULL AND etiqueta IS NULL AND tipo_contrato IS NULL) OR (cliente_id IS NULL AND etiqueta IS NOT NULL AND contrato_id IS NULL)");
        }

        /// <inheritdoc />
        /// <remarks>
        /// Só desfaz o esquema: com recorrência por etiqueta gravada (cliente_id nulo), o NOT NULL falha antes de apagar
        /// qualquer coluna, e a migration inteira volta (design D2; roteiro de rollback do deploy).
        /// </remarks>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "cliente_id",
                table: "recorrencias",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropIndex(
                name: "ix_tarefas_recorrencia_id_data_referencia_cliente_id",
                table: "tarefas");

            migrationBuilder.CreateIndex(
                name: "ix_tarefas_recorrencia_id_data_referencia",
                table: "tarefas",
                columns: new[] { "recorrencia_id", "data_referencia" },
                unique: true,
                filter: "recorrencia_id IS NOT NULL");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recorrencias_alvo",
                table: "recorrencias");

            migrationBuilder.DropColumn(
                name: "etiqueta",
                table: "recorrencias");

            migrationBuilder.DropColumn(
                name: "tipo_contrato",
                table: "recorrencias");
        }
    }
}

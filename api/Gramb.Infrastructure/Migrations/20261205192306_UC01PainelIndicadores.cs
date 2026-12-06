using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gramb.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UC01PainelIndicadores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_indicadores_ItemId_Unidade_Geres",
                table: "indicadores");

            // AD09: indicadores são derivados e recalculados pela carga; as linhas sem competência são descartadas.
            migrationBuilder.Sql("DELETE FROM indicadores;");

            migrationBuilder.AddColumn<int>(
                name: "Situacao",
                table: "outbox_sync",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Preserva o que já foi enviado ao CMCE (SituacaoSync.Enviado = 1) antes de remover a coluna antiga.
            migrationBuilder.Sql("UPDATE outbox_sync SET \"Situacao\" = 1 WHERE \"Enviado\";");

            migrationBuilder.DropColumn(
                name: "Enviado",
                table: "outbox_sync");

            migrationBuilder.AddColumn<string>(
                name: "UltimoErro",
                table: "outbox_sync",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Competencia",
                table: "indicadores",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<int>(
                name: "Demanda",
                table: "indicadores",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Diagnostico",
                table: "indicadores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Entradas",
                table: "indicadores",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Faixa",
                table: "indicadores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ListaTotal",
                table: "indicadores",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Realizados",
                table: "indicadores",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Saidas",
                table: "indicadores",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "Score",
                table: "indicadores",
                type: "numeric(12,4)",
                precision: 12,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Novo",
                table: "auditoria",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Automatico",
                table: "atendimentos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CorrigidoEm",
                table: "atendimentos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Motivo",
                table: "atendimentos",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "alertas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CargaId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Unidade = table.Column<string>(type: "text", nullable: false),
                    Geres = table.Column<string>(type: "text", nullable: false),
                    Competencia = table.Column<DateOnly>(type: "date", nullable: false),
                    Score = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    Faixa = table.Column<int>(type: "integer", nullable: true),
                    Diagnostico = table.Column<int>(type: "integer", nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LidoPor = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alertas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_alertas_cargas_CargaId",
                        column: x => x.CargaId,
                        principalTable: "cargas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "limiares",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "text", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(8,4)", precision: 8, scale: 4, nullable: false),
                    AtualizadoPor = table.Column<string>(type: "text", nullable: true),
                    AtualizadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_limiares", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_sync_Situacao_Proxima",
                table: "outbox_sync",
                columns: new[] { "Situacao", "Proxima" });

            migrationBuilder.CreateIndex(
                name: "IX_indicadores_ItemId_Unidade_Geres_Competencia",
                table: "indicadores",
                columns: new[] { "ItemId", "Unidade", "Geres", "Competencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_alertas_CargaId_ItemId_Unidade_Geres",
                table: "alertas",
                columns: new[] { "CargaId", "ItemId", "Unidade", "Geres" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_alertas_Geres_CriadoEm",
                table: "alertas",
                columns: new[] { "Geres", "CriadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_limiares_Nome",
                table: "limiares",
                column: "Nome",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alertas");

            migrationBuilder.DropTable(
                name: "limiares");

            migrationBuilder.DropIndex(
                name: "IX_outbox_sync_Situacao_Proxima",
                table: "outbox_sync");

            migrationBuilder.DropIndex(
                name: "IX_indicadores_ItemId_Unidade_Geres_Competencia",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "Situacao",
                table: "outbox_sync");

            migrationBuilder.DropColumn(
                name: "UltimoErro",
                table: "outbox_sync");

            migrationBuilder.DropColumn(
                name: "Competencia",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "Demanda",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "Diagnostico",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "Entradas",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "Faixa",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "ListaTotal",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "Realizados",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "Saidas",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "Score",
                table: "indicadores");

            migrationBuilder.DropColumn(
                name: "Novo",
                table: "auditoria");

            migrationBuilder.DropColumn(
                name: "Automatico",
                table: "atendimentos");

            migrationBuilder.DropColumn(
                name: "CorrigidoEm",
                table: "atendimentos");

            migrationBuilder.DropColumn(
                name: "Motivo",
                table: "atendimentos");

            migrationBuilder.AddColumn<bool>(
                name: "Enviado",
                table: "outbox_sync",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_indicadores_ItemId_Unidade_Geres",
                table: "indicadores",
                columns: new[] { "ItemId", "Unidade", "Geres" },
                unique: true);
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gramb.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UC09ImportarDadosCmce : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Autor",
                table: "cargas",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Causa",
                table: "cargas",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "Fim",
                table: "cargas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Manual",
                table: "cargas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Rejeitados",
                table: "cargas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Resultado",
                table: "cargas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Volume",
                table: "cargas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Cargas anteriores foram automáticas e bem-sucedidas (Resultado = Sucesso).
            migrationBuilder.Sql("UPDATE cargas SET \"Autor\" = 'Temporizador', \"Fim\" = \"Instante\" WHERE \"Autor\" = '';");

            migrationBuilder.CreateTable(
                name: "inconsistencias",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CargaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Registro = table.Column<string>(type: "text", nullable: false),
                    Campo = table.Column<string>(type: "text", nullable: false),
                    Descricao = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inconsistencias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_inconsistencias_cargas_CargaId",
                        column: x => x.CargaId,
                        principalTable: "cargas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cargas_Resultado_Instante",
                table: "cargas",
                columns: new[] { "Resultado", "Instante" });

            migrationBuilder.CreateIndex(
                name: "IX_inconsistencias_CargaId",
                table: "inconsistencias",
                column: "CargaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inconsistencias");

            migrationBuilder.DropIndex(
                name: "IX_cargas_Resultado_Instante",
                table: "cargas");

            migrationBuilder.DropColumn(
                name: "Autor",
                table: "cargas");

            migrationBuilder.DropColumn(
                name: "Causa",
                table: "cargas");

            migrationBuilder.DropColumn(
                name: "Fim",
                table: "cargas");

            migrationBuilder.DropColumn(
                name: "Manual",
                table: "cargas");

            migrationBuilder.DropColumn(
                name: "Rejeitados",
                table: "cargas");

            migrationBuilder.DropColumn(
                name: "Resultado",
                table: "cargas");

            migrationBuilder.DropColumn(
                name: "Volume",
                table: "cargas");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gramb.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UC22UC24NotificacoesEPacientes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Complemento",
                table: "solicitacoes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Cns",
                table: "pacientes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Cpf",
                table: "pacientes",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "notificacoes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Destino = table.Column<int>(type: "integer", nullable: false),
                    Territorio = table.Column<string>(type: "text", nullable: true),
                    Titulo = table.Column<string>(type: "text", nullable: false),
                    Mensagem = table.Column<string>(type: "text", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LidaPor = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notificacoes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_pacientes_Cns",
                table: "pacientes",
                column: "Cns",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pacientes_Cpf",
                table: "pacientes",
                column: "Cpf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notificacoes_Destino_Territorio_CriadaEm",
                table: "notificacoes",
                columns: new[] { "Destino", "Territorio", "CriadaEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notificacoes");

            migrationBuilder.DropIndex(
                name: "IX_pacientes_Cns",
                table: "pacientes");

            migrationBuilder.DropIndex(
                name: "IX_pacientes_Cpf",
                table: "pacientes");

            migrationBuilder.DropColumn(
                name: "Complemento",
                table: "solicitacoes");

            migrationBuilder.DropColumn(
                name: "Cns",
                table: "pacientes");

            migrationBuilder.DropColumn(
                name: "Cpf",
                table: "pacientes");
        }
    }
}

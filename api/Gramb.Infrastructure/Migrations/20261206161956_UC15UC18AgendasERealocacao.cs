using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gramb.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UC15UC18AgendasERealocacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_outbox_sync_agendamentos_AgendamentoId",
                table: "outbox_sync");

            migrationBuilder.RenameColumn(
                name: "AgendamentoId",
                table: "outbox_sync",
                newName: "AlvoId");

            migrationBuilder.RenameIndex(
                name: "IX_outbox_sync_AgendamentoId",
                table: "outbox_sync",
                newName: "IX_outbox_sync_AlvoId");

            migrationBuilder.AddColumn<int>(
                name: "Situacao",
                table: "vagas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Autor",
                table: "agendas",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EnviadaEm",
                table: "agendas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Motivo",
                table: "agendas",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "agendas",
                type: "integer",
                nullable: false,
                defaultValue: 2); // agendas existentes vieram do CMCE pela carga: StatusAgenda.Aceita (P-C01)

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "agendas",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<bool>(
                name: "AguardandoRealocacao",
                table: "agendamentos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Motivo",
                table: "agendamentos",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Origem",
                table: "agendamentos",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "alteracoes_agenda",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    VagaId = table.Column<Guid>(type: "uuid", nullable: true),
                    HorarioAnterior = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    HorarioNovo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Motivo = table.Column<string>(type: "text", nullable: false),
                    Autor = table.Column<string>(type: "text", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    MotivoDevolucao = table.Column<string>(type: "text", nullable: true),
                    DecididaPor = table.Column<string>(type: "text", nullable: true),
                    DecididaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alteracoes_agenda", x => x.Id);
                    table.ForeignKey(
                        name: "FK_alteracoes_agenda_agendas_AgendaId",
                        column: x => x.AgendaId,
                        principalTable: "agendas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_alteracoes_agenda_AgendaId_Status",
                table: "alteracoes_agenda",
                columns: new[] { "AgendaId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alteracoes_agenda");

            migrationBuilder.DropColumn(
                name: "Situacao",
                table: "vagas");

            migrationBuilder.DropColumn(
                name: "Autor",
                table: "agendas");

            migrationBuilder.DropColumn(
                name: "EnviadaEm",
                table: "agendas");

            migrationBuilder.DropColumn(
                name: "Motivo",
                table: "agendas");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "agendas");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "agendas");

            migrationBuilder.DropColumn(
                name: "AguardandoRealocacao",
                table: "agendamentos");

            migrationBuilder.DropColumn(
                name: "Motivo",
                table: "agendamentos");

            migrationBuilder.DropColumn(
                name: "Origem",
                table: "agendamentos");

            migrationBuilder.RenameColumn(
                name: "AlvoId",
                table: "outbox_sync",
                newName: "AgendamentoId");

            migrationBuilder.RenameIndex(
                name: "IX_outbox_sync_AlvoId",
                table: "outbox_sync",
                newName: "IX_outbox_sync_AgendamentoId");

            migrationBuilder.AddForeignKey(
                name: "FK_outbox_sync_agendamentos_AgendamentoId",
                table: "outbox_sync",
                column: "AgendamentoId",
                principalTable: "agendamentos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}

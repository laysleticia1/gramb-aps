using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Gramb.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "auditoria",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Autor = table.Column<string>(type: "text", nullable: false),
                    Operacao = table.Column<string>(type: "text", nullable: false),
                    Alvo = table.Column<Guid>(type: "uuid", nullable: false),
                    Instante = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Anterior = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_auditoria", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cargas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Instante = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cargas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "indicadores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Unidade = table.Column<string>(type: "text", nullable: false),
                    Geres = table.Column<string>(type: "text", nullable: false),
                    Oferta = table.Column<int>(type: "integer", nullable: false),
                    Ocupacao = table.Column<int>(type: "integer", nullable: false),
                    Fila = table.Column<int>(type: "integer", nullable: false),
                    Faltas = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_indicadores", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "itens_agendamento",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_itens_agendamento", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "pacientes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Codigo = table.Column<string>(type: "text", nullable: false),
                    Nome = table.Column<string>(type: "text", nullable: false),
                    Municipio = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pacientes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "usuarios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Login = table.Column<string>(type: "text", nullable: false),
                    SenhaHash = table.Column<string>(type: "text", nullable: false),
                    Perfil = table.Column<int>(type: "integer", nullable: false),
                    Territorio = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_usuarios", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "agendas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Competencia = table.Column<DateOnly>(type: "date", nullable: false),
                    Unidade = table.Column<string>(type: "text", nullable: false),
                    Geres = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agendas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_agendas_itens_agendamento_ItemId",
                        column: x => x.ItemId,
                        principalTable: "itens_agendamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cotas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Geres = table.Column<string>(type: "text", nullable: false),
                    Municipio = table.Column<string>(type: "text", nullable: true),
                    Competencia = table.Column<DateOnly>(type: "date", nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    Usadas = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cotas", x => x.Id);
                    table.CheckConstraint("ck_saldo_cota", "\"Usadas\" >= 0 AND \"Quantidade\" >= \"Usadas\"");
                    table.ForeignKey(
                        name: "FK_cotas_itens_agendamento_ItemId",
                        column: x => x.ItemId,
                        principalTable: "itens_agendamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "solicitacoes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Municipio = table.Column<string>(type: "text", nullable: false),
                    Prioridade = table.Column<int>(type: "integer", nullable: false),
                    Justificativa = table.Column<string>(type: "text", nullable: false),
                    DadosClinicos = table.Column<string>(type: "text", nullable: false),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    Motivo = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_solicitacoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_solicitacoes_itens_agendamento_ItemId",
                        column: x => x.ItemId,
                        principalTable: "itens_agendamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_solicitacoes_pacientes_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "pacientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vagas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Horario = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Ocupada = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vagas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_vagas_agendas_AgendaId",
                        column: x => x.AgendaId,
                        principalTable: "agendas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "entradas_fila",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SolicitacaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Municipio = table.Column<string>(type: "text", nullable: false),
                    Prioridade = table.Column<int>(type: "integer", nullable: false),
                    AutorizadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Ordem = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_entradas_fila", x => x.Id);
                    table.ForeignKey(
                        name: "FK_entradas_fila_itens_agendamento_ItemId",
                        column: x => x.ItemId,
                        principalTable: "itens_agendamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_entradas_fila_solicitacoes_SolicitacaoId",
                        column: x => x.SolicitacaoId,
                        principalTable: "solicitacoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "historico_estado",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SolicitacaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    Autor = table.Column<string>(type: "text", nullable: false),
                    Instante = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Motivo = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_historico_estado", x => x.Id);
                    table.ForeignKey(
                        name: "FK_historico_estado_solicitacoes_SolicitacaoId",
                        column: x => x.SolicitacaoId,
                        principalTable: "solicitacoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "agendamentos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SolicitacaoId = table.Column<Guid>(type: "uuid", nullable: false),
                    VagaId = table.Column<Guid>(type: "uuid", nullable: false),
                    CotaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agendamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_agendamentos_cotas_CotaId",
                        column: x => x.CotaId,
                        principalTable: "cotas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_agendamentos_solicitacoes_SolicitacaoId",
                        column: x => x.SolicitacaoId,
                        principalTable: "solicitacoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_agendamentos_vagas_VagaId",
                        column: x => x.VagaId,
                        principalTable: "vagas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "atendimentos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Compareceu = table.Column<bool>(type: "boolean", nullable: false),
                    Instante = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_atendimentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_atendimentos_agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalTable: "agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "outbox_sync",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Operacao = table.Column<string>(type: "text", nullable: false),
                    Inicial = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Proxima = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Falhas = table.Column<int>(type: "integer", nullable: false),
                    Enviado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_sync", x => x.Id);
                    table.ForeignKey(
                        name: "FK_outbox_sync_agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalTable: "agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agendamentos_CotaId",
                table: "agendamentos",
                column: "CotaId");

            migrationBuilder.CreateIndex(
                name: "IX_agendamentos_SolicitacaoId",
                table: "agendamentos",
                column: "SolicitacaoId",
                unique: true,
                filter: "\"Situacao\" <> 1");

            migrationBuilder.CreateIndex(
                name: "IX_agendamentos_VagaId",
                table: "agendamentos",
                column: "VagaId",
                unique: true,
                filter: "\"Situacao\" <> 1");

            migrationBuilder.CreateIndex(
                name: "IX_agendas_ItemId_Competencia_Unidade",
                table: "agendas",
                columns: new[] { "ItemId", "Competencia", "Unidade" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_atendimentos_AgendamentoId",
                table: "atendimentos",
                column: "AgendamentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cotas_ItemId_Competencia_Geres_Municipio",
                table: "cotas",
                columns: new[] { "ItemId", "Competencia", "Geres", "Municipio" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_entradas_fila_ItemId",
                table: "entradas_fila",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_entradas_fila_Municipio_ItemId_Ativa",
                table: "entradas_fila",
                columns: new[] { "Municipio", "ItemId", "Ativa" });

            migrationBuilder.CreateIndex(
                name: "IX_entradas_fila_SolicitacaoId",
                table: "entradas_fila",
                column: "SolicitacaoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_historico_estado_SolicitacaoId",
                table: "historico_estado",
                column: "SolicitacaoId");

            migrationBuilder.CreateIndex(
                name: "IX_indicadores_ItemId_Unidade_Geres",
                table: "indicadores",
                columns: new[] { "ItemId", "Unidade", "Geres" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outbox_sync_AgendamentoId",
                table: "outbox_sync",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_pacientes_Codigo",
                table: "pacientes",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_solicitacoes_ItemId",
                table: "solicitacoes",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_solicitacoes_PacienteId",
                table: "solicitacoes",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_usuarios_Login",
                table: "usuarios",
                column: "Login",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vagas_AgendaId_Horario",
                table: "vagas",
                columns: new[] { "AgendaId", "Horario" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "atendimentos");

            migrationBuilder.DropTable(
                name: "auditoria");

            migrationBuilder.DropTable(
                name: "cargas");

            migrationBuilder.DropTable(
                name: "entradas_fila");

            migrationBuilder.DropTable(
                name: "historico_estado");

            migrationBuilder.DropTable(
                name: "indicadores");

            migrationBuilder.DropTable(
                name: "outbox_sync");

            migrationBuilder.DropTable(
                name: "usuarios");

            migrationBuilder.DropTable(
                name: "agendamentos");

            migrationBuilder.DropTable(
                name: "cotas");

            migrationBuilder.DropTable(
                name: "solicitacoes");

            migrationBuilder.DropTable(
                name: "vagas");

            migrationBuilder.DropTable(
                name: "pacientes");

            migrationBuilder.DropTable(
                name: "agendas");

            migrationBuilder.DropTable(
                name: "itens_agendamento");
        }
    }
}

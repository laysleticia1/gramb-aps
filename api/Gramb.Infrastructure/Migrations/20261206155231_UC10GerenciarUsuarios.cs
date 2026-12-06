using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gramb.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UC10GerenciarUsuarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Ativo",
                table: "usuarios",
                type: "boolean",
                nullable: false,
                defaultValue: true); // usuários existentes continuam ativos

            migrationBuilder.AddColumn<string>(
                name: "Nome",
                table: "usuarios",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("UPDATE usuarios SET \"Nome\" = \"Login\" WHERE \"Nome\" = '';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Ativo",
                table: "usuarios");

            migrationBuilder.DropColumn(
                name: "Nome",
                table: "usuarios");
        }
    }
}

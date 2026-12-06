using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gramb.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UC19LiberarCotas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "QuantidadeProposta",
                table: "cotas",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "QuantidadeProposta",
                table: "cotas");
        }
    }
}

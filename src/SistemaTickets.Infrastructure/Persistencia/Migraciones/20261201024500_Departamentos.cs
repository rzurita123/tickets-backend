using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaTickets.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Departamentos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Localidades_Nombre",
                table: "Localidades");

            migrationBuilder.AddColumn<int>(
                name: "DepartamentoId",
                table: "Localidades",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Orden",
                table: "Localidades",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "Departamentos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Numero = table.Column<int>(type: "int", nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departamentos", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Localidades_DepartamentoId_Nombre",
                table: "Localidades",
                columns: new[] { "DepartamentoId", "Nombre" },
                unique: true,
                filter: "[DepartamentoId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Departamentos_Numero",
                table: "Departamentos",
                column: "Numero",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Localidades_Departamentos_DepartamentoId",
                table: "Localidades",
                column: "DepartamentoId",
                principalTable: "Departamentos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Localidades_Departamentos_DepartamentoId",
                table: "Localidades");

            migrationBuilder.DropTable(
                name: "Departamentos");

            migrationBuilder.DropIndex(
                name: "IX_Localidades_DepartamentoId_Nombre",
                table: "Localidades");

            migrationBuilder.DropColumn(
                name: "DepartamentoId",
                table: "Localidades");

            migrationBuilder.DropColumn(
                name: "Orden",
                table: "Localidades");

            migrationBuilder.CreateIndex(
                name: "IX_Localidades_Nombre",
                table: "Localidades",
                column: "Nombre",
                unique: true);
        }
    }
}

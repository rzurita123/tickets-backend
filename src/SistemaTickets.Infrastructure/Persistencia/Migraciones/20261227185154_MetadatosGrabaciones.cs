using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaTickets.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class MetadatosGrabaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Grabaciones",
                columns: table => new
                {
                    Origen = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    GrabacionId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    FechaHora = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Interno = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Telefono = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Etiqueta = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DuracionSegundos = table.Column<double>(type: "float", nullable: false),
                    ActualizadaUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Grabaciones", x => new { x.Origen, x.GrabacionId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Grabaciones_Origen_FechaHora",
                table: "Grabaciones",
                columns: new[] { "Origen", "FechaHora" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Grabaciones");
        }
    }
}

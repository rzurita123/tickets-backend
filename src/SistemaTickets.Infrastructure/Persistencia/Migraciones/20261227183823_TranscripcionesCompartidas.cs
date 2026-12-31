using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaTickets.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TranscripcionesCompartidas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Transcripciones",
                columns: table => new
                {
                    Origen = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    GrabacionId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SolicitadaPorId = table.Column<int>(type: "int", nullable: false),
                    FechaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Modelo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Idioma = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Texto = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DuracionAudioSegundos = table.Column<double>(type: "float", nullable: false),
                    TiempoProcesamientoSegundos = table.Column<double>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Transcripciones", x => new { x.Origen, x.GrabacionId });
                    table.ForeignKey(
                        name: "FK_Transcripciones_Usuarios_SolicitadaPorId",
                        column: x => x.SolicitadaPorId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Transcripciones_SolicitadaPorId",
                table: "Transcripciones",
                column: "SolicitadaPorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Transcripciones");
        }
    }
}

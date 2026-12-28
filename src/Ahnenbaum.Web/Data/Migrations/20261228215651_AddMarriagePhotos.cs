using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ahnenbaum.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261228215651_AddMarriagePhotos : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MarriagePhotos",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                MarriageId = table.Column<int>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                Position = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MarriagePhotos", x => x.Id);
                table.ForeignKey(
                    name: "FK_MarriagePhotos_Marriages_MarriageId",
                    column: x => x.MarriageId,
                    principalTable: "Marriages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MarriagePhotos_MarriageId_UpdatedAt",
            table: "MarriagePhotos",
            columns: new[] { "MarriageId", "UpdatedAt" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MarriagePhotos");
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ahnenbaum.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261221154430_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "People",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                FirstName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                LastName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                BirthName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                Sex = table.Column<int>(type: "INTEGER", nullable: false),
                BirthDate = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                BirthPlace = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                DeathDate = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                DeathPlace = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                Notes = table.Column<string>(type: "TEXT", nullable: true),
                FatherId = table.Column<int>(type: "INTEGER", nullable: true),
                MotherId = table.Column<int>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_People", x => x.Id);
                table.ForeignKey(
                    name: "FK_People_People_FatherId",
                    column: x => x.FatherId,
                    principalTable: "People",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_People_People_MotherId",
                    column: x => x.MotherId,
                    principalTable: "People",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_People_FatherId",
            table: "People",
            column: "FatherId");

        migrationBuilder.CreateIndex(
            name: "IX_People_MotherId",
            table: "People",
            column: "MotherId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "People");
    }
}

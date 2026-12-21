using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ahnenbaum.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261221154433_AddMarriages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Marriages",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Person1Id = table.Column<int>(type: "INTEGER", nullable: false),
                Person2Id = table.Column<int>(type: "INTEGER", nullable: false),
                Date = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Place = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                Divorced = table.Column<bool>(type: "INTEGER", nullable: false),
                DivorceDate = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Marriages", x => x.Id);
                table.ForeignKey(
                    name: "FK_Marriages_People_Person1Id",
                    column: x => x.Person1Id,
                    principalTable: "People",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Marriages_People_Person2Id",
                    column: x => x.Person2Id,
                    principalTable: "People",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Marriages_Person1Id",
            table: "Marriages",
            column: "Person1Id");

        migrationBuilder.CreateIndex(
            name: "IX_Marriages_Person2Id",
            table: "Marriages",
            column: "Person2Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Marriages");
    }
}

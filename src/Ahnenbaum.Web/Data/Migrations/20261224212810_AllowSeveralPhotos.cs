using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ahnenbaum.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261224212810_AllowSeveralPhotos : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropPrimaryKey(
            name: "PK_Photos",
            table: "Photos");

        migrationBuilder.AddColumn<int>(
            name: "Id",
            table: "Photos",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0)
            .Annotation("Sqlite:Autoincrement", true);

        migrationBuilder.AddColumn<int>(
            name: "Position",
            table: "Photos",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddPrimaryKey(
            name: "PK_Photos",
            table: "Photos",
            column: "Id");

        migrationBuilder.CreateIndex(
            name: "IX_Photos_PersonId_UpdatedAt",
            table: "Photos",
            columns: new[] { "PersonId", "UpdatedAt" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropPrimaryKey(
            name: "PK_Photos",
            table: "Photos");

        migrationBuilder.DropIndex(
            name: "IX_Photos_PersonId_UpdatedAt",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "Id",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "Position",
            table: "Photos");

        migrationBuilder.AddPrimaryKey(
            name: "PK_Photos",
            table: "Photos",
            column: "PersonId");
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ahnenbaum.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261231214009_AddPhotoFileNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "FileName",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FileName",
            table: "MarriagePhotos",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "FileName",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "FileName",
            table: "MarriagePhotos");
    }
}

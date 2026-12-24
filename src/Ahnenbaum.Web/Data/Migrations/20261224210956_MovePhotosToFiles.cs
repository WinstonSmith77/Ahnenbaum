using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ahnenbaum.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261224210956_MovePhotosToFiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Data",
            table: "Photos");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(
            name: "Data",
            table: "Photos",
            type: "BLOB",
            nullable: false,
            defaultValue: new byte[0]);
    }
}

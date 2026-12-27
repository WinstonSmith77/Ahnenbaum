using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ahnenbaum.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261227174641_AddCertainty : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Certainty_BirthDate",
            table: "People",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "Certainty_BirthName",
            table: "People",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "Certainty_BirthPlace",
            table: "People",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "Certainty_DeathDate",
            table: "People",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "Certainty_DeathPlace",
            table: "People",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "Certainty_LastName",
            table: "People",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "Certainty_Sex",
            table: "People",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "FirstNameCertainties",
            table: "People",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Certainty_BirthDate",
            table: "People");

        migrationBuilder.DropColumn(
            name: "Certainty_BirthName",
            table: "People");

        migrationBuilder.DropColumn(
            name: "Certainty_BirthPlace",
            table: "People");

        migrationBuilder.DropColumn(
            name: "Certainty_DeathDate",
            table: "People");

        migrationBuilder.DropColumn(
            name: "Certainty_DeathPlace",
            table: "People");

        migrationBuilder.DropColumn(
            name: "Certainty_LastName",
            table: "People");

        migrationBuilder.DropColumn(
            name: "Certainty_Sex",
            table: "People");

        migrationBuilder.DropColumn(
            name: "FirstNameCertainties",
            table: "People");
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ahnenbaum.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261223180423_AddFirstNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "FirstNames",
            table: "People",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");

        // Split the names people already have at the spaces, before the old column is dropped: Johann Georg becomes ["Johann","Georg"].
        // The inner replacements turn tabs and line breaks into spaces, and several spaces into one.
        migrationBuilder.Sql("""
            UPDATE "People" SET "FirstNames" = '[' || replace(json_quote(
                replace(replace(replace(
                    trim(replace(replace(replace("FirstName", char(9), ' '), char(10), ' '), char(13), ' ')),
                    ' ', ' ' || char(1)), char(1) || ' ', ''), char(1), '')
                ), ' ', '","') || ']';
            """);

        migrationBuilder.DropColumn(
            name: "FirstName",
            table: "People");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "FirstName",
            table: "People",
            type: "TEXT",
            maxLength: 200,
            nullable: false,
            defaultValue: "");

        migrationBuilder.Sql("""
            UPDATE "People" SET "FirstName" = coalesce(
                (SELECT group_concat("value", ' ') FROM (SELECT "value" FROM json_each("People"."FirstNames") ORDER BY "key")), '');
            """);

        migrationBuilder.DropColumn(
            name: "FirstNames",
            table: "People");
    }
}

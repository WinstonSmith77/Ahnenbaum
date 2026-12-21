using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ahnenbaum.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261221160403_AddLastNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LastNames",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "NOCASE")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LastNames", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LastNames_Name",
            table: "LastNames",
            column: "Name",
            unique: true);

        migrationBuilder.AddColumn<int>(
            name: "LastNameId",
            table: "People",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "BirthNameId",
            table: "People",
            type: "INTEGER",
            nullable: true);

        // Move the names people already have into the new table, before the old columns are dropped.
        // Names that differ only in case become one entry (the column ignores case).
        migrationBuilder.Sql("""
            INSERT OR IGNORE INTO "LastNames" ("Name")
            SELECT "Name" FROM (
                SELECT trim("LastName") AS "Name", "Id" FROM "People"
                UNION ALL
                SELECT trim("BirthName"), "Id" FROM "People")
            WHERE "Name" IS NOT NULL AND "Name" <> ''
            ORDER BY "Id";
            """);
        migrationBuilder.Sql("""
            UPDATE "People" SET
                "LastNameId" = (SELECT "Id" FROM "LastNames" WHERE "Name" = trim("People"."LastName")),
                "BirthNameId" = (SELECT "Id" FROM "LastNames" WHERE "Name" = trim("People"."BirthName"));
            """);

        migrationBuilder.DropColumn(
            name: "LastName",
            table: "People");

        migrationBuilder.DropColumn(
            name: "BirthName",
            table: "People");

        migrationBuilder.CreateIndex(
            name: "IX_People_BirthNameId",
            table: "People",
            column: "BirthNameId");

        migrationBuilder.CreateIndex(
            name: "IX_People_LastNameId",
            table: "People",
            column: "LastNameId");

        migrationBuilder.AddForeignKey(
            name: "FK_People_LastNames_BirthNameId",
            table: "People",
            column: "BirthNameId",
            principalTable: "LastNames",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_People_LastNames_LastNameId",
            table: "People",
            column: "LastNameId",
            principalTable: "LastNames",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "LastName",
            table: "People",
            type: "TEXT",
            maxLength: 200,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "BirthName",
            table: "People",
            type: "TEXT",
            maxLength: 200,
            nullable: true);

        // Copy the names back into the people before the table goes.
        migrationBuilder.Sql("""
            UPDATE "People" SET
                "LastName" = coalesce((SELECT "Name" FROM "LastNames" WHERE "Id" = "People"."LastNameId"), ''),
                "BirthName" = (SELECT "Name" FROM "LastNames" WHERE "Id" = "People"."BirthNameId");
            """);

        // SQLite rebuilds the People table only after the LastNames table is dropped, so unlink the names first.
        migrationBuilder.Sql("""UPDATE "People" SET "LastNameId" = NULL, "BirthNameId" = NULL;""");

        migrationBuilder.DropForeignKey(
            name: "FK_People_LastNames_BirthNameId",
            table: "People");

        migrationBuilder.DropForeignKey(
            name: "FK_People_LastNames_LastNameId",
            table: "People");

        migrationBuilder.DropIndex(
            name: "IX_People_BirthNameId",
            table: "People");

        migrationBuilder.DropIndex(
            name: "IX_People_LastNameId",
            table: "People");

        migrationBuilder.DropColumn(
            name: "BirthNameId",
            table: "People");

        migrationBuilder.DropColumn(
            name: "LastNameId",
            table: "People");

        migrationBuilder.DropTable(
            name: "LastNames");
    }
}

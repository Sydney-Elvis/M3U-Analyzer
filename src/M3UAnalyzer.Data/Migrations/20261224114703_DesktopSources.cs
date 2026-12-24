using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace M3UAnalyzer.Data.Migrations
{
    /// <inheritdoc />
    public partial class DesktopSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProtectedSecret",
                table: "Sources");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Sources",
                type: "TEXT",
                maxLength: 100,
                nullable: false,
                collation: "NOCASE",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldMaxLength: 100);

            migrationBuilder.AddColumn<DateTime>(
                name: "AccountExpiresUtc",
                table: "Snapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AccountMaxConnections",
                table: "Snapshots",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccountStatus",
                table: "Snapshots",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sources_Name",
                table: "Sources",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sources_Name",
                table: "Sources");

            migrationBuilder.DropColumn(
                name: "AccountExpiresUtc",
                table: "Snapshots");

            migrationBuilder.DropColumn(
                name: "AccountMaxConnections",
                table: "Snapshots");

            migrationBuilder.DropColumn(
                name: "AccountStatus",
                table: "Snapshots");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Sources",
                type: "TEXT",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldMaxLength: 100,
                oldCollation: "NOCASE");

            migrationBuilder.AddColumn<string>(
                name: "ProtectedSecret",
                table: "Sources",
                type: "TEXT",
                nullable: true);
        }
    }
}

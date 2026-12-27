using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace M3UAnalyzer.Data.Migrations
{
    /// <inheritdoc />
    public partial class MatchDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MatchDecisions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SourceAId = table.Column<string>(type: "TEXT", maxLength: 36, nullable: false),
                    SourceBId = table.Column<string>(type: "TEXT", maxLength: 36, nullable: false),
                    KeyA = table.Column<string>(type: "TEXT", nullable: false),
                    KeyB = table.Column<string>(type: "TEXT", nullable: false),
                    Confirmed = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchDecisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MatchDecisions_Sources_SourceAId",
                        column: x => x.SourceAId,
                        principalTable: "Sources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MatchDecisions_Sources_SourceBId",
                        column: x => x.SourceBId,
                        principalTable: "Sources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MatchDecisions_SourceAId_SourceBId",
                table: "MatchDecisions",
                columns: new[] { "SourceAId", "SourceBId" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchDecisions_SourceBId",
                table: "MatchDecisions",
                column: "SourceBId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MatchDecisions");
        }
    }
}

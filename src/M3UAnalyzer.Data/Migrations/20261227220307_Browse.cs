using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace M3UAnalyzer.Data.Migrations
{
    /// <inheritdoc />
    public partial class Browse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE VIRTUAL TABLE ItemSearch USING fts5(Title, TvgName, Groups, BaseKey, tokenize='unicode61 remove_diacritics 2');");

            migrationBuilder.CreateTable(
                name: "ItemDerived",
                columns: table => new
                {
                    ItemId = table.Column<long>(type: "INTEGER", nullable: false),
                    SnapshotId = table.Column<string>(type: "TEXT", maxLength: 36, nullable: false),
                    RulesVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    BaseKey = table.Column<string>(type: "TEXT", nullable: false),
                    Prefix = table.Column<string>(type: "TEXT", maxLength: 8, nullable: true),
                    Quality = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    TimeShiftHours = table.Column<int>(type: "INTEGER", nullable: true),
                    Feed = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    RegionTags = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemDerived", x => x.ItemId);
                    table.ForeignKey(
                        name: "FK_ItemDerived_Items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Items_SnapshotId_Ordinal",
                table: "Items",
                columns: new[] { "SnapshotId", "Ordinal" });

            migrationBuilder.CreateIndex(
                name: "IX_ItemDerived_SnapshotId_Quality",
                table: "ItemDerived",
                columns: new[] { "SnapshotId", "Quality" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE ItemSearch;");

            migrationBuilder.DropTable(
                name: "ItemDerived");

            migrationBuilder.DropIndex(
                name: "IX_Items_SnapshotId_Ordinal",
                table: "Items");
        }
    }
}

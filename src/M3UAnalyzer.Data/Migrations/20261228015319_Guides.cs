using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace M3UAnalyzer.Data.Migrations
{
    /// <inheritdoc />
    public partial class Guides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Guides",
                columns: table => new
                {
                    SnapshotId = table.Column<string>(type: "TEXT", maxLength: 36, nullable: false),
                    ReadUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Bytes = table.Column<long>(type: "INTEGER", nullable: false),
                    RawChannels = table.Column<int>(type: "INTEGER", nullable: false),
                    ParsedChannels = table.Column<int>(type: "INTEGER", nullable: false),
                    RawProgrammes = table.Column<int>(type: "INTEGER", nullable: false),
                    ParsedProgrammes = table.Column<int>(type: "INTEGER", nullable: false),
                    UnusableProgrammes = table.Column<int>(type: "INTEGER", nullable: false),
                    Truncated = table.Column<bool>(type: "INTEGER", nullable: false),
                    FingerprintVersion = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Guides", x => x.SnapshotId);
                    table.ForeignKey(
                        name: "FK_Guides_Snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "Snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GuideChannels",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SnapshotId = table.Column<string>(type: "TEXT", maxLength: 36, nullable: false),
                    XmltvChannelId = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    IsDeclared = table.Column<bool>(type: "INTEGER", nullable: false),
                    Programmes = table.Column<byte[]>(type: "BLOB", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuideChannels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GuideChannels_Guides_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "Guides",
                        principalColumn: "SnapshotId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GuideLinks",
                columns: table => new
                {
                    ItemId = table.Column<long>(type: "INTEGER", nullable: false),
                    GuideChannelId = table.Column<long>(type: "INTEGER", nullable: false),
                    Rule = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Approximate = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuideLinks", x => x.ItemId);
                    table.ForeignKey(
                        name: "FK_GuideLinks_GuideChannels_GuideChannelId",
                        column: x => x.GuideChannelId,
                        principalTable: "GuideChannels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GuideLinks_Items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GuideChannels_SnapshotId",
                table: "GuideChannels",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_GuideLinks_GuideChannelId",
                table: "GuideLinks",
                column: "GuideChannelId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GuideLinks");

            migrationBuilder.DropTable(
                name: "GuideChannels");

            migrationBuilder.DropTable(
                name: "Guides");
        }
    }
}

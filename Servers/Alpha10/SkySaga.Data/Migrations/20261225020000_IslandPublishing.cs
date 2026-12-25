using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkySaga.Data.Migrations
{
    /// <inheritdoc />
    public partial class IslandPublishing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "published_of",
                table: "worlds",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "island_id",
                table: "inventory_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "island_id",
                table: "character_mails",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "island_engagements",
                columns: table => new
                {
                    world_id = table.Column<Guid>(type: "uuid", nullable: false),
                    character_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rewarded = table.Column<bool>(type: "boolean", nullable: false),
                    engaged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_island_engagements", x => new { x.world_id, x.character_id });
                    table.ForeignKey(
                        name: "fk_island_engagements_characters_character_id",
                        column: x => x.character_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_island_engagements_worlds_world_id",
                        column: x => x.world_id,
                        principalTable: "worlds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "island_favourites",
                columns: table => new
                {
                    character_id = table.Column<Guid>(type: "uuid", nullable: false),
                    world_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_island_favourites", x => new { x.character_id, x.world_id });
                    table.ForeignKey(
                        name: "fk_island_favourites_characters_character_id",
                        column: x => x.character_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_island_favourites_worlds_world_id",
                        column: x => x.world_id,
                        principalTable: "worlds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "island_likes",
                columns: table => new
                {
                    world_id = table.Column<Guid>(type: "uuid", nullable: false),
                    character_id = table.Column<Guid>(type: "uuid", nullable: false),
                    liked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    liked = table.Column<bool>(type: "boolean", nullable: false),
                    counted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_island_likes", x => new { x.world_id, x.character_id });
                    table.ForeignKey(
                        name: "fk_island_likes_characters_character_id",
                        column: x => x.character_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_island_likes_worlds_world_id",
                        column: x => x.world_id,
                        principalTable: "worlds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "island_visits",
                columns: table => new
                {
                    world_id = table.Column<Guid>(type: "uuid", nullable: false),
                    character_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    visited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_island_visits", x => new { x.world_id, x.character_id, x.day });
                    table.ForeignKey(
                        name: "fk_island_visits_characters_character_id",
                        column: x => x.character_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_island_visits_worlds_world_id",
                        column: x => x.world_id,
                        principalTable: "worlds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "published_islands",
                columns: table => new
                {
                    world_id = table.Column<Guid>(type: "uuid", nullable: false),
                    copy_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    activity = table.Column<short>(type: "smallint", nullable: false),
                    tags = table.Column<long[]>(type: "bigint[]", nullable: false),
                    photos = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    publish_id = table.Column<int>(type: "integer", nullable: false),
                    first_published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    promotions = table.Column<int>(type: "integer", nullable: false),
                    reward_stage = table.Column<int>(type: "integer", nullable: false),
                    reward_progress = table.Column<int>(type: "integer", nullable: false),
                    unseen_visits = table.Column<int>(type: "integer", nullable: false),
                    unseen_likes = table.Column<int>(type: "integer", nullable: false),
                    featured = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_published_islands", x => x.world_id);
                    table.ForeignKey(
                        name: "fk_published_islands_worlds_world_id",
                        column: x => x.world_id,
                        principalTable: "worlds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_worlds_published_of",
                table: "worlds",
                column: "published_of");

            migrationBuilder.CreateIndex(
                name: "ix_island_engagements_character_id",
                table: "island_engagements",
                column: "character_id");

            migrationBuilder.CreateIndex(
                name: "ix_island_favourites_world_id",
                table: "island_favourites",
                column: "world_id");

            migrationBuilder.CreateIndex(
                name: "ix_island_likes_character_id",
                table: "island_likes",
                column: "character_id");

            migrationBuilder.CreateIndex(
                name: "ix_island_visits_character_id",
                table: "island_visits",
                column: "character_id");

            migrationBuilder.CreateIndex(
                name: "ix_island_visits_world_id_visited_at",
                table: "island_visits",
                columns: new[] { "world_id", "visited_at" });

            migrationBuilder.CreateIndex(
                name: "ix_published_islands_copy_id",
                table: "published_islands",
                column: "copy_id");

            migrationBuilder.AddForeignKey(
                name: "fk_worlds_worlds_published_of",
                table: "worlds",
                column: "published_of",
                principalTable: "worlds",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_worlds_worlds_published_of",
                table: "worlds");

            migrationBuilder.DropTable(
                name: "island_engagements");

            migrationBuilder.DropTable(
                name: "island_favourites");

            migrationBuilder.DropTable(
                name: "island_likes");

            migrationBuilder.DropTable(
                name: "island_visits");

            migrationBuilder.DropTable(
                name: "published_islands");

            migrationBuilder.DropIndex(
                name: "ix_worlds_published_of",
                table: "worlds");

            migrationBuilder.DropColumn(
                name: "published_of",
                table: "worlds");

            migrationBuilder.DropColumn(
                name: "island_id",
                table: "inventory_items");

            migrationBuilder.DropColumn(
                name: "island_id",
                table: "character_mails");
        }
    }
}

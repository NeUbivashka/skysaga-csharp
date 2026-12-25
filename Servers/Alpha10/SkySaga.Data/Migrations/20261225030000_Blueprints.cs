using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkySaga.Data.Migrations
{
    /// <inheritdoc />
    public partial class Blueprints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "blueprint_drafts",
                columns: table => new
                {
                    world_id = table.Column<Guid>(type: "uuid", nullable: false),
                    blueprint_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    photos = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    tags = table.Column<long[]>(type: "bigint[]", nullable: false),
                    allow_generic_props = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blueprint_drafts", x => x.world_id);
                    table.ForeignKey(
                        name: "fk_blueprint_drafts_worlds_world_id",
                        column: x => x.world_id,
                        principalTable: "worlds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "blueprints",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    draft_world_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creator_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    photos = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    tags = table.Column<long[]>(type: "bigint[]", nullable: false),
                    allow_generic_props = table.Column<bool>(type: "boolean", nullable: false),
                    voxel_type_count = table.Column<int>(type: "integer", nullable: false),
                    voxel_count = table.Column<int>(type: "integer", nullable: false),
                    prop_type_count = table.Column<int>(type: "integer", nullable: false),
                    prop_count = table.Column<int>(type: "integer", nullable: false),
                    size_x = table.Column<int>(type: "integer", nullable: false),
                    size_y = table.Column<int>(type: "integer", nullable: false),
                    size_z = table.Column<int>(type: "integer", nullable: false),
                    origin_x = table.Column<int>(type: "integer", nullable: false),
                    origin_y = table.Column<int>(type: "integer", nullable: false),
                    origin_z = table.Column<int>(type: "integer", nullable: false),
                    retail_cost = table.Column<int>(type: "integer", nullable: false),
                    submission_cost = table.Column<int>(type: "integer", nullable: false),
                    commission = table.Column<int>(type: "integer", nullable: false),
                    sales = table.Column<int>(type: "integer", nullable: false),
                    unclaimed_sales = table.Column<int>(type: "integer", nullable: false),
                    listed = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blueprints", x => x.id);
                    table.ForeignKey(
                        name: "fk_blueprints_characters_creator_id",
                        column: x => x.creator_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_blueprints_worlds_draft_world_id",
                        column: x => x.draft_world_id,
                        principalTable: "worlds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "blueprint_likes",
                columns: table => new
                {
                    blueprint_id = table.Column<Guid>(type: "uuid", nullable: false),
                    character_id = table.Column<Guid>(type: "uuid", nullable: false),
                    liked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blueprint_likes", x => new { x.blueprint_id, x.character_id });
                    table.ForeignKey(
                        name: "fk_blueprint_likes_blueprints_blueprint_id",
                        column: x => x.blueprint_id,
                        principalTable: "blueprints",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_blueprint_likes_characters_character_id",
                        column: x => x.character_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_blueprint_likes_character_id",
                table: "blueprint_likes",
                column: "character_id");

            migrationBuilder.CreateIndex(
                name: "ix_blueprints_creator_id_created_at",
                table: "blueprints",
                columns: new[] { "creator_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_blueprints_draft_world_id",
                table: "blueprints",
                column: "draft_world_id");

            migrationBuilder.CreateIndex(
                name: "ix_blueprints_listed_created_at",
                table: "blueprints",
                columns: new[] { "listed", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "blueprint_drafts");

            migrationBuilder.DropTable(
                name: "blueprint_likes");

            migrationBuilder.DropTable(
                name: "blueprints");
        }
    }
}

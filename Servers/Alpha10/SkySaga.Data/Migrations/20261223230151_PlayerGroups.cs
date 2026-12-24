using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkySaga.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlayerGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "player_groups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    leader_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_player_groups", x => x.id);
                    table.ForeignKey(
                        name: "fk_player_groups_characters_leader_id",
                        column: x => x.leader_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "player_group_invites",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_player_group_invites", x => x.id);
                    table.ForeignKey(
                        name: "fk_player_group_invites_characters_recipient_id",
                        column: x => x.recipient_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_player_group_invites_player_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "player_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "player_group_members",
                columns: table => new
                {
                    character_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_player_group_members", x => x.character_id);
                    table.ForeignKey(
                        name: "fk_player_group_members_characters_character_id",
                        column: x => x.character_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_player_group_members_player_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "player_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_player_group_invites_group_id_recipient_id",
                table: "player_group_invites",
                columns: new[] { "group_id", "recipient_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_player_group_invites_recipient_id",
                table: "player_group_invites",
                column: "recipient_id");

            migrationBuilder.CreateIndex(
                name: "ix_player_group_members_group_id",
                table: "player_group_members",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "ix_player_groups_leader_id",
                table: "player_groups",
                column: "leader_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "player_group_invites");

            migrationBuilder.DropTable(
                name: "player_group_members");

            migrationBuilder.DropTable(
                name: "player_groups");
        }
    }
}

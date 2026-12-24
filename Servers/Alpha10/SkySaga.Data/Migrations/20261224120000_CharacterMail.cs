using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkySaga.Data.Migrations
{
    /// <inheritdoc />
    public partial class CharacterMail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "mailbox_placed",
                table: "worlds",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "character_mails",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    character_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    message = table.Column<string>(type: "text", nullable: false),
                    sender = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    localised = table.Column<bool>(type: "boolean", nullable: false),
                    read = table.Column<bool>(type: "boolean", nullable: false),
                    auto_open = table.Column<bool>(type: "boolean", nullable: false),
                    auto_delete = table.Column<bool>(type: "boolean", nullable: false),
                    reward_type = table.Column<short>(type: "smallint", nullable: true),
                    boost_status = table.Column<short>(type: "smallint", nullable: false),
                    boost_cost = table.Column<long>(type: "bigint", nullable: false),
                    force_boost = table.Column<bool>(type: "boolean", nullable: false),
                    job_challenge = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    reward_count = table.Column<short>(type: "smallint", nullable: false),
                    slots = table.Column<short>(type: "smallint", nullable: false),
                    items = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_character_mails", x => x.id);
                    table.ForeignKey(
                        name: "fk_character_mails_characters_character_id",
                        column: x => x.character_id,
                        principalTable: "characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_character_mails_character_id",
                table: "character_mails",
                column: "character_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "character_mails");

            migrationBuilder.DropColumn(
                name: "mailbox_placed",
                table: "worlds");
        }
    }
}

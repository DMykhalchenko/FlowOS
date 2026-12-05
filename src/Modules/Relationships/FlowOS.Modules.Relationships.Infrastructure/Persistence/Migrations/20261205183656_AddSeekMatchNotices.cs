// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSeekMatchNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "seek_match_notices",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seek_match_notices", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "seek_match_notice_items",
                schema: "relationships",
                columns: table => new
                {
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    notice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slot_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_seek_match_notice_items", x => new { x.notice_id, x.offer_id });
                    table.ForeignKey(
                        name: "FK_seek_match_notice_items_seek_match_notices_notice_id",
                        column: x => x.notice_id,
                        principalSchema: "relationships",
                        principalTable: "seek_match_notices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_seek_match_notices_student_notified",
                schema: "relationships",
                table: "seek_match_notices",
                columns: new[] { "student_actor_id", "notified_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "seek_match_notice_items",
                schema: "relationships");

            migrationBuilder.DropTable(
                name: "seek_match_notices",
                schema: "relationships");
        }
    }
}

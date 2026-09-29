// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Compliance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformContactDisclosures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "platform_contact_disclosures",
                schema: "compliance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    viewer_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    disclosed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_contact_disclosures", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_platform_contact_disclosures_viewer_disclosed",
                schema: "compliance",
                table: "platform_contact_disclosures",
                columns: new[] { "viewer_actor_id", "disclosed_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "platform_contact_disclosures",
                schema: "compliance");
        }
    }
}

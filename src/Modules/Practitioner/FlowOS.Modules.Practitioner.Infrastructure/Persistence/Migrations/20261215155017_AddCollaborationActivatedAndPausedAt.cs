// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCollaborationActivatedAndPausedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "activated_at",
                schema: "practitioner",
                table: "studio_collaborations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paused_at",
                schema: "practitioner",
                table: "studio_collaborations",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "activated_at",
                schema: "practitioner",
                table: "studio_collaborations");

            migrationBuilder.DropColumn(
                name: "paused_at",
                schema: "practitioner",
                table: "studio_collaborations");
        }
    }
}

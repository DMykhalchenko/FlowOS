// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCollaborationInvitedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing rows predate this column and backfill to the migration's own run time — an
            // approximation, not a lost fact recovered (StudioCollaboration.InvitedAt carries the note).
            // A SQL default (not a static C# defaultValue) so the backfill is "now" at apply time, not
            // a fixed instant baked into the migration.
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "invited_at",
                schema: "practitioner",
                table: "studio_collaborations",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "invited_at",
                schema: "practitioner",
                table: "studio_collaborations");
        }
    }
}

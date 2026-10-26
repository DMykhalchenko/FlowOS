// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConversionLeadSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "schedule_moved_at_utc",
                schema: "platform",
                table: "conversion_leads",
                type: "timestamp with time zone",
                nullable: true);

            // DEC-323 (#7588): the contact is kept only for an open lead. A lead closed before this change (Dismissed was
            // the only closed state then) still holds the one it was captured with; ConversionLead.Close clears it from now on.
            migrationBuilder.Sql(
                "UPDATE platform.conversion_leads SET contact = NULL WHERE status = 'Dismissed' AND contact IS NOT NULL;");
        }

        // The anonymised contacts are not restored: that is the point of anonymising them.
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "schedule_moved_at_utc",
                schema: "platform",
                table: "conversion_leads");
        }
    }
}

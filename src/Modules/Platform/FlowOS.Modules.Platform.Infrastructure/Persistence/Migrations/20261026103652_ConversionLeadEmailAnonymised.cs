// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConversionLeadEmailAnonymised : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-323 (#7588 3/3, owner 2026-10-26): a closed lead holds no contact, and for a lead from the earlier form the
            // contact is its e-mail address. ConversionLead.Close clears it from now on; this blanks the ones closed before.
            // Dismissed and SpaceCreated are the closed states (Answered, BookingShown and Unanswered are open).
            migrationBuilder.Sql(
                "UPDATE platform.conversion_leads SET email = NULL WHERE status IN ('Dismissed', 'SpaceCreated') AND email IS NOT NULL;");
        }

        // The anonymised addresses are not restored: that is the point of anonymising them.
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}

// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConversionLeadNameAnonymised : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-323 (#7588, owner 2026-10-26): a lead from the earlier form (no Role) holds a person's name in space_name.
            // ConversionLead.Close blanks it from now on, with the e-mail; this blanks the ones closed before. A lead with a Role
            // is from the board's form: its name is a space's, and stays. Dismissed and SpaceCreated are the closed states.
            migrationBuilder.Sql(
                "UPDATE platform.conversion_leads SET space_name = '' WHERE status IN ('Dismissed', 'SpaceCreated') AND role IS NULL AND space_name <> '';");
        }

        // The anonymised names are not restored: that is the point of anonymising them.
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}

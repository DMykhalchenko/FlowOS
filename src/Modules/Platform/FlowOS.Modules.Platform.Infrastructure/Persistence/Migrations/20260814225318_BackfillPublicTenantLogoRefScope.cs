// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillPublicTenantLogoRefScope : Migration
    {
        /// <inheritdoc />
        // #4109 — MediaScope.ForPublicTenant replaces ForTenant for the studio logo, but the scope
        // prefix is embedded in the already-stored ref string, not derived from a lookup. Data-only:
        // no schema change, just retagging existing "t." keys to "u." so already-uploaded logos become
        // readable without re-uploading them.
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE platform.tenants
                SET logo_ref = 'u.' || substring(logo_ref from 3)
                WHERE logo_ref LIKE 't.%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE platform.tenants
                SET logo_ref = 't.' || substring(logo_ref from 3)
                WHERE logo_ref LIKE 'u.%';
                """);
        }
    }
}

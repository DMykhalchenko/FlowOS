// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillPublicTenantSlotAndHallMediaScope : Migration
    {
        /// <inheritdoc />
        // #4113 — MediaScope.ForPublicTenant replaces ForTenant for the slot cover image and hall
        // photo, but the scope prefix is embedded in the already-stored "/media/{ref}" URL, not derived
        // from a lookup. Data-only: no schema change, just retagging existing "/media/t." URLs to
        // "/media/u." so already-uploaded images become readable without re-uploading them.
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE scheduling.schedule_slots
                SET cover_image_url = '/media/u.' || substring(cover_image_url from 10)
                WHERE cover_image_url LIKE '/media/t.%';
                """);

            migrationBuilder.Sql(
                """
                UPDATE scheduling.halls
                SET photo_url = '/media/u.' || substring(photo_url from 10)
                WHERE photo_url LIKE '/media/t.%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE scheduling.schedule_slots
                SET cover_image_url = '/media/t.' || substring(cover_image_url from 10)
                WHERE cover_image_url LIKE '/media/u.%';
                """);

            migrationBuilder.Sql(
                """
                UPDATE scheduling.halls
                SET photo_url = '/media/t.' || substring(photo_url from 10)
                WHERE photo_url LIKE '/media/u.%';
                """);
        }
    }
}

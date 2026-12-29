// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Messenger.Domain.Entities;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class _20261229170924_ClearTokensOfDisconnectedPages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #13761 — a connection ended before this change still holds what Meta gave: the Page's token, the person's ids and names.
            migrationBuilder.Sql(
                $"UPDATE messenger.messenger_page_connections SET page_access_token = '' WHERE status = {(int)MessengerPageConnectionStatus.Disconnected};");
            migrationBuilder.Sql(
                $"UPDATE messenger.practitioner_instagram_connections SET instagram_user_id = '', username = '', account_type = NULL WHERE status = '{nameof(PractitionerInstagramConnectionStatus.Disconnected)}';");
            migrationBuilder.Sql(
                $"UPDATE messenger.platform_messenger_bindings SET page_scoped_user_id = NULL, display_name = NULL, locale_code = NULL WHERE status = '{nameof(PlatformMessengerBindingStatus.Revoked)}';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Erased values are not restored; the person or the space connects again.
        }
    }
}

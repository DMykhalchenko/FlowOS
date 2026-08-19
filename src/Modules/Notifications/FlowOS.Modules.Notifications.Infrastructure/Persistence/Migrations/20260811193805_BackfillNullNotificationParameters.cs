// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillNullNotificationParameters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #3942 — a row saved with an empty Parameters dictionary used to round-trip through a NULL
            // "parameters" column and come back CLR-null on the next load (EF does not run a value
            // converter for a NULL provider value), which crashed MarkFailed's ForgetRecipientAddress with
            // a NullReferenceException and left the notification permanently unable to record failure. The
            // write side is fixed alongside this migration to store "{}" instead of NULL going forward;
            // this backfills every row the bug already reached so a re-read never sees NULL again.
            migrationBuilder.Sql(
                """
                UPDATE notifications.notification_requests
                SET parameters = '{}'
                WHERE parameters IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Not reversible: NULL and "{}" are indistinguishable in intent once both mean "no parameters",
            // and rows written after this migration ships will legitimately carry "{}" that must not be
            // reverted to NULL.
        }
    }
}

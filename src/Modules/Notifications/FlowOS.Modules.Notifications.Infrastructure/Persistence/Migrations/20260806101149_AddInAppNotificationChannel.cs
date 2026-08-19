// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInAppNotificationChannel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #3679 — move the existing rows BEFORE creating the index, not after: they are the rows the
            // index is about, and creating it first would guard an empty set and then be violated by the
            // update. If two of them collide on (tenant, recipient, correlation, template), this migration
            // fails loudly here — which is the right outcome. Under the old scheme those rows were deduped
            // only while status stayed Requested, so a collision would mean the dedup had already lapsed,
            // and silently keeping both is exactly the duplicate-nudge failure this change exists to stop.
            //
            // Every Messenger row today is an internal first-run nudge (FirstRunNudgeService is the sole
            // producer). They are moved rather than left because #3680 gives Messenger a real
            // Facebook/Instagram transport: leaving them would make internal hints candidates for external
            // sending, retroactively, to people who never asked for it.
            //
            // Status moves with them. They sit at Requested (1) because the channel had no dispatcher and
            // nothing could ever advance them — but an in-app record is delivered by existing, and the
            // notification centre now STATES delivery (#3672). Left as Requested they would each render as
            // «Sending…» forever, which is the same lie in a new place.
            migrationBuilder.Sql("""
                UPDATE notifications.notification_requests
                SET channel = 4,
                    status = 2,
                    delivered_at_utc = COALESCE(delivered_at_utc, requested_at_utc)
                WHERE channel = 3;
                """);

            migrationBuilder.CreateIndex(
                name: "ux_notification_requests_inapp_correlation",
                schema: "notifications",
                table: "notification_requests",
                columns: new[] { "tenant_id", "recipient_ref", "correlation_key", "template_key" },
                unique: true,
                filter: "channel = 4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_notification_requests_inapp_correlation",
                schema: "notifications",
                table: "notification_requests");

            // The reverse of the move. Status is NOT restored to Requested: down-migrating cannot know
            // which rows were Requested before, and guessing would relabel any in-app record created after
            // this shipped as undelivered. Channel is the reversible half; delivery state is not.
            migrationBuilder.Sql("""
                UPDATE notifications.notification_requests
                SET channel = 3
                WHERE channel = 4;
                """);
        }
    }
}

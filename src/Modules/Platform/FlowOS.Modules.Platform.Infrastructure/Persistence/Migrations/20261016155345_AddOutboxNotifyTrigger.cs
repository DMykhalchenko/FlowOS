// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutboxNotifyTrigger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #7839 (D24-A0-9) — wake the outbox drain on insert. A trigger rather than a call after SaveChanges: every
            // write into the outbox is covered whichever DbContext or path made it, and pg_notify is delivered only when
            // the transaction COMMITS, so a rolled-back insert wakes nobody. Statement-level, so a batch of rows is one
            // notification. No payload: a listener drains the log, it does not read the notification. Nothing in the
            // model changes — this migration carries SQL only, and the snapshot is untouched. If it has not been applied
            // (or a NOTIFY is lost) the drain runs on its interval exactly as before.
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION flowos.notify_outbox_insert() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM pg_notify('flowos_outbox', '');
    RETURN NULL;
END;
$$;");
            migrationBuilder.Sql(@"
CREATE TRIGGER outbox_messages_notify_insert
AFTER INSERT ON flowos.outbox_messages
FOR EACH STATEMENT EXECUTE FUNCTION flowos.notify_outbox_insert();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS outbox_messages_notify_insert ON flowos.outbox_messages;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS flowos.notify_outbox_insert();");
        }
    }
}

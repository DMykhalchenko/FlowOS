// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #11289 — the outbox rows already written for the three StudentProfile events still carry the name, the declared disciplines and the city that the event records no longer put
    /// in the payload. The table is the platform's (every module's events travel in it, and this module's migration created it), so the scrub is written here, not in the Relationships migrations. The log has no retention, so without this the old copies would outlive every erased account. Each key is removed from the JSON of its event type only; a row
    /// without the key is left as it is, so the script is safe to run twice. There is nothing to put back: Down does nothing, because the removed text was the unwanted copy.
    /// </summary>
    public partial class ScrubStudentProfileOutboxPayloads : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE flowos.outbox_messages
                SET payload = (payload::jsonb - 'DisplayName')::text
                WHERE event_type = 'FlowOS.Modules.Relationships.Domain.Events.StudentDisplayNameSet'
                  AND payload::jsonb ? 'DisplayName';

                UPDATE flowos.outbox_messages
                SET payload = (payload::jsonb - 'Disciplines')::text
                WHERE event_type = 'FlowOS.Modules.Relationships.Domain.Events.StudentDisciplinePreferencesSet'
                  AND payload::jsonb ? 'Disciplines';

                UPDATE flowos.outbox_messages
                SET payload = (payload::jsonb - 'City')::text
                WHERE event_type = 'FlowOS.Modules.Relationships.Domain.Events.StudentLocationSet'
                  AND payload::jsonb ? 'City';
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}

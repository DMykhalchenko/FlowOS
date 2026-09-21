// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OperatorAuditTrail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "operator_audit_entries",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    legacy_actor = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    action = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    subject_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: true),
                    subject_studio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    search_term = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    correlation_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    source_event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_operator_audit_entries", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_operator_audit_entries_actor",
                schema: "platform",
                table: "operator_audit_entries",
                columns: new[] { "actor_id", "occurred_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_operator_audit_entries_occurred_at",
                schema: "platform",
                table: "operator_audit_entries",
                column: "occurred_at_utc");

            migrationBuilder.CreateIndex(
                name: "ix_operator_audit_entries_studio",
                schema: "platform",
                table: "operator_audit_entries",
                columns: new[] { "subject_studio_id", "occurred_at_utc" });

            migrationBuilder.CreateIndex(
                name: "uq_operator_audit_entries_source_event",
                schema: "platform",
                table: "operator_audit_entries",
                column: "source_event_id",
                unique: true,
                filter: "source_event_id IS NOT NULL");

            // ADR-0022 §4 / #5971 — AdminAuditLog is migrated INTO the central trail, then dropped, in this
            // order in one migration so no row is lost between the two. Hand-added: EF scaffolds only the
            // schema, and its own output here was the DropTable FIRST, which would have destroyed the history.
            //
            //  * id is kept, so re-running the copy (or a manual replay) cannot double a row.
            //  * actor was written by the admin endpoints as the caller's email claim, falling back to the
            //    "sub" claim — an account id. Resolved by either; LIMIT 1 in a lateral so an unexpected
            //    duplicate email cannot fan a single log row out into two entries.
            //  * An actor that resolves to no account (an email that was since changed or deleted, or a
            //    string such as "seed") becomes the all-zero legacy sentinel, with the original string kept
            //    in legacy_actor — the actor column is not nullable because IPlatformOwned.ActorId is not.
            //  * action is re-keyed into the dot-namespaced form; an unrecognised value keeps a row rather
            //    than losing one.
            //  * the old tenant_id becomes subject_studio_id (a reference, not a scope) and the subject id.
            migrationBuilder.Sql(@"
INSERT INTO platform.operator_audit_entries
    (id, actor_id, legacy_actor, action, subject_kind, subject_id, subject_studio_id, reason, occurred_at_utc)
SELECT l.id,
       COALESCE(u.id, '00000000-0000-0000-0000-000000000000'::uuid),
       CASE WHEN u.id IS NULL THEN left(l.actor, 256) END,
       CASE l.action
            WHEN 'Suspended' THEN 'platform.tenants.suspend'
            WHEN 'Activated' THEN 'platform.tenants.activate'
            WHEN 'Deactivated' THEN 'platform.tenants.deactivate'
            WHEN 'StudioSettingsUpdated' THEN 'platform.tenants.settings_update'
            ELSE 'platform.tenants.legacy'
       END,
       'Studio',
       l.tenant_id,
       l.tenant_id,
       l.reason,
       l.occurred_at
FROM platform.admin_audit_logs l
LEFT JOIN LATERAL (
    SELECT au.""Id"" AS id
    FROM public.""AspNetUsers"" au
    WHERE au.""Id""::text = l.actor OR au.""NormalizedEmail"" = upper(l.actor)
    LIMIT 1
) u ON true;");

            migrationBuilder.DropTable(
                name: "admin_audit_logs",
                schema: "platform");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "admin_audit_logs",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    actor = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_audit_logs", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_admin_audit_logs_tenant_id",
                schema: "platform",
                table: "admin_audit_logs",
                column: "tenant_id");

            // The four studio actions the old table recorded go back; reads, searches and every other
            // operator action have no home in it and are not carried down. The actor returns as the original
            // string when one was kept, else as the account id — the "sub"-claim form the old code wrote.
            migrationBuilder.Sql(@"
INSERT INTO platform.admin_audit_logs (id, tenant_id, actor, action, reason, occurred_at)
SELECT e.id,
       e.subject_studio_id,
       COALESCE(e.legacy_actor, e.actor_id::text),
       CASE e.action
            WHEN 'platform.tenants.suspend' THEN 'Suspended'
            WHEN 'platform.tenants.activate' THEN 'Activated'
            WHEN 'platform.tenants.deactivate' THEN 'Deactivated'
            ELSE 'StudioSettingsUpdated'
       END,
       left(e.reason, 500),
       e.occurred_at_utc
FROM platform.operator_audit_entries e
WHERE e.subject_studio_id IS NOT NULL
  AND e.action IN ('platform.tenants.suspend', 'platform.tenants.activate',
                   'platform.tenants.deactivate', 'platform.tenants.settings_update');");

            migrationBuilder.DropTable(
                name: "operator_audit_entries",
                schema: "platform");
        }
    }
}

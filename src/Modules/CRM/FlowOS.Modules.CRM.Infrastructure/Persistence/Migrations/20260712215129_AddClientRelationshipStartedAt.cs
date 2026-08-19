// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.CRM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClientRelationshipStartedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // BACKFILL, NOT A DEFAULT (#2542).
            //
            // EF generated this column with `defaultValue: 0001-01-01`, which would have every existing
            // client claim to have joined in the year 1 — and the roster's brand-new axis would be a
            // fiction on the day it shipped. A wrong date is worse than no date: no date is a gap you can
            // see, a wrong one is an answer you trust.
            //
            // The moment is recoverable. BOTH factories stamp `GdprConsentAt = UtcNow` at construction
            // (Client.Create and Client.CreateLinked), and consent is required to create a client at all
            // — so that column is, by accident, a faithful record of when each relationship began. This is
            // not inventing a date; it is reading the one the domain already wrote down in the wrong box.
            //
            // `now()` is the fallback only for a row that somehow has no consent timestamp. It is the
            // honest floor — "we first knew about this person no later than the migration" — not a claim.
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "relationship_started_at",
                schema: "crm",
                table: "clients",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.Sql(
                """
                UPDATE crm.clients
                SET relationship_started_at = COALESCE(gdpr_consent_at, now());
                """);

            migrationBuilder.CreateIndex(
                name: "ix_clients_tenant_relationship_started",
                schema: "crm",
                table: "clients",
                columns: new[] { "tenant_id", "relationship_started_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_clients_tenant_relationship_started",
                schema: "crm",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "relationship_started_at",
                schema: "crm",
                table: "clients");
        }
    }
}

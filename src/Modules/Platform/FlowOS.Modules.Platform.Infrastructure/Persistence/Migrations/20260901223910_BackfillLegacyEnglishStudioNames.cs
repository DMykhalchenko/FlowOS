// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    // #4881 — BuildStudioName writes the synthesized name once, at provisioning, and it is
    // persisted as the tenant's Name; there is no later render pass that could apply the right
    // locale instead (AccountEndpoints.cs:411-412). #4734 fixed the template going forward
    // ("{0}'s Studio" -> "Студія «{0}»"), but every tenant provisioned before that commit still
    // carries the old English possessive. Data-only: no schema change, retag the literal suffix
    // BuildStudioName's OLD template synthesized, on any tenant that still carries it.
    //
    // Pattern-matched, not ID-scoped, deliberately: the same defect class can exist on any
    // environment's tenants table, not just the three rows measured on staging (2026-09-01,
    // SELECT name FROM platform.tenants), and a later prod promotion should fix prod's own
    // instances of it too without a second migration. The "'s Studio" suffix is the literal
    // BuildStudioName's pre-#4734 English template always produced — a host free-typing that
    // exact suffix into #4734's dedicated Studio-name field is the only false-positive shape,
    // and is excluded from Down's reversal by construction (Down only touches rows already
    // matching the Ukrainian template this Up produces).
    public partial class BackfillLegacyEnglishStudioNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE platform.tenants
                SET name = 'Студія «' || regexp_replace(name, '''s Studio$', '') || '»'
                WHERE name ~ '''s Studio$';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE platform.tenants
                SET name = regexp_replace(name, '^Студія «(.*)»$', '\1') || '''s Studio'
                WHERE name ~ '^Студія «.*»$';
                """);
        }
    }
}

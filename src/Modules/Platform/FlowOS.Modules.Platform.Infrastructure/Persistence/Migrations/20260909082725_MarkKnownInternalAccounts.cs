// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #5423 — marks the three accounts the platform already operates, so the column ships non-empty.
    /// </summary>
    /// <remarks>
    /// <para><b>Why an explicit list of addresses here is not the domain rule the issue rules out.</b>
    /// The runtime rule reads the marker and nothing else — see <c>IInternalActorDirectory</c>. This is a
    /// ONE-TIME backfill of accounts that already exist and were identified by hand on production
    /// (2026-09-08), and a reviewer can check the list against that evidence. A rule that ran on every
    /// listing read could not be checked once, which is the whole difference.</para>
    ///
    /// <para><b>`syntez@flowos.in.ua` is deliberately absent.</b> It carries a real person's name on both
    /// profiles — the reference studio's host, a legitimate participant who happens to share the domain.
    /// It is the reason this backfill enumerates addresses instead of matching the domain, and
    /// <c>SitemapEndpointTests</c> holds the equivalent case as a standing assertion.</para>
    ///
    /// <para><b>Only ever writes rows that are unmarked</b> (<c>internal_account_reason IS NULL</c>), so
    /// it cannot overwrite a reason an operator later corrected by hand, and re-running is a no-op. On a
    /// stand where these accounts do not exist it matches nothing, which is the ordinary outcome, not a
    /// failure — the E2E harness account exists only where the E2E suite has run.</para>
    ///
    /// <para><b>The addresses are matched on `NormalizedEmail` AND on `UserName`.</b> Since #5135 the
    /// user name carries the phone, but these three accounts predate that change and still hold their
    /// address there — which is exactly how they were found on production. Matching one field only would
    /// silently mark nothing.</para>
    ///
    /// <para>There is no <c>Down</c> that restores the previous state, deliberately: reverting would mean
    /// re-publishing service accounts to the public catalog. It clears only what this migration set.</para>
    /// </remarks>
    public partial class MarkKnownInternalAccounts : Migration
    {
        private const string HarnessReason = "E2E browser-test harness account (#5423)";
        private const string OperatorReason = "platform operator account (#5423)";
        private const string ContactsReason = "mailbox behind the public contact address (#5423)";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            Mark(migrationBuilder, "browser-tests@flowos.in.ua", HarnessReason);
            Mark(migrationBuilder, "flowos.admin@gmail.com", OperatorReason);
            Mark(migrationBuilder, "contacts@flowos.in.ua", ContactsReason);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
            => migrationBuilder.Sql(
                $"""
                UPDATE public."AspNetUsers"
                SET internal_account_reason = NULL
                WHERE internal_account_reason IN ('{HarnessReason}', '{OperatorReason}', '{ContactsReason}');
                """);

        private static void Mark(MigrationBuilder migrationBuilder, string address, string reason)
            => migrationBuilder.Sql(
                $"""
                UPDATE public."AspNetUsers"
                SET internal_account_reason = '{reason}'
                WHERE internal_account_reason IS NULL
                  AND ("NormalizedEmail" = '{address.ToUpperInvariant()}'
                       OR "NormalizedUserName" = '{address.ToUpperInvariant()}');
                """);
    }
}

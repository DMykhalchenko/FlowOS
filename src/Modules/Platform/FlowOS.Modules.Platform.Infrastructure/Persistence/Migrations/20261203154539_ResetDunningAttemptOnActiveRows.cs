// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #12072 — Activate kept the failed attempts of an earlier case of non-payment, so a subject who bought again after a suspension was
    /// Active with DunningAttempt = 3 and the first failed renewal suspended it at once. The code now resets the count on Activate and on a
    /// resubscription; this resets the rows already left behind. An Active row (status 1, stored by ordinal) gets a non-zero count from
    /// nothing else: the first failure moves it to PastDue, and Renew, a comp renewal and an operator grant reset the count.
    /// Down does nothing: a stale count is not put back.
    /// </summary>
    public partial class ResetDunningAttemptOnActiveRows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE platform.subscriptions SET dunning_attempt = 0 WHERE status = 1 AND dunning_attempt > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}

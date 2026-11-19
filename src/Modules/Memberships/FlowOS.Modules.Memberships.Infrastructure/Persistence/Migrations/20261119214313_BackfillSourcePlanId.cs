// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillSourcePlanId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #10946 — a membership BOUGHT as a kind already knows which: the purchase carries the plan and, once completed, the membership it created. Memberships issued by hand before the column
            // have no kind and stay uncounted (a name match would be a guess). Idempotent: only fills what is empty.
            migrationBuilder.Sql(
                """
                UPDATE memberships.memberships AS m
                SET source_plan_id = p.plan_id
                FROM memberships.membership_purchases AS p
                WHERE p.membership_id = m.id AND m.source_plan_id IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

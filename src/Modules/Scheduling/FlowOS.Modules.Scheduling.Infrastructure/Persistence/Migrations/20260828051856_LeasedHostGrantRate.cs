// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LeasedHostGrantRate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #4647 — the rate a rented occurrence under this grant costs, copied from HostLeaseActivated.
            // defaultValue 0 is not a neutral filler: the raiser reads a rate of 0 as a FREE lease and
            // records no charge. That is the right reading for a row projected before this column existed —
            // there is no rate to copy for it, and inventing one would invoice a landlord for a figure
            // nobody agreed. The table is #4626's and has not shipped, so today there are none.
            migrationBuilder.AddColumn<long>(
                name: "rate_kopecks",
                schema: "scheduling",
                table: "leased_host_grants",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "rate_kopecks",
                schema: "scheduling",
                table: "leased_host_grants");
        }
    }
}

// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MembershipPlanGiftOffer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "gift_valid_months",
                schema: "memberships",
                table: "teacher_membership_plans",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "gift_valid_months",
                schema: "memberships",
                table: "membership_plans",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "gift_valid_months",
                schema: "memberships",
                table: "teacher_membership_plans");

            migrationBuilder.DropColumn(
                name: "gift_valid_months",
                schema: "memberships",
                table: "membership_plans");
        }
    }
}

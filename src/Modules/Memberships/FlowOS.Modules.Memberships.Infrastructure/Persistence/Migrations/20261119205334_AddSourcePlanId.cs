// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSourcePlanId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_plan_id",
                schema: "memberships",
                table: "memberships",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_memberships_tenant_id_source_plan_id",
                schema: "memberships",
                table: "memberships",
                columns: new[] { "tenant_id", "source_plan_id" },
                filter: "source_plan_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_memberships_tenant_id_source_plan_id",
                schema: "memberships",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "source_plan_id",
                schema: "memberships",
                table: "memberships");
        }
    }
}

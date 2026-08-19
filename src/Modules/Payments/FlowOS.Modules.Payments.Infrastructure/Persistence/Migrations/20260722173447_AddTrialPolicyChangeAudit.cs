// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTrialPolicyChangeAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trial_policy_change_audits",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_outbox_message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    mode = table.Column<int>(type: "integer", nullable: false),
                    discounted_price_kopecks = table.Column<long>(type: "bigint", nullable: true),
                    previous_enabled = table.Column<bool>(type: "boolean", nullable: true),
                    previous_mode = table.Column<int>(type: "integer", nullable: true),
                    previous_discounted_price_kopecks = table.Column<long>(type: "bigint", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trial_policy_change_audits", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_trial_policy_change_audits_tenant_id",
                schema: "payments",
                table: "trial_policy_change_audits",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_trial_policy_change_audits_source_outbox_message_id",
                schema: "payments",
                table: "trial_policy_change_audits",
                column: "source_outbox_message_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trial_policy_change_audits",
                schema: "payments");
        }
    }
}

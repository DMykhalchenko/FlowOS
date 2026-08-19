// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPointsRewardsAndGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "point_transactions",
                schema: "gamification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delta = table.Column<int>(type: "integer", nullable: false),
                    source = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_point_transactions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "reward_grants",
                schema: "gamification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reward_id = table.Column<Guid>(type: "uuid", nullable: false),
                    points_spent = table.Column<int>(type: "integer", nullable: false),
                    source = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reward_grants", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rewards",
                schema: "gamification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    point_cost = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rewards", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_point_transactions_tenant_client",
                schema: "gamification",
                table: "point_transactions",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "uq_point_transactions_tenant_source",
                schema: "gamification",
                table: "point_transactions",
                columns: new[] { "tenant_id", "source" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reward_grants_tenant_client",
                schema: "gamification",
                table: "reward_grants",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "uq_reward_grants_tenant_source",
                schema: "gamification",
                table: "reward_grants",
                columns: new[] { "tenant_id", "source" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rewards_tenant_active",
                schema: "gamification",
                table: "rewards",
                columns: new[] { "tenant_id", "is_active" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "point_transactions",
                schema: "gamification");

            migrationBuilder.DropTable(
                name: "reward_grants",
                schema: "gamification");

            migrationBuilder.DropTable(
                name: "rewards",
                schema: "gamification");
        }
    }
}

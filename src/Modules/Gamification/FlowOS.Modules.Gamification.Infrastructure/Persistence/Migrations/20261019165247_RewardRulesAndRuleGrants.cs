// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RewardRulesAndRuleGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "reward_id",
                schema: "gamification",
                table: "reward_grants",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "badge_description",
                schema: "gamification",
                table: "reward_grants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "badge_icon_key",
                schema: "gamification",
                table: "reward_grants",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "badge_name",
                schema: "gamification",
                table: "reward_grants",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "revoked_at",
                schema: "gamification",
                table: "reward_grants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "rule_id",
                schema: "gamification",
                table: "reward_grants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rule_kind",
                schema: "gamification",
                table: "reward_grants",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "reward_rules",
                schema: "gamification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    owner_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trigger = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    threshold = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    value = table.Column<int>(type: "integer", nullable: false),
                    badge_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    badge_icon_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    badge_description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reward_rules", x => x.id);
                    table.CheckConstraint("ck_reward_rules_tenant_matches_owner", "(owner_kind = 'Studio' AND tenant_id IS NOT NULL AND tenant_id = owner_id) OR (owner_kind = 'Practitioner' AND tenant_id IS NULL)");
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_reward_grants_reward_xor_rule",
                schema: "gamification",
                table: "reward_grants",
                sql: "(reward_id IS NOT NULL) <> (rule_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_reward_rules_owner_trigger_active",
                schema: "gamification",
                table: "reward_rules",
                columns: new[] { "owner_kind", "owner_id", "trigger", "is_active" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reward_rules",
                schema: "gamification");

            migrationBuilder.DropCheckConstraint(
                name: "ck_reward_grants_reward_xor_rule",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropColumn(
                name: "badge_description",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropColumn(
                name: "badge_icon_key",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropColumn(
                name: "badge_name",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropColumn(
                name: "revoked_at",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropColumn(
                name: "rule_id",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropColumn(
                name: "rule_kind",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.AlterColumn<Guid>(
                name: "reward_id",
                schema: "gamification",
                table: "reward_grants",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}

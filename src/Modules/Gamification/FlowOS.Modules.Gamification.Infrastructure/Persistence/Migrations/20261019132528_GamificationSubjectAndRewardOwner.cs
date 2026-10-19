// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GamificationSubjectAndRewardOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_reward_grants_tenant_client",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropIndex(
                name: "uq_reward_grants_tenant_source",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropIndex(
                name: "ix_point_transactions_tenant_client",
                schema: "gamification",
                table: "point_transactions");

            migrationBuilder.DropIndex(
                name: "uq_point_transactions_tenant_source",
                schema: "gamification",
                table: "point_transactions");

            migrationBuilder.DropIndex(
                name: "ix_achievements_tenant_client",
                schema: "gamification",
                table: "achievements");

            migrationBuilder.DropIndex(
                name: "uq_achievements_tenant_client_type",
                schema: "gamification",
                table: "achievements");

            migrationBuilder.RenameColumn(
                name: "client_id",
                schema: "gamification",
                table: "reward_grants",
                newName: "subject_id");

            migrationBuilder.RenameColumn(
                name: "client_id",
                schema: "gamification",
                table: "point_transactions",
                newName: "subject_id");

            migrationBuilder.RenameColumn(
                name: "client_id",
                schema: "gamification",
                table: "achievements",
                newName: "subject_id");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "gamification",
                table: "rewards",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            // DEC-248 item 8 (D20-R8), the additive path: an existing reward is a studio's, so its owner is its tenant.
            migrationBuilder.AddColumn<Guid>(
                name: "owner_id",
                schema: "gamification",
                table: "rewards",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("UPDATE gamification.rewards SET owner_id = tenant_id;");

            migrationBuilder.AlterColumn<Guid>(
                name: "owner_id",
                schema: "gamification",
                table: "rewards",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "owner_kind",
                schema: "gamification",
                table: "rewards",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Studio");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "gamification",
                table: "reward_grants",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "subject_kind",
                schema: "gamification",
                table: "reward_grants",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Client");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "gamification",
                table: "point_transactions",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "subject_kind",
                schema: "gamification",
                table: "point_transactions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Client");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "gamification",
                table: "achievements",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "subject_kind",
                schema: "gamification",
                table: "achievements",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Client");

            // The defaults above only backfilled existing rows. The model has none, and a column that quietly
            // answers 'Client' / 'Studio' would let an insert that forgot the kind pass the CHECK.
            migrationBuilder.Sql("ALTER TABLE gamification.rewards ALTER COLUMN owner_kind DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE gamification.reward_grants ALTER COLUMN subject_kind DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE gamification.point_transactions ALTER COLUMN subject_kind DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE gamification.achievements ALTER COLUMN subject_kind DROP DEFAULT;");

            migrationBuilder.CreateIndex(
                name: "ix_rewards_owner_active",
                schema: "gamification",
                table: "rewards",
                columns: new[] { "owner_kind", "owner_id", "is_active" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_rewards_tenant_matches_owner",
                schema: "gamification",
                table: "rewards",
                sql: "(owner_kind = 'Studio' AND tenant_id IS NOT NULL AND tenant_id = owner_id) OR (owner_kind = 'Practitioner' AND tenant_id IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_reward_grants_tenant_subject",
                schema: "gamification",
                table: "reward_grants",
                columns: new[] { "tenant_id", "subject_kind", "subject_id" });

            migrationBuilder.CreateIndex(
                name: "uq_reward_grants_tenant_subject_source",
                schema: "gamification",
                table: "reward_grants",
                columns: new[] { "tenant_id", "subject_kind", "subject_id", "source" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_reward_grants_tenant_matches_subject",
                schema: "gamification",
                table: "reward_grants",
                sql: "(subject_kind = 'Client' AND tenant_id IS NOT NULL) OR (subject_kind = 'PlatformActor' AND tenant_id IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_point_transactions_tenant_subject",
                schema: "gamification",
                table: "point_transactions",
                columns: new[] { "tenant_id", "subject_kind", "subject_id" });

            migrationBuilder.CreateIndex(
                name: "uq_point_transactions_tenant_subject_source",
                schema: "gamification",
                table: "point_transactions",
                columns: new[] { "tenant_id", "subject_kind", "subject_id", "source" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_point_transactions_tenant_matches_subject",
                schema: "gamification",
                table: "point_transactions",
                sql: "(subject_kind = 'Client' AND tenant_id IS NOT NULL) OR (subject_kind = 'PlatformActor' AND tenant_id IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_achievements_tenant_subject",
                schema: "gamification",
                table: "achievements",
                columns: new[] { "tenant_id", "subject_kind", "subject_id" });

            migrationBuilder.CreateIndex(
                name: "uq_achievements_tenant_subject_type",
                schema: "gamification",
                table: "achievements",
                columns: new[] { "tenant_id", "subject_kind", "subject_id", "type" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_achievements_tenant_matches_subject",
                schema: "gamification",
                table: "achievements",
                sql: "(subject_kind = 'Client' AND tenant_id IS NOT NULL) OR (subject_kind = 'PlatformActor' AND tenant_id IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old schema has a non-null tenant on every row, so a teacher's reward and a platform actor's
            // rows (tenant_id IS NULL) cannot be kept. Rolling back loses exactly those; nothing else changes.
            migrationBuilder.Sql("DELETE FROM gamification.reward_grants WHERE tenant_id IS NULL;");
            migrationBuilder.Sql("DELETE FROM gamification.point_transactions WHERE tenant_id IS NULL;");
            migrationBuilder.Sql("DELETE FROM gamification.achievements WHERE tenant_id IS NULL;");
            migrationBuilder.Sql("DELETE FROM gamification.rewards WHERE tenant_id IS NULL;");

            migrationBuilder.DropIndex(
                name: "ix_rewards_owner_active",
                schema: "gamification",
                table: "rewards");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rewards_tenant_matches_owner",
                schema: "gamification",
                table: "rewards");

            migrationBuilder.DropIndex(
                name: "ix_reward_grants_tenant_subject",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropIndex(
                name: "uq_reward_grants_tenant_subject_source",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_reward_grants_tenant_matches_subject",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropIndex(
                name: "ix_point_transactions_tenant_subject",
                schema: "gamification",
                table: "point_transactions");

            migrationBuilder.DropIndex(
                name: "uq_point_transactions_tenant_subject_source",
                schema: "gamification",
                table: "point_transactions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_point_transactions_tenant_matches_subject",
                schema: "gamification",
                table: "point_transactions");

            migrationBuilder.DropIndex(
                name: "ix_achievements_tenant_subject",
                schema: "gamification",
                table: "achievements");

            migrationBuilder.DropIndex(
                name: "uq_achievements_tenant_subject_type",
                schema: "gamification",
                table: "achievements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_achievements_tenant_matches_subject",
                schema: "gamification",
                table: "achievements");

            migrationBuilder.DropColumn(
                name: "owner_id",
                schema: "gamification",
                table: "rewards");

            migrationBuilder.DropColumn(
                name: "owner_kind",
                schema: "gamification",
                table: "rewards");

            migrationBuilder.DropColumn(
                name: "subject_kind",
                schema: "gamification",
                table: "reward_grants");

            migrationBuilder.DropColumn(
                name: "subject_kind",
                schema: "gamification",
                table: "point_transactions");

            migrationBuilder.DropColumn(
                name: "subject_kind",
                schema: "gamification",
                table: "achievements");

            migrationBuilder.RenameColumn(
                name: "subject_id",
                schema: "gamification",
                table: "reward_grants",
                newName: "client_id");

            migrationBuilder.RenameColumn(
                name: "subject_id",
                schema: "gamification",
                table: "point_transactions",
                newName: "client_id");

            migrationBuilder.RenameColumn(
                name: "subject_id",
                schema: "gamification",
                table: "achievements",
                newName: "client_id");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "gamification",
                table: "rewards",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "gamification",
                table: "reward_grants",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "gamification",
                table: "point_transactions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "gamification",
                table: "achievements",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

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
                name: "ix_achievements_tenant_client",
                schema: "gamification",
                table: "achievements",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "uq_achievements_tenant_client_type",
                schema: "gamification",
                table: "achievements",
                columns: new[] { "tenant_id", "client_id", "type" },
                unique: true);
        }
    }
}

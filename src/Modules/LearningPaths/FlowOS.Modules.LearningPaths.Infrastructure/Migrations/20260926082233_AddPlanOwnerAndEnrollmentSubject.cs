// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.LearningPaths.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanOwnerAndEnrollmentSubject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_learning_paths_tenant_status",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropIndex(
                name: "uq_learning_paths_tenant_slug",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropIndex(
                name: "ix_enrollments_active_lookup",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.DropIndex(
                name: "ix_enrollments_tenant_client",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.RenameColumn(
                name: "client_id",
                schema: "learning_paths",
                table: "enrollments",
                newName: "subject_id");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "learning_paths",
                table: "learning_paths",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "learning_paths",
                table: "enrollments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            // DEC-146 (item 5 is DEC-154's) — the new columns are added NULLABLE, backfilled by the statements below, and only then
            // made NOT NULL. A column default would have done the same to today's rows and would then have
            // stayed on the column, silently labelling any later insert that forgot the kind as a studio
            // one. Every pre-existing row is a studio plan and a CRM-client enrolment: LearningPath.Create
            // took only a TenantId and Enrollment.Enrol only a ClientId until this change, so the backfill
            // states the only value those rows could ever have had — it guesses nothing.
            migrationBuilder.AddColumn<string>(
                name: "owner_kind",
                schema: "learning_paths",
                table: "learning_paths",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "owner_id",
                schema: "learning_paths",
                table: "learning_paths",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "plan_owner_kind",
                schema: "learning_paths",
                table: "enrollments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "plan_owner_id",
                schema: "learning_paths",
                table: "enrollments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "subject_kind",
                schema: "learning_paths",
                table: "enrollments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE learning_paths.learning_paths SET owner_kind = 'Studio', owner_id = tenant_id;");

            migrationBuilder.Sql(
                "UPDATE learning_paths.enrollments SET plan_owner_kind = 'Studio', plan_owner_id = tenant_id, subject_kind = 'Client';");

            migrationBuilder.AlterColumn<string>(
                name: "owner_kind",
                schema: "learning_paths",
                table: "learning_paths",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "owner_id",
                schema: "learning_paths",
                table: "learning_paths",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "plan_owner_kind",
                schema: "learning_paths",
                table: "enrollments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "plan_owner_id",
                schema: "learning_paths",
                table: "enrollments",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "subject_kind",
                schema: "learning_paths",
                table: "enrollments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_learning_paths_owner_status",
                schema: "learning_paths",
                table: "learning_paths",
                columns: new[] { "owner_kind", "owner_id", "status" });

            migrationBuilder.CreateIndex(
                name: "uq_learning_paths_owner_slug",
                schema: "learning_paths",
                table: "learning_paths",
                columns: new[] { "owner_kind", "owner_id", "slug" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_learning_paths_tenant_matches_owner",
                schema: "learning_paths",
                table: "learning_paths",
                sql: "(owner_kind = 'Studio' AND tenant_id IS NOT NULL AND tenant_id = owner_id) OR (owner_kind = 'Practitioner' AND tenant_id IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_enrollments_active_lookup",
                schema: "learning_paths",
                table: "enrollments",
                columns: new[] { "learning_path_id", "subject_kind", "subject_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_enrollments_owner_path",
                schema: "learning_paths",
                table: "enrollments",
                columns: new[] { "plan_owner_kind", "plan_owner_id", "learning_path_id" });

            migrationBuilder.CreateIndex(
                name: "ix_enrollments_subject",
                schema: "learning_paths",
                table: "enrollments",
                columns: new[] { "subject_kind", "subject_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_enrollments_tenant_and_subject_match_owner",
                schema: "learning_paths",
                table: "enrollments",
                sql: "(plan_owner_kind = 'Studio' AND tenant_id IS NOT NULL AND tenant_id = plan_owner_id AND subject_kind = 'Client') OR (plan_owner_kind = 'Practitioner' AND tenant_id IS NULL AND subject_kind = 'PlatformActor')");
        }

        /// <inheritdoc />
        // Refuses, by design, once a teacher plan or a platform-actor enrolment exists: those rows have no
        // tenant, so restoring tenant_id NOT NULL fails rather than inventing one or deleting them.
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_learning_paths_owner_status",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropIndex(
                name: "uq_learning_paths_owner_slug",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropCheckConstraint(
                name: "ck_learning_paths_tenant_matches_owner",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropIndex(
                name: "ix_enrollments_active_lookup",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.DropIndex(
                name: "ix_enrollments_owner_path",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.DropIndex(
                name: "ix_enrollments_subject",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_enrollments_tenant_and_subject_match_owner",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.DropColumn(
                name: "owner_id",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropColumn(
                name: "owner_kind",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropColumn(
                name: "plan_owner_id",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.DropColumn(
                name: "plan_owner_kind",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.DropColumn(
                name: "subject_kind",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.RenameColumn(
                name: "subject_id",
                schema: "learning_paths",
                table: "enrollments",
                newName: "client_id");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "learning_paths",
                table: "learning_paths",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "learning_paths",
                table: "enrollments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_learning_paths_tenant_status",
                schema: "learning_paths",
                table: "learning_paths",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "uq_learning_paths_tenant_slug",
                schema: "learning_paths",
                table: "learning_paths",
                columns: new[] { "tenant_id", "slug" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_enrollments_active_lookup",
                schema: "learning_paths",
                table: "enrollments",
                columns: new[] { "tenant_id", "learning_path_id", "client_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_enrollments_tenant_client",
                schema: "learning_paths",
                table: "enrollments",
                columns: new[] { "tenant_id", "client_id" });
        }
    }
}

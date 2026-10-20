// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleSlotPaymentTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-250 (#7423). Every existing slot behaves as OnSite + None (no prepay beyond the studio
            // policy, no trial discount), so that is WRITTEN, not left as EF's empty-string default — which
            // is not a valid PaymentTiming/TrialOfferKind and would not rehydrate. The two enum columns use
            // the add-nullable → state-the-value → close-the-door shape (as AddScheduleSlotOwner); trial_percent
            // is NOT NULL default 0, which is already the correct value for every existing row (None carries 0).
            migrationBuilder.AddColumn<string>(
                name: "payment_timing",
                schema: "scheduling",
                table: "schedule_slots",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "trial_kind",
                schema: "scheduling",
                table: "schedule_slots",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "trial_percent",
                schema: "scheduling",
                table: "schedule_slots",
                type: "smallint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.Sql(
                "UPDATE scheduling.schedule_slots " +
                "SET payment_timing = 'OnSite', trial_kind = 'None' " +
                "WHERE payment_timing IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "payment_timing",
                schema: "scheduling",
                table: "schedule_slots",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "trial_kind",
                schema: "scheduling",
                table: "schedule_slots",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "payment_timing",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "trial_kind",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "trial_percent",
                schema: "scheduling",
                table: "schedule_slots");
        }
    }
}

// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConversionRequestFromTheBoardForm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "name",
                schema: "platform",
                table: "conversion_leads",
                newName: "space_name");

            migrationBuilder.AlterColumn<string>(
                name: "email",
                schema: "platform",
                table: "conversion_leads",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256);

            migrationBuilder.AddColumn<string>(
                name: "contact",
                schema: "platform",
                table: "conversion_leads",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "role",
                schema: "platform",
                table: "conversion_leads",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            // #7575 — the (contact, city) dedupe backstop for an application from the board's form, the twin of
            // uq_conversion_leads_email_city: functional on lower(city), so EF's fluent API cannot express it. Partial,
            // because a lead captured before the board carries no contact and must not collide with another one.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX uq_conversion_leads_contact_city " +
                "ON platform.conversion_leads (contact, lower(city)) WHERE contact IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS platform.uq_conversion_leads_contact_city;");

            migrationBuilder.DropColumn(
                name: "contact",
                schema: "platform",
                table: "conversion_leads");

            migrationBuilder.DropColumn(
                name: "role",
                schema: "platform",
                table: "conversion_leads");

            migrationBuilder.RenameColumn(
                name: "space_name",
                schema: "platform",
                table: "conversion_leads",
                newName: "name");

            migrationBuilder.AlterColumn<string>(
                name: "email",
                schema: "platform",
                table: "conversion_leads",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256,
                oldNullable: true);
        }
    }
}

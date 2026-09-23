// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionSignerIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "signer_full_name",
                schema: "platform",
                table: "subscriptions",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "signer_role",
                schema: "platform",
                table: "subscriptions",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "signer_tax_identifier",
                schema: "platform",
                table: "subscriptions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "signer_full_name",
                schema: "platform",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "signer_role",
                schema: "platform",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "signer_tax_identifier",
                schema: "platform",
                table: "subscriptions");
        }
    }
}

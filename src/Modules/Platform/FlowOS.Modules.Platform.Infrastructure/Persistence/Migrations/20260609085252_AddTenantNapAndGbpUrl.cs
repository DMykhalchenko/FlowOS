// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantNapAndGbpUrl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "address_locality",
                schema: "platform",
                table: "tenants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "google_business_profile_url",
                schema: "platform",
                table: "tenants",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "street_address",
                schema: "platform",
                table: "tenants",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telephone",
                schema: "platform",
                table: "tenants",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "address_locality",
                schema: "platform",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "google_business_profile_url",
                schema: "platform",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "street_address",
                schema: "platform",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "telephone",
                schema: "platform",
                table: "tenants");
        }
    }
}

// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionCheckoutVisitor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "checkout_ad_consent",
                schema: "platform",
                table: "subscriptions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "checkout_buyer_id",
                schema: "platform",
                table: "subscriptions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "checkout_client_id",
                schema: "platform",
                table: "subscriptions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "checkout_order_id",
                schema: "platform",
                table: "subscriptions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "checkout_session_id",
                schema: "platform",
                table: "subscriptions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "checkout_ad_consent",
                schema: "platform",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "checkout_buyer_id",
                schema: "platform",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "checkout_client_id",
                schema: "platform",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "checkout_order_id",
                schema: "platform",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "checkout_session_id",
                schema: "platform",
                table: "subscriptions");
        }
    }
}

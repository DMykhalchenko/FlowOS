// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSignInProviderVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sign_in_provider_verifications",
                schema: "platform",
                columns: table => new
                {
                    provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_verified = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    changed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sign_in_provider_verifications", x => x.provider);
                });

            // Google and Telegram already sign people in on prod: the flag arrives as «verified», so no button
            // disappears when the gate ships. Facebook has no row (the development mode of Meta, #4520) and so no
            // button until an operator marks it (DEC-321).
            migrationBuilder.Sql(
                "INSERT INTO platform.sign_in_provider_verifications (provider, is_verified, reason, changed_at_utc) VALUES " +
                "('Google', true, 'Worked before the flag existed (DEC-321)', now()), " +
                "('Telegram', true, 'Worked before the flag existed (DEC-321)', now());");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sign_in_provider_verifications",
                schema: "platform");
        }
    }
}

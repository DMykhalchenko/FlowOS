// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPhoneVerificationCodePurpose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_phone_verification_codes_phone_created_at",
                schema: "platform",
                table: "phone_verification_codes");

            // #5413 — the backfill default is deliberately "" rather than a real PhoneOtpPurpose name.
            // No prior schema recorded which flow minted a row, so a live (unexpired) row at deploy time
            // cannot be attributed correctly, and guessing "PhoneOwnership" — the majority historical
            // caller — would relabel any in-flight AccountKeyPhoneChange row as PhoneOwnership, reopening
            // exactly the cross-purpose collision this migration exists to close: that code would then
            // match the ordinary sign-in door's lookup too. "" matches neither purpose's WHERE clause
            // (server-side string comparison, never deserialized as an enum — FindLatestAsync's query
            // never sees these rows), so a live row from before this deploy fails closed with the
            // already-handled auth.phone_otp_not_found, prompting a resend, rather than failing open into
            // a wrong-purpose match.
            migrationBuilder.AddColumn<string>(
                name: "purpose",
                schema: "platform",
                table: "phone_verification_codes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "ix_phone_verification_codes_phone_purpose_created_at",
                schema: "platform",
                table: "phone_verification_codes",
                columns: new[] { "phone", "purpose", "created_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_phone_verification_codes_phone_purpose_created_at",
                schema: "platform",
                table: "phone_verification_codes");

            migrationBuilder.DropColumn(
                name: "purpose",
                schema: "platform",
                table: "phone_verification_codes");

            migrationBuilder.CreateIndex(
                name: "ix_phone_verification_codes_phone_created_at",
                schema: "platform",
                table: "phone_verification_codes",
                columns: new[] { "phone", "created_at_utc" });
        }
    }
}

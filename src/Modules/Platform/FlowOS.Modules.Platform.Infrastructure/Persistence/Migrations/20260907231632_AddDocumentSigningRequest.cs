// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentSigningRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "document_signing_requests",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    document_version = table.Column<int>(type: "integer", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    provider = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    failure_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finalized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    proof_artifact_storage_ref = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    proof_certificate_subject = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    proof_provider = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    proof_signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    proof_verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    signer_full_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    signer_role = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    signer_tax_identifier = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_kind = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_document_signing_requests", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_document_signing_requests_subscription_id",
                schema: "platform",
                table: "document_signing_requests",
                column: "subscription_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "document_signing_requests",
                schema: "platform");
        }
    }
}

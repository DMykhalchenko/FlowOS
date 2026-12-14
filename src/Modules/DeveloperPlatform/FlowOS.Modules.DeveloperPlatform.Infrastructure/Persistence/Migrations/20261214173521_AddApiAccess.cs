// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddApiAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "redirect_uri",
                schema: "developer_platform",
                table: "app_registrations",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "api_tokens",
                schema: "developer_platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    family_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    rotated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_api_tokens", x => x.id);
                    table.ForeignKey(
                        name: "FK_api_tokens_tenant_app_installations_installation_id",
                        column: x => x.installation_id,
                        principalSchema: "developer_platform",
                        principalTable: "tenant_app_installations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "app_client_secrets",
                schema: "developer_platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_client_secrets", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_client_secrets_app_registrations_app_id",
                        column: x => x.app_id,
                        principalSchema: "developer_platform",
                        principalTable: "app_registrations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "authorization_codes",
                schema: "developer_platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code_challenge = table.Column<string>(type: "character varying(43)", maxLength: 43, nullable: false),
                    redirect_uri = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_authorization_codes", x => x.id);
                    table.ForeignKey(
                        name: "FK_authorization_codes_tenant_app_installations_installation_id",
                        column: x => x.installation_id,
                        principalSchema: "developer_platform",
                        principalTable: "tenant_app_installations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_api_tokens_installation",
                schema: "developer_platform",
                table: "api_tokens",
                column: "installation_id");

            migrationBuilder.CreateIndex(
                name: "ux_api_tokens_hash",
                schema: "developer_platform",
                table: "api_tokens",
                column: "hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_app_client_secrets_app_id",
                schema: "developer_platform",
                table: "app_client_secrets",
                column: "app_id");

            migrationBuilder.CreateIndex(
                name: "ix_authorization_codes_installation",
                schema: "developer_platform",
                table: "authorization_codes",
                column: "installation_id");

            migrationBuilder.CreateIndex(
                name: "ux_authorization_codes_hash",
                schema: "developer_platform",
                table: "authorization_codes",
                column: "hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "api_tokens",
                schema: "developer_platform");

            migrationBuilder.DropTable(
                name: "app_client_secrets",
                schema: "developer_platform");

            migrationBuilder.DropTable(
                name: "authorization_codes",
                schema: "developer_platform");

            migrationBuilder.DropColumn(
                name: "redirect_uri",
                schema: "developer_platform",
                table: "app_registrations");
        }
    }
}

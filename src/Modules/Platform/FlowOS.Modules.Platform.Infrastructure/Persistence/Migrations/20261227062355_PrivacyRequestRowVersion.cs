// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations;

// #13591 / ADR-0029 — `xmin` is a PostgreSQL system column that already exists on every table; this migration only moves the
// EF model snapshot forward. Up/Down are deliberately empty (same precedent as PhoneVerificationCodeRowVersion).
/// <inheritdoc />
public partial class PrivacyRequestRowVersion : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}

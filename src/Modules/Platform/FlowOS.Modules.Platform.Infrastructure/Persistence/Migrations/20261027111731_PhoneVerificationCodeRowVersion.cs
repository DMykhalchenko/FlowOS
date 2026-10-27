// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    // #8829 / ADR-0029 — `xmin` is a PostgreSQL SYSTEM column that already exists on every table; it is not a column this
    // migration creates. It exists only to move the EF model snapshot forward so a future `dotnet ef migrations add`
    // doesn't try to re-add it — Up/Down are deliberately empty. Same precedent as ActOccurrence (#8652), Membership (#8798),
    // SessionInterestRequest (#6234) and Payment (#5064): the scaffolded bodies did `AddColumn<uint>(name: "xmin")`, which
    // targets a reserved system-column name and would fail, so they are removed rather than left to run.
    /// <inheritdoc />
    public partial class PhoneVerificationCodeRowVersion : Migration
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
}

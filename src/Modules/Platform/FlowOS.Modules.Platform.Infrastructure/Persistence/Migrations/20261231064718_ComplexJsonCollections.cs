// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations;

// Two jsonb documents are mapped as complex collections (#13886): the columns and the stored documents stay as they were,
// so there is nothing to run; the migration carries the snapshot.
/// <inheritdoc />
public partial class _20261231064718_ComplexJsonCollections : Migration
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

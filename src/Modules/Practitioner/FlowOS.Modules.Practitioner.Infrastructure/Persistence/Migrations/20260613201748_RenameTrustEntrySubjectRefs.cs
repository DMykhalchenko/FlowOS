// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameTrustEntrySubjectRefs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "signaller_actor_id",
                schema: "practitioner",
                table: "trust_ledger_entries",
                newName: "signaller_subject_ref");

            migrationBuilder.RenameColumn(
                name: "participant_actor_ids",
                schema: "practitioner",
                table: "trust_ledger_entries",
                newName: "subject_refs");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "signaller_subject_ref",
                schema: "practitioner",
                table: "trust_ledger_entries",
                newName: "signaller_actor_id");

            migrationBuilder.RenameColumn(
                name: "subject_refs",
                schema: "practitioner",
                table: "trust_ledger_entries",
                newName: "participant_actor_ids");
        }
    }
}

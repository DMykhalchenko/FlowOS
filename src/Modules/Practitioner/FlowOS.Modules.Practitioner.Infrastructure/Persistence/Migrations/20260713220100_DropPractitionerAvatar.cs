// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropPractitionerAvatar : Migration
    {
        // A face belongs to the PERSON, not to a role (#2681, owner ruling: «залишаємо одне обличчя»).
        //
        // The photo is NOT lost here: the Platform migration `MergePractitionerFaceIntoThePerson` runs
        // BEFORE this one (Program.cs migrates Platform, then Practitioner) and moves the pointer onto
        // `AspNetUsers.avatar_ref`. This drop is the second half of that move, and it must stay second —
        // swapping the order would delete every practitioner's face.
        //
        // The column goes rather than being kept "just in case": two pointers at one image, with no
        // recorded why, is exactly the sibling-aggregate divergence that ate a field from
        // `RecurringSchedule` twice (#2507, #2530).
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "avatar_ref",
                schema: "practitioner",
                table: "practitioner_profiles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "avatar_ref",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);
        }
    }
}

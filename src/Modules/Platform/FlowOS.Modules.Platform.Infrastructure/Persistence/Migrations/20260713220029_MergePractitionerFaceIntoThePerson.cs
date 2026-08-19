// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MergePractitionerFaceIntoThePerson : Migration
    {
        // THE TEACHER'S FACE MOVES TO THE PERSON (#2681, owner ruling 2026-07-14: «залишаємо одне обличчя»).
        //
        // No schema change here — only the data. `PractitionerProfile.avatar_ref` is dropped by the
        // Practitioner migration that runs AFTER this one (Program.cs migrates Platform before
        // Practitioner), so this is the last moment the old pointer can be read. Take the photo before the
        // column that names it is gone.
        //
        // Nothing is copied or re-uploaded: the IMAGE always lived under `MediaScope.ForPlatform(actorId)`,
        // keyed to the human. Only the pointer was filed under a role. This moves the pointer to where the
        // image already was.
        //
        // COALESCE, not overwrite. A teacher may already have a face on the person (they set it at
        // /me/profile, which has written `AspNetUsers.avatar_ref` since #2666). That one is the newer
        // intent and the one they see on their own profile — so the ROLE's photo only fills a person who
        // has none. Overwriting would silently replace a face someone chose with one they may have set
        // long ago on a different screen.
        //
        // Guarded with `to_regclass` for the same reason as #2688: this context also migrates ALONE
        // (`MigrationSmokeTests.Platform_MigratesCleanly`), into a database where `practitioner` does not
        // exist. There, no practitioner has a face to move — so skipping is CORRECT, not a workaround, and
        // the guard says so instead of trusting an order enforced nowhere but Program.cs.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('practitioner.practitioner_profiles') IS NOT NULL THEN
                        UPDATE "AspNetUsers" u
                        SET avatar_ref = p.avatar_ref
                        FROM practitioner.practitioner_profiles p
                        WHERE p.actor_id = u."Id"
                          AND p.avatar_ref IS NOT NULL
                          AND u.avatar_ref IS NULL;
                    END IF;
                END $$;
                """);
        }

        // Irreversible by nature: down-migrating cannot know which faces came from the role and which the
        // person set themselves — the two pointers are one now, which is the entire point. The Practitioner
        // migration re-creates its column empty; a practitioner would re-upload. Said plainly rather than
        // faked with a copy that would hand the role a photo the person chose for themselves.
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}

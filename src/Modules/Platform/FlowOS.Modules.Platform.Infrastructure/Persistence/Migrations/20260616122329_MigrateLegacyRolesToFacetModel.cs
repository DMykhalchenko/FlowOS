// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MigrateLegacyRolesToFacetModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Rename StudioOwner → Host (reuses the existing row; preserves Id and all FK references).
            migrationBuilder.Sql("""
                UPDATE "AspNetRoles"
                SET "Name" = 'Host', "NormalizedName" = 'HOST'
                WHERE "Name" = 'StudioOwner';
                """);

            // Move StudioAdmin users to Host, then delete the StudioAdmin role.
            migrationBuilder.Sql("""
                INSERT INTO "AspNetUserRoles" ("UserId", "RoleId")
                SELECT ur."UserId", host."Id"
                FROM "AspNetUserRoles" ur
                JOIN "AspNetRoles" admin ON admin."Id" = ur."RoleId" AND admin."Name" = 'StudioAdmin'
                JOIN "AspNetRoles" host  ON host."Name" = 'Host'
                WHERE NOT EXISTS (
                    SELECT 1 FROM "AspNetUserRoles" ur2
                    WHERE ur2."UserId" = ur."UserId" AND ur2."RoleId" = host."Id"
                );
                DELETE FROM "AspNetUserRoles"
                WHERE "RoleId" IN (SELECT "Id" FROM "AspNetRoles" WHERE "Name" = 'StudioAdmin');
                DELETE FROM "AspNetRoles" WHERE "Name" = 'StudioAdmin';
                """);

            // Move Receptionist (host staff) users to Host, then delete the Receptionist role.
            // Host staff are not a facet or role; they act as agents of the Host.
            migrationBuilder.Sql("""
                INSERT INTO "AspNetUserRoles" ("UserId", "RoleId")
                SELECT ur."UserId", host."Id"
                FROM "AspNetUserRoles" ur
                JOIN "AspNetRoles" rec  ON rec."Id" = ur."RoleId" AND rec."Name" = 'Receptionist'
                JOIN "AspNetRoles" host ON host."Name" = 'Host'
                WHERE NOT EXISTS (
                    SELECT 1 FROM "AspNetUserRoles" ur2
                    WHERE ur2."UserId" = ur."UserId" AND ur2."RoleId" = host."Id"
                );
                DELETE FROM "AspNetUserRoles"
                WHERE "RoleId" IN (SELECT "Id" FROM "AspNetRoles" WHERE "Name" = 'Receptionist');
                DELETE FROM "AspNetRoles" WHERE "Name" = 'Receptionist';
                """);

            // Rename Instructor → Teacher.
            migrationBuilder.Sql("""
                UPDATE "AspNetRoles"
                SET "Name" = 'Teacher', "NormalizedName" = 'TEACHER'
                WHERE "Name" = 'Instructor';
                """);

            // Rename Client → Student.
            migrationBuilder.Sql("""
                UPDATE "AspNetRoles"
                SET "Name" = 'Student', "NormalizedName" = 'STUDENT'
                WHERE "Name" = 'Client';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rename Host → StudioOwner. StudioAdmin and Receptionist users are now Host;
            // a perfect rollback is not possible — all Host users become StudioOwner.
            migrationBuilder.Sql("""
                UPDATE "AspNetRoles"
                SET "Name" = 'StudioOwner', "NormalizedName" = 'STUDIOOWNER'
                WHERE "Name" = 'Host';
                """);

            // Rename Teacher → Instructor.
            migrationBuilder.Sql("""
                UPDATE "AspNetRoles"
                SET "Name" = 'Instructor', "NormalizedName" = 'INSTRUCTOR'
                WHERE "Name" = 'Teacher';
                """);

            // Rename Student → Client.
            migrationBuilder.Sql("""
                UPDATE "AspNetRoles"
                SET "Name" = 'Client', "NormalizedName" = 'CLIENT'
                WHERE "Name" = 'Student';
                """);
        }
    }
}

// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueConfirmedPhoneIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #5991 — refuse with the COUNT, not with a bare 23505 from CREATE UNIQUE INDEX. Production is
            // cleaned first (#5879 lists the pairs, #5975 repairs them); if this fires, that ordering was skipped.
            migrationBuilder.Sql(@"
DO $$
DECLARE dup_numbers integer;
BEGIN
    SELECT count(*) INTO dup_numbers FROM (
        SELECT ""PhoneNumber"" FROM public.""AspNetUsers""
        WHERE ""PhoneNumberConfirmed"" AND ""PhoneNumber"" IS NOT NULL
        GROUP BY ""PhoneNumber"" HAVING count(*) > 1) d;
    IF dup_numbers > 0 THEN
        RAISE EXCEPTION 'account.confirmed_phone_duplicates: % confirmed phone number(s) are held by more than one account; repair them (#5975) before applying ux_aspnetusers_confirmed_phone (#5991)', dup_numbers;
    END IF;
END $$;");

            migrationBuilder.CreateIndex(
                name: "ux_aspnetusers_confirmed_phone",
                schema: "public",
                table: "AspNetUsers",
                column: "PhoneNumber",
                unique: true,
                filter: "\"PhoneNumberConfirmed\" AND \"PhoneNumber\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_aspnetusers_confirmed_phone",
                schema: "public",
                table: "AspNetUsers");
        }
    }
}

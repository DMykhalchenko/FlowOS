// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-318 / DEC-315 / D37-G3 (#7579): the operator finds an account by the last digits of its number, and an e-mail is only ever shown masked.
public sealed class PersonAccountReaderSearchTests
{
    private static PlatformDbContext ADatabase() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static FlowOSUser Person(string phone, string? email = null)
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone), email);
        user.PhoneNumberConfirmed = true;
        return user;
    }

    [Fact]
    public async Task FourDigits_FindTheAccountWhoseNumberEndsWithThem_AndShowOnlyTheMask()
    {
        await using var db = ADatabase();
        var target = Person("+380501234567");
        db.Users.AddRange(target, Person("+380679999999"), Person("+380631110000"));
        await db.SaveChangesAsync();

        var result = await new PersonAccountReader(db).FindAsync("4567", 10, CancellationToken.None);

        var found = Assert.Single(result.Accounts);
        Assert.Equal(target.Id, found.AccountId);
        Assert.Equal(PlatformAdminLookupKind.Phone, result.Kind);
        Assert.DoesNotContain("380501234567", found.PhoneMasked ?? string.Empty);
        Assert.EndsWith("4567", found.PhoneMasked!.Replace(" ", string.Empty));
    }

    [Fact]
    public async Task ThreeDigits_AreTooFew_AndFindNothing()
    {
        await using var db = ADatabase();
        db.Users.Add(Person("+380501234567"));
        await db.SaveChangesAsync();

        var result = await new PersonAccountReader(db).FindAsync("567", 10, CancellationToken.None);

        Assert.Empty(result.Accounts);
    }

    [Fact]
    public async Task AnEmail_IsReturnedMasked_NeverInFull()
    {
        await using var db = ADatabase();
        db.Users.Add(Person("+380501234567", "nadia@gmail.com"));
        await db.SaveChangesAsync();

        var result = await new PersonAccountReader(db).FindAsync("+380501234567", 10, CancellationToken.None);

        var account = Assert.Single(result.Accounts);
        Assert.Equal("n•••@gmail.com", account.Email);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Account;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12190 (DEC-432) — the one account-identity source, for the four kinds of account a door meets: a phone key, an e-mail key, a Telegram key,
// and an account with no contact at all. Whatever the key is, it is never a contact and never a name.
public sealed class AccountIdentityTests
{
    private const string Phone = "+380671234567";
    private const string Address = "olena@example.com";
    private const long TelegramId = 424242;
    private static readonly DateTimeOffset Anchor = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);

    private static FlowOSUser PhoneKeyed(bool confirmed = true)
    {
        Assert.True(AccountPhoneKey.TryCreate(Phone, out var key));
        var user = FlowOSUser.CreatePlatformUser(key);
        user.PhoneNumberConfirmed = confirmed;
        return user;
    }

    [Fact]
    public void APhoneKey_IsReachedByItsConfirmedPhone_AndHasNoAddress()
    {
        var identity = AccountIdentity.Of(PhoneKeyed(), "Олена");

        Assert.Equal(new AccountIdentity(AccountKeyKind.Phone, Phone, null, "Олена"), identity);
    }

    [Fact]
    public void AnUnconfirmedPhoneOrAddress_IsNoContact()
    {
        var user = PhoneKeyed(confirmed: false);
        user.Email = Address;

        var identity = AccountIdentity.Of(user, null);

        Assert.Null(identity.ConfirmedPhone);
        Assert.Null(identity.ConfirmedEmail);
    }

    [Fact]
    public void AnEMailKey_IsReachedByItsAddress_AndHasNoPhone()
    {
        var identity = AccountIdentity.Of(FlowOSUser.CreateEmailKeyedUser(Address), "Олена");

        Assert.Equal(new AccountIdentity(AccountKeyKind.Email, null, Address, "Олена"), identity);
    }

    [Fact]
    public void ATelegramKey_IsNeitherAContactNorAName()
    {
        var user = FlowOSUser.CreateTelegramKeyedUser(TelegramId);

        var identity = AccountIdentity.Of(user, null);

        Assert.Equal(new AccountIdentity(AccountKeyKind.Telegram, null, null, null), identity);
        Assert.Equal("Без імені", identity.NameOr("Без імені"));
        Assert.DoesNotContain(user.UserName!, identity.NameOr("Без імені"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void AnAccountWithNoName_IsUnnamed_NeverItsKey(string? displayName)
    {
        var identity = AccountIdentity.Of(PhoneKeyed(), displayName);

        Assert.Null(identity.DisplayName);
        Assert.Equal("Без імені", identity.NameOr("Без імені"));
    }

    [Fact]
    public async Task TheReader_NamesTheAccountByItsStudentProfile_ThenItsPractitionerProfile()
    {
        var actor = PlatformActorId.New();
        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(actor, Arg.Any<CancellationToken>())
            .Returns(new StudentProfileDto(Guid.NewGuid(), actor.Value, " Ірина ", "Active", [], false, null, Anchor));

        var identity = await Reader(FlowOSUser.CreateTelegramKeyedUser(TelegramId), students).ReadAsync(actor, CancellationToken.None);

        Assert.Equal(new AccountIdentity(AccountKeyKind.Telegram, null, null, "Ірина"), identity);
    }

    [Fact]
    public async Task TheReader_OfAnAccountThatIsGone_IsNull()
    {
        Assert.Null(await Reader(null, Substitute.For<IStudentClient>()).ReadAsync(PlatformActorId.New(), CancellationToken.None));
    }

    private static AccountIdentityReader Reader(FlowOSUser? account, IStudentClient students)
    {
        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(Arg.Any<string>()).Returns(account);

        var services = new ServiceCollection();
        services.AddSingleton(users);
        services.AddSingleton(students);
        services.AddSingleton(Substitute.For<IPractitionerClient>());
        return new AccountIdentityReader(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }
}

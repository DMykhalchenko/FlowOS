// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

namespace FlowOS.Tests.Component;

// #12190 (DEC-432) — the public doors (booking, the queue, a reschedule, a membership, the Telegram bot) all make the space's client through
// this one command, so it is tested here for the four kinds of account a door meets. Whatever the key is, it is never sent as an address
// or as a name; an unconfirmed address is no address (#11606); with no address, the phone key is how the space reaches them (DEC-133).
public sealed class LinkedClientCommandLookupTests
{
    private const string Phone = "+380671234567";
    private const string Address = "olena@example.com";
    private const long TelegramId = 424242;
    private static readonly DateTimeOffset Anchor = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Space = TenantId.New();

    public static TheoryData<string, string?, string?, string?> Kinds => new()
    {
        // kind, the address sent, the phone sent, the name sent
        { "phone", null, Phone, "Олена" },
        { "email", Address, null, "Олена" },
        { "telegram", null, null, "Олена" },
        { "no-contact", null, null, null },
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task EveryKindOfAccount_MakesTheClientFromItsConfirmedContactsAndName_NeverFromItsKey(
        string kind, string? address, string? phone, string? name)
    {
        var user = Account(kind);
        var actor = new PlatformActorId(user.Id);

        var command = await Lookup(user, name).ForAsync(Space, actor, ClientOrigin.Booking, CancellationToken.None);

        Assert.Equal(new ResolveOrCreateLinkedClientCommand(Space, actor, address, name, phone, ClientOrigin.Booking), command);
        if (kind is "telegram" or "no-contact")
            Assert.DoesNotContain(user.UserName!, $"{command.Email}|{command.Phone}|{command.DisplayName}", StringComparison.Ordinal);
    }

    // The Telegram bot builds its client with the same rule, from the account it has already read.
    [Fact]
    public void TheTelegramPath_BuildsTheSameCommand_ForATelegramKeyedAccount()
    {
        var user = Account("telegram");
        var actor = new PlatformActorId(user.Id);

        var command = LinkedClientCommandLookup.Build(Space, actor, user, displayName: null, ClientOrigin.Booking);

        Assert.Equal(new ResolveOrCreateLinkedClientCommand(Space, actor, null, null, null, ClientOrigin.Booking), command);
    }

    [Fact]
    public async Task AnAddressTypedButNeverConfirmed_IsNotSent_AndThePhoneKeyReachesThem()
    {
        var user = Account("phone");
        user.Email = Address;
        var actor = new PlatformActorId(user.Id);

        var command = await Lookup(user, "Олена").ForAsync(Space, actor, ClientOrigin.Membership, CancellationToken.None);

        Assert.Equal((null, Phone), (command.Email, command.Phone));
    }

    private static FlowOSUser Account(string kind)
    {
        switch (kind)
        {
            case "phone":
                var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(Phone));
                user.PhoneNumberConfirmed = true;
                return user;
            case "email":
                return FlowOSUser.CreateEmailKeyedUser(Address);
            case "telegram":
            case "no-contact":
                return FlowOSUser.CreateTelegramKeyedUser(TelegramId);
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }
    }

    private static LinkedClientCommandLookup Lookup(FlowOSUser account, string? name)
    {
        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(account.Id.ToString()).Returns(account);
        var students = Substitute.For<IStudentClient>();
        if (name is not null)
        {
            students.GetOwnProfileAsync(new PlatformActorId(account.Id), Arg.Any<CancellationToken>())
                .Returns(new StudentProfileDto(Guid.NewGuid(), account.Id, name, "Active", [], false, null, Anchor));
        }

        var services = new ServiceCollection();
        services.AddSingleton(users);
        services.AddSingleton(students);
        services.AddSingleton(Substitute.For<IPractitionerClient>());
        return new LinkedClientCommandLookup(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }
}

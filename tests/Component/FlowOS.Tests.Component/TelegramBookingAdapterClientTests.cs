// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Identity;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12192 (#11606, DEC-133) — the bot makes the space's client from the account it has read, as every web door does through
// LinkedClientCommandLookup: an address typed into an account and never confirmed is no address. Sent anyway, the CRM would link this
// person to ANOTHER person's record that carries the same address. These tests drive the adapter's own step, so a return to
// `user.Email` there goes red even while LinkedClientCommandLookupTests stay green.
public sealed class TelegramBookingAdapterClientTests
{
    private const string Phone = "+380671234567";
    private const string Address = "olena@example.com";
    private static readonly TenantId Space = TenantId.New();

    [Fact]
    public async Task AnAddressTypedButNeverConfirmed_DoesNotLinkTheBooker_ToTheRecordThatCarriesIt()
    {
        var other = Client.Create(Space, "Олена", "Інша", email: Address, gdprConsentGiven: true);
        var user = PhoneAccount();
        user.Email = Address;
        var (adapter, added) = Adapter(user, recordWithTheAddress: other);

        var clientId = await adapter.ResolveOrCreateClientAsync(Space, new PlatformActorId(user.Id), CancellationToken.None);

        Assert.Null(other.LinkedActorId);
        var created = Assert.Single(added);
        Assert.Equal(created.Id.Value, clientId);
        Assert.Equal((null, Phone), (created.Email, created.Phone));
    }

    [Fact]
    public async Task AConfirmedAddress_LinksTheBooker_ToTheRecordThatCarriesIt()
    {
        var other = Client.Create(Space, "Олена", "Інша", email: Address, gdprConsentGiven: true);
        var user = PhoneAccount();
        user.Email = Address;
        user.EmailConfirmed = true;
        var (adapter, added) = Adapter(user, recordWithTheAddress: other);

        var clientId = await adapter.ResolveOrCreateClientAsync(Space, new PlatformActorId(user.Id), CancellationToken.None);

        Assert.Equal(new PlatformActorId(user.Id), other.LinkedActorId);
        Assert.Equal(other.Id.Value, clientId);
        Assert.Empty(added);
    }

    private static FlowOSUser PhoneAccount()
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(Phone));
        user.PhoneNumberConfirmed = true;
        return user;
    }

    private static (TelegramBookingAdapter Adapter, List<Client> Added) Adapter(FlowOSUser account, Client recordWithTheAddress)
    {
        var added = new List<Client>();
        var clients = Substitute.For<IClientRepository>();
        clients.FindByLinkedActorAsync(Arg.Any<TenantId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns((Client?)null);
        clients.FindByEmailAsync(Space, Address, Arg.Any<CancellationToken>()).Returns(recordWithTheAddress);
        clients.AddAsync(Arg.Do<Client>(added.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(account.Id.ToString()).Returns(account);

        var adapter = new TelegramBookingAdapter(
            createBooking: null!, cancelBooking: null!, getClientBookings: null!, bookingRepository: null!, slotRepository: null!,
            clients: clients, resolveClient: new ResolveOrCreateLinkedClientHandler(clients),
            isSlotInstructor: null!,
            users: users, students: Substitute.For<IStudentClient>(), practitioners: Substitute.For<IPractitionerClient>(),
            usableMembership: null!, tenantStatus: null!, checkout: null!, configuration: null!, actorBooker: null!, trials: null!, waitlist: null!, acceptPromotion: null!, clock: TimeProvider.System);
        return (adapter, added);
    }
}

using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.Identity;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11922 — the one rule the participant handlers share: Email is requested only for a client who has an address, and the address is the
// one the letter is written to — the ACCOUNT's for a client linked to an account, the client's own only for one with no account.
public sealed class ClientEmailAddressTests
{
    private static readonly NotificationChannel[] Channels = [NotificationChannel.InApp, NotificationChannel.Email, NotificationChannel.Telegram];
    private static readonly NotificationChannel[] WithoutEmail = [NotificationChannel.InApp, NotificationChannel.Telegram];

    private static UserManager<FlowOSUser> Users(PlatformActorId actor, string? accountEmail, bool confirmed = true)
    {
        var users = Substitute.For<UserManager<FlowOSUser>>(
            Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        var account = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671234567"));
        account.Email = accountEmail;
        account.EmailConfirmed = confirmed;
        users.FindByIdAsync(actor.Value.ToString()).Returns(account);
        return users;
    }

    [Fact]
    public async Task AnUnlinkedClientWithAnAddress_KeepsEveryChannel()
    {
        var client = Client.Create(TenantId.New(), "Ірина", "К", "ira@example.test", gdprConsentGiven: true);

        Assert.Equal(Channels, await ClientEmailAddress.RequestableAsync(client, Channels, null, default));
    }

    [Fact]
    public async Task AClientWithNoAddressAndNoAccount_LosesEmailAndKeepsTheRest()
    {
        var client = Client.CreateLinked(TenantId.New(), PlatformActorId.New(), null, "Ірина", phone: "+380671234567");

        Assert.Equal(WithoutEmail, await ClientEmailAddress.RequestableAsync(client, Channels, null, default));
    }

    // The case the first version of this change got wrong: the snapshot on the client is null, but the person has since put an address on
    // their account, and delivery reads the account.
    [Fact]
    public async Task ALinkedClientWhoseAccountHasAnAddress_KeepsEmail_WhateverTheSnapshotSays()
    {
        var actor = PlatformActorId.New();
        var client = Client.CreateLinked(TenantId.New(), actor, null, "Ірина", phone: "+380671234567");

        Assert.Equal(Channels, await ClientEmailAddress.RequestableAsync(client, Channels, Users(actor, "later@example.test"), default));
    }

    // #12190 (owner 05.12) — an account is written to only at a CONFIRMED address: one typed and never confirmed makes e-mail unrequestable.
    [Fact]
    public async Task ALinkedClientWhoseAccountAddressWasNeverConfirmed_LosesEmail()
    {
        var actor = PlatformActorId.New();
        var client = Client.CreateLinked(TenantId.New(), actor, null, "Ірина", phone: "+380671234567");

        Assert.Equal(WithoutEmail, await ClientEmailAddress.RequestableAsync(client, Channels, Users(actor, "typed@example.test", confirmed: false), default));
    }

    [Fact]
    public async Task ALinkedClientWhoseAccountHasNoAddress_LosesEmail_EvenWithASnapshot()
    {
        var actor = PlatformActorId.New();
        var client = Client.CreateLinked(TenantId.New(), actor, "old@example.test", "Ірина");

        Assert.Equal(WithoutEmail, await ClientEmailAddress.RequestableAsync(client, Channels, Users(actor, null), default));
    }

    [Fact]
    public async Task NoClientAtAll_IsNotAskedForEmail()
    {
        Assert.DoesNotContain(NotificationChannel.Email, await ClientEmailAddress.RequestableAsync(null, Channels, null, default));
    }
}

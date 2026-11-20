// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

// #11044 — the phone of a linked client follows the account's confirmed one on every booking, except where the space typed its own.
public sealed class ClientAccountPhoneTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const string Typed = "+380501234567";
    private const string FromAccount = "+380671112233";
    private const string Newer = "+380931112233";

    private static Client LinkedWithoutPhone(PlatformActorId actor)
    {
        var client = Client.Create(Tenant, "Олена", "Коваль", "olena@example.com", gdprConsentGiven: true);
        client.Link(actor);
        return client;
    }

    [Fact]
    public void ABlankPhone_IsFilledFromTheAccount_AndMarkedAsTheAccounts()
    {
        var actor = PlatformActorId.New();
        var client = LinkedWithoutPhone(actor);

        var changed = client.SyncAccountPhone(FromAccount);

        Assert.True(changed);
        Assert.Equal(FromAccount, client.Phone);
        Assert.True(client.PhoneFromAccount);
    }

    [Fact]
    public void ANumberThatCameFromTheAccount_FollowsTheAccountToItsNewestNumber()
    {
        var client = LinkedWithoutPhone(PlatformActorId.New());
        client.SyncAccountPhone(FromAccount);

        var changed = client.SyncAccountPhone(Newer);

        Assert.True(changed);
        Assert.Equal(Newer, client.Phone);
        Assert.True(client.PhoneFromAccount);
    }

    [Fact]
    public void ANumberTheSpaceTyped_IsNeverOverwrittenByTheAccount()
    {
        var actor = PlatformActorId.New();
        var client = Client.Create(Tenant, "Олена", "Коваль", "olena@example.com", Typed, gdprConsentGiven: true);
        client.Link(actor, FromAccount);

        var changed = client.SyncAccountPhone(Newer);

        Assert.False(changed);
        Assert.Equal(Typed, client.Phone);
        Assert.False(client.PhoneFromAccount);
    }

    [Fact]
    public void AnAccountNumberTheSpaceThenChanged_BecomesTheSpacesOwn_AndStaysPut()
    {
        var client = LinkedWithoutPhone(PlatformActorId.New());
        client.SyncAccountPhone(FromAccount);

        client.UpdateProfile("Олена", "Коваль", "olena@example.com", Typed);
        var changed = client.SyncAccountPhone(Newer);

        Assert.False(changed);
        Assert.Equal(Typed, client.Phone);
        Assert.False(client.PhoneFromAccount);
    }

    [Fact]
    public void SavingTheProfileWithTheSameNumber_KeepsItsSource()
    {
        var client = LinkedWithoutPhone(PlatformActorId.New());
        client.SyncAccountPhone(FromAccount);

        client.UpdateProfile("Олена", "Коваль", "olena@example.com", FromAccount);

        Assert.True(client.PhoneFromAccount);
    }

    [Fact]
    public void TheSameNumber_ChangesNothing()
    {
        var client = LinkedWithoutPhone(PlatformActorId.New());
        client.SyncAccountPhone(FromAccount);

        Assert.False(client.SyncAccountPhone(FromAccount));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a phone")]
    public void NoPhoneOrOneThatDoesNotParse_ChangesNothing(string? handedIn)
    {
        var client = LinkedWithoutPhone(PlatformActorId.New());

        Assert.False(client.SyncAccountPhone(handedIn));
        Assert.Null(client.Phone);
        Assert.False(client.PhoneFromAccount);
    }

    [Fact]
    public void AClientWithNoAccount_IsNotGivenOne()
    {
        var client = Client.Create(Tenant, "Олена", "Коваль", "olena@example.com", gdprConsentGiven: true);

        Assert.False(client.SyncAccountPhone(FromAccount));
        Assert.Null(client.Phone);
    }

    [Fact]
    public void ALinkedClientCreatedWithThePhone_RecordsItAsTheAccounts()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), "olena@example.com", "Олена Коваль", FromAccount);

        Assert.True(client.PhoneFromAccount);
        Assert.True(client.SyncAccountPhone(Newer));
        Assert.Equal(Newer, client.Phone);
    }

    [Fact]
    public void LinkingToAnAccountThatHasAPhone_RecordsItAsTheAccounts_WhenTheRecordHadNone()
    {
        var client = Client.Create(Tenant, "Олена", "Коваль", "olena@example.com", gdprConsentGiven: true);

        client.Link(PlatformActorId.New(), FromAccount);

        Assert.True(client.PhoneFromAccount);
    }

    [Fact]
    public void TheMergedAwayPhone_KeepsItsSourceOnTheSurvivor()
    {
        var actor = PlatformActorId.New();
        var survivor = LinkedWithoutPhone(actor);
        var retired = Client.CreateLinked(Tenant, actor, "olena.k@example.com", "Олена Коваль", FromAccount);

        survivor.MergeFrom(retired, new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal(FromAccount, survivor.Phone);
        Assert.True(survivor.PhoneFromAccount);
    }
}

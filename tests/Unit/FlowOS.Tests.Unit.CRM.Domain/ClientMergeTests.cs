// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

// #7486 / DEC-277 item 5 — the host folds one client into another. The refusals happen before anything changes, and what stays is a
// tombstone that points at the survivor.
public sealed class ClientMergeTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static Client Plain(string first, string email) => Client.Create(Tenant, first, "Коваль", email, null, gdprConsentGiven: true);

    [Fact]
    public void TheRetiredClient_BecomesATombstonePointingAtTheSurvivor()
    {
        var survivor = Plain("Олена", "olena@example.com");
        var retired = Plain("Олена", "olena.k@example.com");

        survivor.MergeFrom(retired, Now);

        Assert.Equal(survivor.Id, retired.MergedIntoClientId);
        Assert.True(retired.IsErased);
        Assert.Null(retired.Phone);
        Assert.NotEqual("olena.k@example.com", retired.Email);
        Assert.Null(survivor.MergedIntoClientId);
        Assert.False(survivor.IsErased);
    }

    [Fact]
    public void TheEventNamesBothClients_AndErasesTheRetiredProjection()
    {
        var survivor = Plain("Олена", "olena@example.com");
        var retired = Plain("Олена", "olena.k@example.com");

        survivor.MergeFrom(retired, Now);

        var merged = Assert.Single(survivor.DomainEvents.OfType<ClientsMerged>());
        Assert.Equal(survivor.Id, merged.SurvivorClientId);
        Assert.Equal(retired.Id, merged.RetiredClientId);
        Assert.Equal(retired.Id.Value, merged.ErasedSubject.Id);
        Assert.Empty(retired.DomainEvents.OfType<ClientDataErased>());
    }

    [Fact]
    public void TheRetiredNote_IsAppendedWithItsNameAndDate_AndNeverReplacesTheSurvivors()
    {
        var survivor = Plain("Олена", "olena@example.com");
        survivor.SetNote("alergic to nuts");
        var retired = Plain("Оля", "olya@example.com");
        retired.SetNote("prefers mornings");

        survivor.MergeFrom(retired, Now);

        Assert.StartsWith("alergic to nuts", survivor.PrivateNote);
        Assert.Contains("Оля Коваль <olya@example.com>, 2026-11-20: prefers mornings", survivor.PrivateNote);
        Assert.Null(retired.PrivateNote);
    }

    [Fact]
    public void AClientIsNeverMergedIntoItself()
    {
        var client = Plain("Олена", "olena@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => client.MergeFrom(client, Now));

        Assert.Equal("crm.merge_same_client", ex.Message);
    }

    [Fact]
    public void ATombstone_CannotBeMergedAgain_InEitherRole()
    {
        var survivor = Plain("Олена", "olena@example.com");
        var retired = Plain("Оля", "olya@example.com");
        survivor.MergeFrom(retired, Now);
        var third = Plain("Ольга", "olga@example.com");

        Assert.Equal("crm.client_already_merged", Assert.Throws<InvalidOperationException>(() => third.MergeFrom(retired, Now)).Message);
        Assert.Equal("crm.client_already_merged", Assert.Throws<InvalidOperationException>(() => retired.MergeFrom(third, Now)).Message);
    }

    [Fact]
    public void ALinkedClient_IsNeverMergedIntoADifferentActor()
    {
        var survivor = Client.CreateLinked(Tenant, PlatformActorId.New(), "a@example.com", "A");
        var retired = Client.CreateLinked(Tenant, PlatformActorId.New(), "b@example.com", "B");

        var ex = Assert.Throws<InvalidOperationException>(() => survivor.MergeFrom(retired, Now));

        Assert.Equal("crm.merge_actors_differ", ex.Message);
        Assert.Null(retired.MergedIntoClientId);
    }

    [Fact]
    public void ALinkedClient_CannotBeFoldedIntoOneWithNoLink()
    {
        var survivor = Plain("Олена", "olena@example.com");
        var retired = Client.CreateLinked(Tenant, PlatformActorId.New(), "b@example.com", "B");

        var ex = Assert.Throws<InvalidOperationException>(() => survivor.MergeFrom(retired, Now));

        Assert.Equal("crm.merge_survivor_not_linked", ex.Message);
    }

    [Fact]
    public void AnUnlinkedClient_CanBeFoldedIntoALinkedOne()
    {
        var survivor = Client.CreateLinked(Tenant, PlatformActorId.New(), "a@example.com", "A");
        var retired = Plain("Оля", "olya@example.com");

        survivor.MergeFrom(retired, Now);

        Assert.NotNull(survivor.LinkedActorId);
        Assert.Equal(survivor.Id, retired.MergedIntoClientId);
    }

    [Fact]
    public void ABlockedClient_IsNeverDissolvedIntoAnUnblockedOne_ButTheReverseIsFine()
    {
        var blocked = Plain("Олена", "olena@example.com");
        blocked.Block();
        var plain = Plain("Оля", "olya@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => plain.MergeFrom(blocked, Now));
        Assert.Equal("crm.merge_blocked_into_active", ex.Message);

        blocked.MergeFrom(plain, Now);
        Assert.Equal(ClientStatus.Blocked, blocked.Status);
    }

    [Fact]
    public void AClientOfAnotherSpace_ReadsAsNotFound()
    {
        var survivor = Plain("Олена", "olena@example.com");
        var stranger = Client.Create(TenantId.New(), "Оля", "Коваль", "olya@example.com", null, gdprConsentGiven: true);

        var ex = Assert.Throws<InvalidOperationException>(() => survivor.MergeFrom(stranger, Now));

        Assert.Equal("crm.client_not_found", ex.Message);
    }

    [Fact]
    public void MarketingConsent_IsNeverCarriedOver_BecauseNoConsentAlsoMeansWithdrawn()
    {
        var survivor = Plain("Олена", "olena@example.com");
        var retired = Plain("Оля", "olya@example.com");
        retired.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, MarketingConsentBasis.TurnedOn, Now);

        survivor.MergeFrom(retired, Now);

        Assert.Null(survivor.MarketingConsent);
    }

    [Fact]
    public void ThePhoneTheSurvivorLacks_MovesWithItsUnconfirmedFlag()
    {
        var survivor = Plain("Олена", "olena@example.com");
        var retired = Client.Create(Tenant, "Оля", string.Empty, null, "+380501234567", gdprConsentGiven: true,
            lastNameOptional: true, origin: ClientOrigin.Guest, phoneUnconfirmed: true);

        survivor.MergeFrom(retired, Now);

        Assert.Equal("+380501234567", survivor.Phone);
        Assert.True(survivor.IsPhoneUnconfirmed);
        Assert.Null(retired.Phone);
    }

    [Fact]
    public void APhoneTheSurvivorHas_IsKept_AndTheRetiredEmailIsKeptInTheNote()
    {
        var survivor = Client.Create(Tenant, "Олена", "Коваль", "olena@example.com", "+380501111111", gdprConsentGiven: true);
        var retired = Client.Create(Tenant, "Оля", "Коваль", "olya@example.com", "+380672222222", gdprConsentGiven: true);

        survivor.MergeFrom(retired, Now);

        Assert.Equal("+380501111111", survivor.Phone);
        Assert.False(survivor.IsPhoneUnconfirmed);
        Assert.Contains("<olya@example.com>, 2026-11-20", survivor.PrivateNote);
    }
}

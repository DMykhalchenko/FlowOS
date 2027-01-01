using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

// DEC-281 item 2 (D28-B2, K4) — «Новини простору»: a separate consent, off by default, on the Client; withdrawn at once; cleared on erase.
public sealed class ClientMarketingConsentTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);

    private static Client AClient() => Client.Create(TenantId.New(), "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

    [Fact]
    public void ANewClient_HasNoMarketingConsent_ByDefault()
        => Assert.Null(AClient().MarketingConsent);

    [Theory]
    [InlineData(MarketingConsentChannel.PublicPage)]
    [InlineData(MarketingConsentChannel.Widget)]
    public void Give_StoresTimeVersionAndDoor_AndRaisesTheEvent(MarketingConsentChannel channel)
    {
        var client = AClient();

        client.GiveMarketingConsent(3, channel, MarketingConsentBasis.TurnedOn, Now);

        Assert.Equal(new MarketingConsent(Now, 3, channel), client.MarketingConsent);
        Assert.True(Assert.Single(client.DomainEvents.OfType<ClientMarketingConsentChanged>()).Given);
    }

    [Fact]
    public void GivingTwice_KeepsTheFirstConsent_AndRaisesNothingMore()
    {
        var client = AClient();
        client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, MarketingConsentBasis.TurnedOn, Now);

        client.GiveMarketingConsent(2, MarketingConsentChannel.Widget, MarketingConsentBasis.TurnedOn, Now.AddDays(1));

        Assert.Equal(new MarketingConsent(Now, 1, MarketingConsentChannel.PublicPage), client.MarketingConsent);
        Assert.Single(client.DomainEvents.OfType<ClientMarketingConsentChanged>());
    }

    [Fact]
    public void Withdraw_TakesEffectAtOnce_AndIsIdempotent()
    {
        var client = AClient();
        client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, MarketingConsentBasis.TurnedOn, Now);

        client.WithdrawMarketingConsent(Now.AddHours(1));
        client.WithdrawMarketingConsent(Now.AddHours(2));

        Assert.Null(client.MarketingConsent);
        Assert.Equal([true, false], client.DomainEvents.OfType<ClientMarketingConsentChanged>().Select(e => e.Given));
    }

    [Fact]
    public void WithdrawingWhenThereIsNone_RaisesNothing()
    {
        var client = AClient();

        client.WithdrawMarketingConsent(Now);

        Assert.Empty(client.DomainEvents.OfType<ClientMarketingConsentChanged>());
    }

    [Fact]
    public void Erase_ClearsTheConsent_AndAnErasedClientCannotGiveOne()
    {
        var client = AClient();
        client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, MarketingConsentBasis.TurnedOn, Now);

        client.Erase(Now.AddDays(1));

        Assert.Null(client.MarketingConsent);
        var ex = Assert.Throws<InvalidOperationException>(() => client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, MarketingConsentBasis.TurnedOn, Now.AddDays(2)));
        Assert.Equal("crm.client_erased", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void TheVersionMustBeAtLeastOne(int version)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new MarketingConsent(Now, version, MarketingConsentChannel.Widget));

        Assert.Equal("crm.marketing_consent_version_invalid", ex.Message);
    }

    [Fact]
    public void TheDoorMustBeKnown_AndTheNumbersAreAppendOnly()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new MarketingConsent(Now, 1, (MarketingConsentChannel)99));

        Assert.Equal("crm.marketing_consent_channel_invalid", ex.Message);
        Assert.Equal((1, 2), ((int)MarketingConsentChannel.PublicPage, (int)MarketingConsentChannel.Widget));
    }

    [Fact]
    public void TheConsentSurvivesTheJsonRoundTripThePersistenceUses()
    {
        var consent = new MarketingConsent(Now, 2, MarketingConsentChannel.Widget);

        var back = System.Text.Json.JsonSerializer.Deserialize<MarketingConsent>(System.Text.Json.JsonSerializer.Serialize(consent, (System.Text.Json.JsonSerializerOptions?)null), (System.Text.Json.JsonSerializerOptions?)null);

        Assert.Equal(consent, back);
    }
}

// DEC-457 (#14021) — the switch is on by default: what was left on is recorded apart from what the person turned on, and a refusal is remembered.
public sealed class ClientNewsSwitchLeftOnTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static Client AClient() => Client.Create(TenantId.New(), "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

    private static void Give(Client client, MarketingConsentBasis basis, int day) =>
        client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, basis, Now.AddDays(day));

    [Fact]
    public void ASwitchLeftOn_IsRecordedAsLeftOn()
    {
        var client = AClient();

        Give(client, MarketingConsentBasis.LeftOn, 0);

        Assert.Equal(MarketingConsentBasis.LeftOn, client.MarketingConsent!.Basis);
        Assert.True(Assert.Single(client.DomainEvents.OfType<ClientMarketingConsentChanged>()).Given);
    }

    [Fact]
    public void ThePersonsOwnSwitch_ReplacesOneLeftOn_AndRaisesNothingMore()
    {
        var client = AClient();
        Give(client, MarketingConsentBasis.LeftOn, 0);

        Give(client, MarketingConsentBasis.TurnedOn, 1);

        Assert.Equal(new MarketingConsent(Now.AddDays(1), 1, MarketingConsentChannel.PublicPage, MarketingConsentBasis.TurnedOn), client.MarketingConsent);
        Assert.Single(client.DomainEvents.OfType<ClientMarketingConsentChanged>());
    }

    [Fact]
    public void ASwitchLeftOn_NeverReplacesThePersonsOwn()
    {
        var client = AClient();
        Give(client, MarketingConsentBasis.TurnedOn, 0);

        Give(client, MarketingConsentBasis.LeftOn, 1);

        Assert.Equal((Now, MarketingConsentBasis.TurnedOn), (client.MarketingConsent!.GivenAtUtc, client.MarketingConsent.Basis));
    }

    [Fact]
    public void AfterARefusal_ASwitchLeftOnDoesNotSubscribeAgain_ButOneTurnedOnDoes()
    {
        var client = AClient();
        Give(client, MarketingConsentBasis.LeftOn, 0);
        client.WithdrawMarketingConsent(Now.AddDays(1));

        Give(client, MarketingConsentBasis.LeftOn, 2);

        Assert.Null(client.MarketingConsent);
        Assert.Equal(Now.AddDays(1), client.MarketingRefusedAt);

        Give(client, MarketingConsentBasis.TurnedOn, 3);

        Assert.Equal(MarketingConsentBasis.TurnedOn, client.MarketingConsent!.Basis);
        Assert.Null(client.MarketingRefusedAt);
    }

    [Fact]
    public void ARecordWrittenBeforeTheDefaultChanged_ReadsAsTurnedOn()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<MarketingConsent>(
            """{"GivenAtUtc":"2026-11-16T09:00:00+00:00","Version":1,"Channel":1}""", (System.Text.Json.JsonSerializerOptions?)null);

        Assert.Equal(MarketingConsentBasis.TurnedOn, old!.Basis);
    }

    [Fact]
    public void TheBasisMustBeKnown_AndItsNumbersAreAppendOnly()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new MarketingConsent(Now, 1, MarketingConsentChannel.Widget, (MarketingConsentBasis)9));

        Assert.Equal("crm.marketing_consent_basis_invalid", ex.Message);
        Assert.Equal((1, 2), ((int)MarketingConsentBasis.TurnedOn, (int)MarketingConsentBasis.LeftOn));
    }

    [Fact]
    public void Erase_ForgetsTheRefusalToo()
    {
        var client = AClient();
        Give(client, MarketingConsentBasis.LeftOn, 0);
        client.WithdrawMarketingConsent(Now.AddDays(1));

        client.Erase(Now.AddDays(2));

        Assert.Null(client.MarketingRefusedAt);
    }

    [Theory]
    [InlineData(MarketingConsentBasis.LeftOn, 2, false)]
    [InlineData(MarketingConsentBasis.TurnedOn, 2, true)]
    [InlineData(MarketingConsentBasis.TurnedOn, 0, false)]
    public void AMerge_CarriesTheRefusal_UnlessThePersonTurnedTheSwitchOnLaterOnTheCardThatStays(MarketingConsentBasis survivors, int givenOnDay, bool kept)
    {
        var survivor = AClient();
        var retired = Client.Create(survivor.TenantId, "Ana", "Doe", "ana.two@example.com", gdprConsentGiven: true);
        Give(retired, MarketingConsentBasis.LeftOn, 0);
        retired.WithdrawMarketingConsent(Now.AddDays(1));
        Give(survivor, survivors, givenOnDay);

        survivor.MergeFrom(retired, Now.AddDays(3));

        Assert.Equal(kept, survivor.MarketingConsent is not null);
        Assert.Equal(kept ? null : Now.AddDays(1), survivor.MarketingRefusedAt);
        Assert.Null(retired.MarketingRefusedAt);
    }
}

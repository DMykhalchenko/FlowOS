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

        client.GiveMarketingConsent(3, channel, Now);

        Assert.Equal(new MarketingConsent(Now, 3, channel), client.MarketingConsent);
        Assert.True(Assert.Single(client.DomainEvents.OfType<ClientMarketingConsentChanged>()).Given);
    }

    [Fact]
    public void GivingTwice_KeepsTheFirstConsent_AndRaisesNothingMore()
    {
        var client = AClient();
        client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, Now);

        client.GiveMarketingConsent(2, MarketingConsentChannel.Widget, Now.AddDays(1));

        Assert.Equal(new MarketingConsent(Now, 1, MarketingConsentChannel.PublicPage), client.MarketingConsent);
        Assert.Single(client.DomainEvents.OfType<ClientMarketingConsentChanged>());
    }

    [Fact]
    public void Withdraw_TakesEffectAtOnce_AndIsIdempotent()
    {
        var client = AClient();
        client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, Now);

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
        client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, Now);

        client.Erase(Now.AddDays(1));

        Assert.Null(client.MarketingConsent);
        var ex = Assert.Throws<InvalidOperationException>(() => client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, Now.AddDays(2)));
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

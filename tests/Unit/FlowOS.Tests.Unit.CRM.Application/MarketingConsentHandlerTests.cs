// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// DEC-281 item 2 — «Новини простору»: a mailing of the space skips a client without the consent, and a withdrawal by link takes effect at once.
public sealed class MarketingConsentHandlerTests
{
    private static readonly TenantId Space = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);

    private static Client AClient(string email, TenantId? space = null) => Client.Create(space ?? Space, "Ana", "Doe", email, gdprConsentGiven: true);

    private static async Task<FakeClientRepository> WithAsync(params Client[] clients)
    {
        var repo = new FakeClientRepository();
        foreach (var client in clients)
            await repo.AddAsync(client, default);
        return repo;
    }

    [Fact]
    public async Task AMailing_SkipsAClientWithoutTheConsent_AndKeepsOneWith()
    {
        var consenting = AClient("a@example.com");
        consenting.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, Now);
        var silent = AClient("b@example.com");
        var repo = await WithAsync(consenting, silent);

        var recipients = await new FilterMarketingRecipientsHandler(repo)
            .HandleAsync(new FilterMarketingRecipientsQuery(Space, [consenting.Id, silent.Id]), default);

        Assert.Equal([consenting.Id], recipients);
    }

    [Fact]
    public async Task AMailing_NeverReachesAnErasedOrBlockedClient_EvenWithAConsentOnTheRow()
    {
        var blocked = AClient("c@example.com");
        blocked.GiveMarketingConsent(1, MarketingConsentChannel.Widget, Now);
        blocked.Block();
        var repo = await WithAsync(blocked);

        var recipients = await new FilterMarketingRecipientsHandler(repo)
            .HandleAsync(new FilterMarketingRecipientsQuery(Space, [blocked.Id]), default);

        Assert.Empty(recipients);
    }

    [Fact]
    public async Task AMailing_OfAnotherSpace_DoesNotSeeThisSpacesClients()
    {
        var consenting = AClient("d@example.com");
        consenting.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, Now);
        var repo = await WithAsync(consenting);

        var recipients = await new FilterMarketingRecipientsHandler(repo)
            .HandleAsync(new FilterMarketingRecipientsQuery(TenantId.New(), [consenting.Id]), default);

        Assert.Empty(recipients);
    }

    [Fact]
    public async Task AWithdrawalByLink_TakesEffectAtOnce_AndTheMailingSkipsThem()
    {
        var client = AClient("e@example.com");
        client.GiveMarketingConsent(1, MarketingConsentChannel.PublicPage, Now);
        var repo = await WithAsync(client);

        await new WithdrawMarketingConsentHandler(repo, new FixedClock(Now)).HandleAsync(new WithdrawMarketingConsentCommand(Space, client.Id), default);

        Assert.Null(client.MarketingConsent);
        Assert.Empty(await new FilterMarketingRecipientsHandler(repo).HandleAsync(new FilterMarketingRecipientsQuery(Space, [client.Id]), default));
    }

    [Fact]
    public async Task AWithdrawal_ForAClientThatIsGoneOrNeverConsented_AnswersTheSameQuietSuccess()
    {
        var never = AClient("f@example.com");
        var repo = await WithAsync(never);
        var handler = new WithdrawMarketingConsentHandler(repo, new FixedClock(Now));

        await handler.HandleAsync(new WithdrawMarketingConsentCommand(Space, never.Id), default);
        await handler.HandleAsync(new WithdrawMarketingConsentCommand(Space, ClientId.New()), default);

        Assert.Null(never.MarketingConsent);
    }

    [Fact]
    public async Task Give_StoresTheConsent_OnTheNamedClient()
    {
        var client = AClient("g@example.com");
        var repo = await WithAsync(client);

        await new GiveMarketingConsentHandler(repo, new FixedClock(Now))
            .HandleAsync(new GiveMarketingConsentCommand(Space, client.Id, 4, MarketingConsentChannel.Widget), default);

        Assert.Equal(new MarketingConsent(Now, 4, MarketingConsentChannel.Widget), client.MarketingConsent);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

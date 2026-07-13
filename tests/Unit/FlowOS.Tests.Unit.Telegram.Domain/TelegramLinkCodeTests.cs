using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Domain;

// #2570 — the code a Telegram deep link carries is a CREDENTIAL: whoever holds it can point a Telegram
// account at that person's notifications. Owner ruling (2026-07-13): a stored one-time code, precisely so
// that "single use" is a property the database can enforce rather than a hope.
//
// These pin the two things that make it safe to put in a URL: it dies when used, and it dies with time.
public sealed class TelegramLinkCodeTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 7, 13, 10, 0, 0, TimeSpan.Zero);

    private static TelegramLinkCode Issue(PlatformActorId actorId) =>
        TelegramLinkCode.Issue(Tenant, actorId, "code-abc", Now);

    [Fact]
    public void Consume_AnswersTheClientTheCodeWasIssuedFor()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var code = Issue(actorId);

        Assert.Equal(actorId, code.Consume(Now));
    }

    // THE point of choosing storage over a signed token. A link that leaks after it was used is inert.
    [Fact]
    public void Consume_Twice_IsRefused()
    {
        var code = Issue(new PlatformActorId(Guid.NewGuid()));
        code.Consume(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(Now));

        Assert.Equal("telegram.link_code_already_used", ex.Message);
    }

    // Telegram redelivers webhooks, so the SAME tap can arrive twice. The second arrival must bind nobody
    // new — which is exactly what a refused second Consume gives the caller.
    [Fact]
    public void AlreadyConsumed_IsNotRedeemable()
    {
        var code = Issue(new PlatformActorId(Guid.NewGuid()));
        code.Consume(Now);

        Assert.False(code.IsRedeemable(Now));
    }

    [Fact]
    public void Consume_AfterItExpires_IsRefused()
    {
        var code = Issue(new PlatformActorId(Guid.NewGuid()));
        var tooLate = Now.Add(TelegramLinkCode.Lifetime).AddSeconds(1);

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(tooLate));

        Assert.Equal("telegram.link_code_expired", ex.Message);
        Assert.False(code.IsRedeemable(tooLate));
    }

    [Fact]
    public void WithinItsLifetime_ItIsRedeemable()
    {
        var code = Issue(new PlatformActorId(Guid.NewGuid()));

        Assert.True(code.IsRedeemable(Now.Add(TelegramLinkCode.Lifetime).AddSeconds(-1)));
    }
}

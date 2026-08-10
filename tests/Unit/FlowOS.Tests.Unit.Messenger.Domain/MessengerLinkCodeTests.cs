using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Domain;

// #3858 — mirrors TelegramLinkCodeTests exactly. The code an m.me/ig.me deep link's `ref` carries is a
// CREDENTIAL: whoever's PSID/IGSID redeems it points that person's notifications at their own
// Facebook/Instagram. These pin the two things that make it safe to put in a URL: it dies when used,
// and it dies with time.
public sealed class MessengerLinkCodeTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 10, 10, 0, 0, TimeSpan.Zero);

    private static MessengerLinkCode Issue(PlatformActorId actorId, MessengerSurface surface = MessengerSurface.Facebook) =>
        MessengerLinkCode.Issue(Tenant, actorId, surface, "code-abc", Now);

    [Fact]
    public void Consume_AnswersTheActorTheCodeWasIssuedFor()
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

        Assert.Equal("messenger.link_code_already_used", ex.Message);
    }

    // Meta redelivers webhooks, so the SAME redemption can arrive twice. The second arrival must bind
    // nobody new — which is exactly what a refused second Consume gives the caller.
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
        var tooLate = Now.Add(MessengerLinkCode.Lifetime).AddSeconds(1);

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(tooLate));

        Assert.Equal("messenger.link_code_expired", ex.Message);
        Assert.False(code.IsRedeemable(tooLate));
    }

    [Fact]
    public void WithinItsLifetime_ItIsRedeemable()
    {
        var code = Issue(new PlatformActorId(Guid.NewGuid()));

        Assert.True(code.IsRedeemable(Now.Add(MessengerLinkCode.Lifetime).AddSeconds(-1)));
    }

    // Scoped per surface, not just per actor (#3858) — the same person's Facebook and Instagram PSIDs
    // for the same studio are genuinely separate identities.
    [Fact]
    public void CarriesItsOwnSurface()
    {
        var code = Issue(new PlatformActorId(Guid.NewGuid()), MessengerSurface.Instagram);

        Assert.Equal(MessengerSurface.Instagram, code.Surface);
    }
}

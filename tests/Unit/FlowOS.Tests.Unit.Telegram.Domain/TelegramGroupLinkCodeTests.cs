using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Domain;

// #4504 — the code a host pastes into a group is a CREDENTIAL, same reasoning as TelegramLinkCode
// (#2570): it dies on use, and it dies with time.
public sealed class TelegramGroupLinkCodeTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 26, 10, 0, 0, TimeSpan.Zero);

    private static TelegramGroupLinkCode Issue(PlatformActorId issuedByActorId) =>
        TelegramGroupLinkCode.Issue(Tenant, issuedByActorId, "code-abc", Now);

    [Fact]
    public void Consume_AnswersTheHostTheCodeWasIssuedFor()
    {
        var host = new PlatformActorId(Guid.NewGuid());
        var code = Issue(host);

        Assert.Equal(host, code.Consume(Now));
    }

    [Fact]
    public void Consume_Twice_IsRefused()
    {
        var code = Issue(new PlatformActorId(Guid.NewGuid()));
        code.Consume(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(Now));

        Assert.Equal("telegram.group_link_code_already_used", ex.Message);
    }

    [Fact]
    public void Consume_AfterItExpires_IsRefused()
    {
        var code = Issue(new PlatformActorId(Guid.NewGuid()));
        var tooLate = Now.Add(TelegramLinkCode.Lifetime).AddSeconds(1);

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(tooLate));

        Assert.Equal("telegram.group_link_code_expired", ex.Message);
        Assert.False(code.IsRedeemable(tooLate));
    }

    [Fact]
    public void WithinItsLifetime_ItIsRedeemable()
    {
        var code = Issue(new PlatformActorId(Guid.NewGuid()));

        Assert.True(code.IsRedeemable(Now.Add(TelegramLinkCode.Lifetime).AddSeconds(-1)));
    }
}

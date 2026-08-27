// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Domain;

// #4514 — the reverse of TelegramLinkCode/TelegramGroupLinkCode: a CREDENTIAL the BOT issues rather
// than consumes, so the same single-use/short-lived shape applies to it too.
public sealed class TelegramBindingAdoptionCodeTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 10, 0, 0, TimeSpan.Zero);

    private static TelegramBindingAdoptionCode Issue(long telegramUserId) =>
        TelegramBindingAdoptionCode.Issue(Tenant, telegramUserId, "ABC23456", Now);

    [Fact]
    public void Consume_AnswersTheTelegramUserItWasIssuedFor()
    {
        var code = Issue(telegramUserId: 12345);

        Assert.Equal(12345, code.Consume(Now));
    }

    [Fact]
    public void Consume_Twice_IsRefused()
    {
        var code = Issue(telegramUserId: 12345);
        code.Consume(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(Now));

        Assert.Equal("telegram.binding_adoption_code.already_used", ex.Message);
    }

    [Fact]
    public void Consume_AfterItExpires_IsRefused()
    {
        var code = Issue(telegramUserId: 12345);
        var tooLate = Now.Add(TelegramLinkCode.Lifetime).AddSeconds(1);

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(tooLate));

        Assert.Equal("telegram.binding_adoption_code.expired", ex.Message);
        Assert.False(code.IsRedeemable(tooLate));
    }

    [Fact]
    public void WithinItsLifetime_ItIsRedeemable()
    {
        var code = Issue(telegramUserId: 12345);

        Assert.True(code.IsRedeemable(Now.Add(TelegramLinkCode.Lifetime).AddSeconds(-1)));
    }
}

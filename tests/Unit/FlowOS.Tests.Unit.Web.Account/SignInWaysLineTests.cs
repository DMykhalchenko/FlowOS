// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Web.Account;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #11882 (D32-Y1) — the line of the sign-in door names exactly the ways the sheet shows.
public sealed class SignInWaysLineTests
{
    private const string Format = "Інші способи · {0}";

    [Theory]
    [InlineData(true, true, true, "Інші способи · Telegram, Google, Facebook, e-mail")]
    [InlineData(false, true, true, "Інші способи · Google, Facebook, e-mail")]       // prod: Telegram is off
    [InlineData(false, true, false, "Інші способи · Google, e-mail")]
    [InlineData(false, false, false, "Інші способи · e-mail")]
    [InlineData(true, false, false, "Інші способи · Telegram, e-mail")]
    public void TheLine_NamesOnlyTheWaysThatAreOffered_InTheSheetsOrder(bool telegram, bool google, bool facebook, string expected)
        => Assert.Equal(expected, SignInWaysLine.Build(Format, telegram, google, facebook, "e-mail"));

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void TelegramIsOffered_OnlyWithTheBotAndTheFlag(bool configured, bool flag, bool expected)
    {
        var bot = configured
            ? new PlatformTelegramBotOptions { BotToken = "t", WebhookToken = "w", WebhookSecret = "s", BotUsername = "u" }
            : new PlatformTelegramBotOptions();
        var gate = Substitute.For<IReleaseFlagGate>();
        gate.IsEnabled(ReleaseFlags.AccountTelegramSignIn).Returns(flag);

        Assert.Equal(expected, SignInWaysLine.TelegramOffered(bot, gate));
    }
}

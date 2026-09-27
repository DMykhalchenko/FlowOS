// SPDX-License-Identifier: Apache-2.0
using System.Web;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Infrastructure.Monobank;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #6407 — monobank's Tap-to-Phone deeplink contract (t2p docs, read 2026-09-27): the start URL, every parameter
// URL-encoded, amount in kopecks, purpose capped at 250 characters, and no link at all without the integrator
// id monobank issued to FlowOS.
public sealed class MonobankTerminalDeeplinkBuilderTests
{
    private static MonobankTerminalDeeplinkBuilder Builder(string? integratorId = "19122dda-f00b-46cd-8033-0e20d23f3b78") =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MonobankTerminal:IntegratorId"] = integratorId,
        }).Build());

    private static MonobankTerminalDeeplink Request(string purpose = "Оплата замовлення", string? returnUrl = null) =>
        new("68df72a6-da85-42fc-8fe8-7d9b8250d8ae", "MT012345", 1000, purpose,
            "https://app.test/payments/mono-terminal/callback/t/p?x=1&y=2", returnUrl);

    [Fact]
    public void Build_FollowsTheDocumentedShape_WithEveryValueEncoded()
    {
        var url = Builder().Build(Request());

        Assert.StartsWith("https://terminal.mono.bank/payment/start?id=", url, StringComparison.Ordinal);
        var query = HttpUtility.ParseQueryString(new Uri(url).Query);
        Assert.Equal("68df72a6-da85-42fc-8fe8-7d9b8250d8ae", query["id"]);
        Assert.Equal("19122dda-f00b-46cd-8033-0e20d23f3b78", query["integratorId"]);
        Assert.Equal("MT012345", query["terminal"]);
        Assert.Equal("1000", query["amount"]);
        Assert.Equal("Оплата замовлення", query["purpose"]);
        // A callback URL with its own query string survives intact only because it was encoded.
        Assert.Equal("https://app.test/payments/mono-terminal/callback/t/p?x=1&y=2", query["callbackSuccess"]);
        Assert.Equal("https://app.test/payments/mono-terminal/callback/t/p?x=1&y=2", query["callbackFail"]);
        Assert.Null(query["deeplinkCallback"]);
        Assert.DoesNotContain(" ", url, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_AddsTheReturnLink_OnlyWhenGiven()
    {
        var query = HttpUtility.ParseQueryString(new Uri(Builder().Build(Request(returnUrl: "https://app.test/terminal/return/p"))).Query);

        Assert.Equal("https://app.test/terminal/return/p", query["deeplinkCallback"]);
    }

    [Fact]
    public void Build_CapsThePurposeAt250Characters()
    {
        var query = HttpUtility.ParseQueryString(new Uri(Builder().Build(Request(purpose: new string('я', 300)))).Query);

        Assert.Equal(250, query["purpose"]!.Length);
    }

    // An emoji straddling the cut must not be split into an unpaired surrogate.
    [Fact]
    public void Build_DoesNotSplitASurrogatePairAtTheCap()
    {
        var purpose = new string('a', 249) + "🧘" + "tail";

        var query = HttpUtility.ParseQueryString(new Uri(Builder().Build(Request(purpose: purpose))).Query);

        Assert.Equal(new string('a', 249), query["purpose"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Build_WithoutAnIntegratorId_Refuses(string? integratorId)
    {
        var builder = Builder(integratorId);

        Assert.False(builder.IsConfigured);
        var ex = Assert.Throws<InvalidOperationException>(() => builder.Build(Request()));
        Assert.Equal("payment.terminal_integrator_not_configured", ex.Message);
    }

    // Control for the test above: the same builder class with a value is configured.
    [Fact]
    public void IsConfigured_WithAnIntegratorId() => Assert.True(Builder().IsConfigured);

    [Fact]
    public void Build_RefusesANonPositiveAmount()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Builder().Build(Request() with { AmountKopecks = 0 }));
        Assert.Equal("payment.amount_invalid", ex.Message);
    }
}

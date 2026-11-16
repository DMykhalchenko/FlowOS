// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.AspNetCore.DataProtection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// DEC-281 item 2 — the link in a space's news message names the client row, sealed: it cannot be forged or edited and it needs no session.
public sealed class MarketingConsentWithdrawalLinkTests
{
    private static readonly IDataProtectionProvider Provider = new EphemeralDataProtectionProvider();

    private static string TokenOf(string path) => Uri.UnescapeDataString(path["/public/marketing/withdraw/".Length..]);

    [Fact]
    public void ALinkReadsBackTheTenantAndTheClientItWasMadeFor()
    {
        var tenant = TenantId.New();
        var client = ClientId.New();

        var read = MarketingConsentWithdrawalLink.TryRead(Provider, TokenOf(MarketingConsentWithdrawalLink.Path(Provider, tenant, client)));

        Assert.Equal((tenant, client), read);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public void AnythingThisServerDidNotSeal_ReadsAsNothing(string? token)
        => Assert.Null(MarketingConsentWithdrawalLink.TryRead(Provider, token));

    [Fact]
    public void AnEditedLink_ReadsAsNothing()
    {
        var token = TokenOf(MarketingConsentWithdrawalLink.Path(Provider, TenantId.New(), ClientId.New()));

        Assert.Null(MarketingConsentWithdrawalLink.TryRead(Provider, token[..^2] + (token[^2] == 'A' ? "B" : "A") + token[^1]));
    }

    [Fact]
    public void ALinkFromAnotherKeyRing_ReadsAsNothing()
    {
        var token = TokenOf(MarketingConsentWithdrawalLink.Path(new EphemeralDataProtectionProvider(), TenantId.New(), ClientId.New()));

        Assert.Null(MarketingConsentWithdrawalLink.TryRead(Provider, token));
    }
}

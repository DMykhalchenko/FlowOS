// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Account;
using FlowOS.Web.Analytics;
using FlowOS.Web.Observability;

namespace FlowOS.Tests.Component;

// DEC-451 (#13667) — the invitation link is a bearer credential: no analytics, kept out of the logs, and the one address of its kind a sign-up returns to.
public sealed class MembershipInviteLinkSecrecyTests
{
    private const string Code = "AbCdEfGhIjKlMnOpQrStUv";

    [Theory]
    [InlineData("/m/" + Code, "/m/***")]
    [InlineData("/account/sign-in?returnUrl=%2Fm%2F" + Code, "/account/sign-in?returnUrl=%2Fm%2F***")]
    public void TheCode_IsMaskedInEveryAddress(string address, string masked) => Assert.Equal(masked, SecretPathRedactionEnricher.Redact(address));

    [Fact]
    public void TheJoinPage_CarriesNoAnalytics() => Assert.Equal(AnalyticsRouteKind.None, AnalyticsRoutes.KindOf("/m/" + Code));
}

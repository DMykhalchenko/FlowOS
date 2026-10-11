// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7267 — a sign-in must outlive the browser's own session. A cookie with no Expires is a session cookie, and an
/// installed PWA loses it whenever the OS reclaims the webview — i.e. every time it is minimized.
/// </summary>
public sealed class SessionLifetimeTests(RegisterFacetWebFactory factory) : IClassFixture<RegisterFacetWebFactory>
{
    private const string Phone = "+380501234567";
    private const string SessionCookie = ".AspNetCore.Identity.Application=";

    private readonly RegisterFacetWebFactory _factory = Fresh(factory);

    private static RegisterFacetWebFactory Fresh(RegisterFacetWebFactory factory)
    {
        factory.Sms.Sent.Clear();
        return factory.ResetPlatformStore();
    }

    [Fact]
    public async Task PhoneDoor_IssuesAPersistentSessionCookie_ThatLastsTheDecidedLifetime()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        await client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("PhoneNumber", Phone)]));
        var code = System.Text.RegularExpressions.Regex.Match(Assert.Single(_factory.Sms.Sent).Text, @"\d{4,8}").Value;

        var confirmed = await client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("Code", code)]));

        Assert.Equal(HttpStatusCode.Redirect, confirmed.StatusCode);
        var cookie = Assert.Single(
            confirmed.Headers.GetValues("Set-Cookie"),
            c => c.StartsWith(SessionCookie, StringComparison.Ordinal));
        var expiresText = cookie.Split(';', StringSplitOptions.TrimEntries)
            .FirstOrDefault(p => p.StartsWith("expires=", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(expiresText);

        var expires = DateTimeOffset.Parse(expiresText["expires=".Length..], System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(
            expires - DateTimeOffset.UtcNow,
            SessionLifetime.Duration - TimeSpan.FromMinutes(5),
            SessionLifetime.Duration + TimeSpan.FromMinutes(5));
    }
}

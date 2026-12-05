// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Web.Middleware;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #5971 — the ONE place a claim becomes an operator identity. Everything the audit trail says about WHO rests
/// on it, so it is pinned: the account id, never the display name; and no fallback to a placeholder.
/// </summary>
public sealed class OperatorContextFactoryTests
{
    private static readonly Guid Account = Guid.Parse("5971bbbb-0000-4000-8000-000000000002");

    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    [Fact]
    public void TheOperatorIsTheAccountId_NotTheDisplayNameOrTheEmail()
    {
        var context = OperatorContextFactory.From(Principal(
            new Claim(ClaimTypes.NameIdentifier, Account.ToString()),
            new Claim(ClaimTypes.Name, "danylo@example.com"),
            new Claim(ClaimTypes.Email, "danylo@example.com")));

        Assert.Equal(Account, context.Actor.Value);
        Assert.Null(context.CorrelationId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void APrincipalWithoutAUsableAccountId_IsRefused_NotAttributedToAPlaceholder(string? nameIdentifier)
    {
        var claims = nameIdentifier is null ? [] : new[] { new Claim(ClaimTypes.NameIdentifier, nameIdentifier) };

        var ex = Assert.Throws<InvalidOperationException>(() => OperatorContextFactory.From(Principal(claims)));

        Assert.Equal("platform.operator_identity_missing", ex.Message);
    }

    [Fact]
    public void ARequest_CarriesItsCorrelationIdIntoTheContext()
    {
        var http = new DefaultHttpContext { User = Principal(new Claim(ClaimTypes.NameIdentifier, Account.ToString())) };
        http.Items[CorrelationIdMiddleware.HttpContextKey] = "corr-123";

        var context = OperatorContextFactory.From(http);

        Assert.Equal("corr-123", context.CorrelationId);
        Assert.Equal(Account, context.Actor.Value);
    }

    // #12190 (DEC-137 §7) — the actor an audit STRING records (studio settings, a space's address, the Google import, place characteristics):
    // the account id, never the key nor the e-mail claim, for every kind of key.
    [Theory]
    [InlineData("+380671234567")]
    [InlineData("olena@example.com")]
    [InlineData("tg-424242")]
    public void TheAuditActorString_IsTheAccountId_WhateverTheKey(string key)
    {
        var actor = OperatorContextFactory.ActorRef(Principal(
            new Claim(ClaimTypes.NameIdentifier, Account.ToString()),
            new Claim(ClaimTypes.Name, key),
            new Claim(ClaimTypes.Email, "olena@example.com")), "admin");

        Assert.Equal(Account.ToString(), actor);
    }

    [Fact]
    public void TheAuditActorString_WithNoAccountId_IsTheCallersFallback_NeverTheKey()
    {
        Assert.Equal("admin", OperatorContextFactory.ActorRef(Principal(new Claim(ClaimTypes.Name, "tg-424242")), "admin"));
    }
}

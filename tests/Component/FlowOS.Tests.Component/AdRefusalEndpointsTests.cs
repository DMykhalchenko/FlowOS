// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Integrations;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — the cookie notice refused after a form was sent.
public sealed class AdRefusalEndpointsTests
{
    private readonly FakeAdPermissionsClient _client = new();
    private readonly DefaultHttpContext _context = new();

    [Fact]
    public async Task ABrowserWithAKey_IsForgotten_RowsFirst()
    {
        var key = Guid.NewGuid();
        _context.Request.Headers.Cookie = $"flowos_ad_visitor={key}";

        await AdRefusalEndpoints.RefuseAsync(_context, _client, CancellationToken.None);

        Assert.Equal(key, Assert.Single(_client.WithdrawnAll));
        Assert.Contains("flowos_ad_visitor=; expires=Thu, 01 Jan 1970", _context.Response.Headers.SetCookie.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("flowos_ad_visitor=nobody")]
    public async Task ABrowserWithoutAKey_TouchesNothing(string cookie)
    {
        _context.Request.Headers.Cookie = cookie;

        await AdRefusalEndpoints.RefuseAsync(_context, _client, CancellationToken.None);

        Assert.Empty(_client.WithdrawnAll);
        Assert.Empty(_context.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public async Task AFailure_LeavesTheKey_SoTheNextPageAsksAgain()
    {
        _context.Request.Headers.Cookie = $"flowos_ad_visitor={Guid.NewGuid()}";
        _client.Failure = new InvalidOperationException("down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => AdRefusalEndpoints.RefuseAsync(_context, _client, CancellationToken.None));

        Assert.Empty(_context.Response.Headers.SetCookie.ToString());
    }
}

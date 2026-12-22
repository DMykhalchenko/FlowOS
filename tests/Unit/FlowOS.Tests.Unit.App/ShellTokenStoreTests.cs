// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.ClientHttp;
using Xunit;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellTokenStoreTests
{
    private static readonly FirstPartyTokens Tokens = new("access-1", "refresh-1", new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task WhatWasWritten_IsReadBackWhole()
    {
        var store = new ShellTokenStore(new MemorySecrets());

        await store.WriteAsync(Tokens, CancellationToken.None);

        Assert.Equal(Tokens, await store.ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task NothingWritten_ReadsAsSignedOut()
    {
        Assert.Null(await new ShellTokenStore(new MemorySecrets()).ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Clear_LeavesNothingToRead()
    {
        var secrets = new MemorySecrets();
        var store = new ShellTokenStore(secrets);
        await store.WriteAsync(Tokens, CancellationToken.None);

        await store.ClearAsync(CancellationToken.None);

        Assert.Null(await store.ReadAsync(CancellationToken.None));
        Assert.False(secrets.Has("flowos.tokens"));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"Access\":\"\",\"Refresh\":\"r\",\"ExpiresAtUtc\":\"2026-12-22T10:00:00+00:00\"}")]
    [InlineData("{\"Access\":\"a\",\"Refresh\":\"\",\"ExpiresAtUtc\":\"2026-12-22T10:00:00+00:00\"}")]
    [InlineData("{\"Access\":\"a\"")]
    [InlineData("null")]
    public async Task AValueThatCannotBeReadBack_ReadsAsSignedOut_AndIsDropped(string raw)
    {
        var secrets = new MemorySecrets();
        secrets.Put("flowos.tokens", raw);

        Assert.Null(await new ShellTokenStore(secrets).ReadAsync(CancellationToken.None));
        Assert.False(secrets.Has("flowos.tokens"));
    }

    [Fact]
    public async Task AStoreThatCannotAnswer_ReadsAsSignedOut_AndTheValueIsDropped()
    {
        var secrets = new MemorySecrets { OnGet = () => throw new InvalidOperationException("the key is gone") };
        secrets.Put("flowos.tokens", "whatever");

        Assert.Null(await new ShellTokenStore(secrets).ReadAsync(CancellationToken.None));
        Assert.False(secrets.Has("flowos.tokens"));
    }

    [Fact]
    public void TheTokensAreNeverInTheTextOfTheRecord()
    {
        Assert.DoesNotContain("refresh-1", Tokens.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("access-1", Tokens.ToString(), StringComparison.Ordinal);
    }
}

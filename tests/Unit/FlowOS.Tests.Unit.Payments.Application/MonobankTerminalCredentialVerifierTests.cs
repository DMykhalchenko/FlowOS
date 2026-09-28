// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakeMonobankTerminalApiClient(MonobankTerminalListResult result) : IMonobankTerminalApiClient
{
    public string? LastMerchantToken { get; private set; }

    public Task<MonobankTerminalStatusAnswer?> GetPaymentStatusAsync(string externalPaymentId, string merchantToken, CancellationToken ct)
        => throw new NotSupportedException();

    public Task<MonobankTerminalListResult> ListTerminalsAsync(string merchantToken, CancellationToken cancellationToken)
    {
        LastMerchantToken = merchantToken;
        return Task.FromResult(result);
    }
}

// #6427/DEC-151 point 8 — the resolver Connect and Rotate both go through: monobank's terminal/list IS the
// verification, and its response IS the terminal id.
public sealed class MonobankTerminalCredentialVerifierTests
{
    [Fact]
    public async Task ExactlyOneTerminal_ResolvesToItsId()
    {
        var api = new FakeMonobankTerminalApiClient(
            MonobankTerminalListResult.Ok([new MonobankTerminalListItem("MT500001", "Cats n Cash inc.")]));

        var terminalId = await new MonobankTerminalCredentialVerifier(api).ResolveTerminalIdAsync("uXtoken", CancellationToken.None);

        Assert.Equal("MT500001", terminalId);
        Assert.Equal("uXtoken", api.LastMerchantToken);
    }

    [Fact]
    public async Task TokenRejected_Throws()
    {
        var api = new FakeMonobankTerminalApiClient(MonobankTerminalListResult.Rejected);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MonobankTerminalCredentialVerifier(api).ResolveTerminalIdAsync("bad-token", CancellationToken.None));

        Assert.Equal("payment.monobank_terminal_token_rejected", refusal.Message);
    }

    [Fact]
    public async Task Unavailable_Throws()
    {
        var api = new FakeMonobankTerminalApiClient(MonobankTerminalListResult.Unavailable);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MonobankTerminalCredentialVerifier(api).ResolveTerminalIdAsync("uXtoken", CancellationToken.None));

        Assert.Equal("payment.monobank_terminal_verification_unavailable", refusal.Message);
    }

    [Fact]
    public async Task NoTerminalsRegistered_Throws()
    {
        var api = new FakeMonobankTerminalApiClient(MonobankTerminalListResult.Ok([]));

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MonobankTerminalCredentialVerifier(api).ResolveTerminalIdAsync("uXtoken", CancellationToken.None));

        Assert.Equal("payment.monobank_terminal_none_registered", refusal.Message);
    }

    // The deliberately deferred half (docs/domain/decision-log.md DEC-151 point 8, #6427): picking among
    // several is not resolved by this slice, so it refuses rather than silently taking the first one.
    [Fact]
    public async Task MultipleTerminalsRegistered_Throws()
    {
        var api = new FakeMonobankTerminalApiClient(MonobankTerminalListResult.Ok(
        [
            new MonobankTerminalListItem("MT500001", "Cats n Cash inc."),
            new MonobankTerminalListItem("MT000001", "Pobutovyi mahazyn"),
        ]));

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MonobankTerminalCredentialVerifier(api).ResolveTerminalIdAsync("uXtoken", CancellationToken.None));

        Assert.Equal("payment.monobank_terminal_multiple_registered", refusal.Message);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application.Ports;

namespace FlowOS.Modules.Telegram.Application.PlatformAdmin;

/// <summary>#7553 / D34-O2 — how many Telegram sign-in codes were minted in the window. A count; no code, session or Telegram user
/// appears in the answer.</summary>
public sealed record CountTelegramSignInCodesQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc);

public sealed class CountTelegramSignInCodesHandler
{
    private readonly ITelegramSignInCodeRepository _codes;

    public CountTelegramSignInCodesHandler(ITelegramSignInCodeRepository codes) => _codes = codes;

    public Task<int> HandleAsync(CountTelegramSignInCodesQuery query, CancellationToken cancellationToken) =>
        _codes.CountIssuedAsync(query.FromUtc, query.ToUtc, cancellationToken);
}

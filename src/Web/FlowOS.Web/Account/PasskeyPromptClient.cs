// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

// #5619 — offers a passkey on the first screen after sign-in to any account that still has none, per
// the owner's 2026-09-14 ruling: a closeable offer (never a registration step, never re-asserted more
// than once per 30 days), and the dismissal floor lives ON THE ACCOUNT rather than in localStorage —
// unlike InstallPrompt — because reaching someone across devices is the entire point of a passkey.
//
// Each operation resolves UserManager from a fresh DI child scope rather than constructor-injecting
// it, so a call from this client can never race the circuit-scoped DbContext another component on the
// same page is using (#2453, ADR-0014) — same pattern as ActiveFacetClient.
public sealed class PasskeyPromptClient : IPasskeyPromptClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    // D52-A1 (owner, 2026-10-23): after «Пізніше», not before 30 days (it replaced the 7 days of 2026-09-14).
    public static readonly TimeSpan DismissalFloor = TimeSpan.FromDays(30);

    public PasskeyPromptClient(IServiceScopeFactory scopeFactory, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
    }

    public async Task<bool> ShouldOfferAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user is null)
            return false;

        // Every future sign-in this account makes is necessarily through "a weaker key" than a
        // passkey, because it has none to sign in WITH — the owner ruling's "показувати знову при
        // наступному вході більш слабким ключем" describes the ordinary next sign-in of such an
        // account, not a second gate this client has to check separately. So the only two conditions
        // are: zero passkeys, and the dismissal floor (if any) has passed.
        IList<UserPasskeyInfo> passkeys;
        try
        {
            passkeys = await users.GetPasskeysAsync(user).ConfigureAwait(false);
        }
        catch (NotSupportedException)
        {
            // The store has no passkey support configured — nothing to ever offer.
            return false;
        }

        if (passkeys.Count > 0)
            return false;

        return user.PasskeyOfferDismissedUntil is not { } until || until <= _clock.GetUtcNow();
    }

    public async Task DismissAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user is null)
            return;

        user.DismissPasskeyOffer(_clock.GetUtcNow() + DismissalFloor);
        await users.UpdateAsync(user).ConfigureAwait(false);
    }
}

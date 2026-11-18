// SPDX-License-Identifier: Apache-2.0
using Microsoft.JSInterop;

namespace FlowOS.Web.Notifications;

/// <summary>What the sheet «Сповістити, коли {Who} відповість?» says: whose answer the person now waits for, and about what (D24-P1, board PushAsk).</summary>
public sealed record PushAskOffer(string Who, string Context);

/// <summary>
/// D24-P1 (#7460): the push permission is asked AFTER an action whose answer the person waits for, never at first sign-in, and a «Не зараз» is not repeated within 30 days.
/// The refusal is per device (so is push) — it lives in this browser's localStorage with its date. One sheet at a time, drawn by <c>PushAskHost</c>.
/// </summary>
public sealed class PushAskPrompt(IJSRuntime js, TimeProvider clock)
{
    public static readonly TimeSpan RefusalMemory = TimeSpan.FromDays(30);

    public PushAskOffer? Current { get; private set; }

    public event Action? Changed;

    /// <summary>Whether to ask at all: the device can still be asked (permission undecided, or an iPhone tab that must first be added to the home screen) and the last refusal is older than 30 days.</summary>
    public static bool ShouldAsk(string? pushState, DateTimeOffset? declinedAt, DateTimeOffset now) =>
        pushState is "default" or "ios-tab"
        && (declinedAt is null || now - declinedAt.Value >= RefusalMemory);

    public async Task OfferAsync(string who, string context)
    {
        if (Current is not null)
            return;

        try
        {
            var state = await js.InvokeAsync<string>("flowosPushState");
            var declinedMs = await js.InvokeAsync<double?>("flowosPushAskDeclinedAt");
            DateTimeOffset? declinedAt = declinedMs is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms) : null;
            if (!ShouldAsk(state, declinedAt, clock.GetUtcNow()))
                return;
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
            // The ask is optional wiring — never worth an error on the action that just succeeded.
            return;
        }

        Current = new PushAskOffer(who, context);
        Changed?.Invoke();
    }

    /// <summary>«Не зараз» (and a tap on the scrim): the refusal is stored with its date.</summary>
    public async Task DeclineAsync()
    {
        Close();
        try
        {
            await js.InvokeAsync<double?>("flowosPushAskDeclinedAt", true);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
            // Storage unavailable: the ask may come back sooner; nothing else to do.
        }
    }

    public void Close()
    {
        Current = null;
        Changed?.Invoke();
    }
}

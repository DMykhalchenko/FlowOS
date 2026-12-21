// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.LiveSignals;

// The base of a screen that re-reads when something changes (ADR-0026, #7452). A screen says WHAT it reloads and ON
// WHICH signal; this class does the rest:
//
//   protected override Task OnInitializedAsync() => ReloadOnAsync(LiveSignalKind.InboxChanged, LoadAsync);
//
//  · A signal is data-free, so the reload goes through the ordinary query — rights and privacy are checked there,
//    the same as on the first load. Nothing is rendered from the signal itself.
//  · A signal arrives on the broker's thread; the reload is marshalled onto the circuit with InvokeAsync and the
//    component re-rendered.
//  · The reload and the render after it run under the culture the screen was opened in. The signal's thread is the outbox
//    drain's and carries the process default, so without this every localized string turned English after the first live
//    update of a Ukrainian session.
//  · After a circuit reconnect the same reload runs once, because the signals published during the outage are lost
//    (D22-L4). The screen is therefore correct WITHOUT any signal; the signal only makes it faster.
//  · Disposal unsubscribes; a signal that races the disposal is dropped, never delivered to a dead component.
public abstract class LiveComponentBase : ComponentBase, IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];
    private bool _disposed;
    private CultureInfo _culture = CultureInfo.CurrentCulture;
    private CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

    [Inject]
    private CircuitLiveSignals Live { get; set; } = default!;

    [Inject]
    private ILogger<LiveComponentBase> Logger { get; set; } = default!;

    // Subscribes this person's own screen to `kind`. Call it from OnInitializedAsync, after (or instead of) the
    // first load — a signal that lands between the two only causes one harmless extra reload.
    protected async Task ReloadOnAsync(LiveSignalKind kind, Func<Task> reload)
    {
        ArgumentNullException.ThrowIfNull(reload);
        RememberCulture();
        Track(await Live.SubscribeAsync(kind, () => RunAsync(reload)));
    }

    // The same for a studio's host screens — only the signed-in person's own studio.
    protected async Task ReloadOnTenantSignalAsync(LiveSignalKind kind, Func<Task> reload)
    {
        ArgumentNullException.ThrowIfNull(reload);
        RememberCulture();
        Track(await Live.SubscribeToOwnTenantAsync(kind, () => RunAsync(reload)));
    }

    // Taken while the component is still on its circuit, where the request's culture is applied.
    private void RememberCulture()
    {
        _culture = CultureInfo.CurrentCulture;
        _uiCulture = CultureInfo.CurrentUICulture;
    }

    private void Track(IDisposable subscription)
    {
        // Disposed while the subscription was being made: it would outlive the component, so it goes now.
        if (_disposed)
        {
            subscription.Dispose();
            return;
        }

        _subscriptions.Add(subscription);
    }

    // The reload is the SCREEN's work and does not belong to whoever published the signal. The publisher is an outbox
    // handler that waits for its subscribers, and the drain runs handlers one after another: a reload awaited here would
    // put a query of every open screen — and a slow or hung one — in front of the next notification. So this schedules the
    // reload on the circuit and returns at once; a failure is logged, because nobody awaits it to see it.
    private Task RunAsync(Func<Task> reload)
    {
        if (_disposed)
            return Task.CompletedTask;

        _ = ReloadOnTheCircuitAsync(reload);
        return Task.CompletedTask;
    }

    private async Task ReloadOnTheCircuitAsync(Func<Task> reload)
    {
        try
        {
            await InvokeAsync(async () =>
            {
                if (_disposed)
                    return;

                var (culture, uiCulture) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
                (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (_culture, _uiCulture);
                try
                {
                    await reload().ConfigureAwait(true);
                    StateHasChanged();
                }
                finally
                {
                    (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, uiCulture);
                }
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Disposed meanwhile: the component or its circuit is gone, and so is anyone who would read the line.
            if (!_disposed)
                Logger.LogWarning(ex, "A live screen failed to re-read after a signal; it keeps what it had until the next read");
        }
    }

    public virtual void Dispose()
    {
        _disposed = true;
        foreach (var subscription in _subscriptions)
            subscription.Dispose();

        _subscriptions.Clear();
        GC.SuppressFinalize(this);
    }
}

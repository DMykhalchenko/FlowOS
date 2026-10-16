// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.LiveSignals;
using Microsoft.AspNetCore.Components;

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
//  · After a circuit reconnect the same reload runs once, because the signals published during the outage are lost
//    (D22-L4). The screen is therefore correct WITHOUT any signal; the signal only makes it faster.
//  · Disposal unsubscribes; a signal that races the disposal is dropped, never delivered to a dead component.
public abstract class LiveComponentBase : ComponentBase, IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];
    private bool _disposed;

    [Inject]
    private CircuitLiveSignals Live { get; set; } = default!;

    // Subscribes this person's own screen to `kind`. Call it from OnInitializedAsync, after (or instead of) the
    // first load — a signal that lands between the two only causes one harmless extra reload.
    protected async Task ReloadOnAsync(LiveSignalKind kind, Func<Task> reload)
    {
        ArgumentNullException.ThrowIfNull(reload);
        Track(await Live.SubscribeAsync(kind, () => RunAsync(reload)));
    }

    // The same for a studio's host screens — only the signed-in person's own studio.
    protected async Task ReloadOnTenantSignalAsync(LiveSignalKind kind, Func<Task> reload)
    {
        ArgumentNullException.ThrowIfNull(reload);
        Track(await Live.SubscribeToOwnTenantAsync(kind, () => RunAsync(reload)));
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

    private Task RunAsync(Func<Task> reload) => _disposed
        ? Task.CompletedTask
        : InvokeAsync(async () =>
        {
            if (_disposed)
                return;

            await reload().ConfigureAwait(true);
            StateHasChanged();
        });

    public virtual void Dispose()
    {
        _disposed = true;
        foreach (var subscription in _subscriptions)
            subscription.Dispose();

        _subscriptions.Clear();
        GC.SuppressFinalize(this);
    }
}

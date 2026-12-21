// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.LiveSignals;

// What a COMPONENT sees of live signals (ADR-0026, #7452): one instance per circuit (scoped), so a screen can only
// ever listen for the person it is open for.
//
// The broker accepts any scope, which is right for a publisher and wrong for a component: a component that took an
// id from a route or a parameter and subscribed to it would learn THAT SOMETHING HAPPENED TO SOMEONE ELSE — a
// signal carries no data, but «Olena's inbox just changed» is still a fact about Olena. So no method here takes an
// id. The scope is read from the signed-in person's own claims, and a circuit with nobody signed in gets a handle that
// listens to nothing.
//
// A signal arrives on the broker's thread, not the circuit's. This class does not marshal — the component has to
// (LiveComponentBase does, with InvokeAsync) — because only the component owns its dispatcher.
public sealed class CircuitLiveSignals(
    ILiveSignals signals, AuthenticationStateProvider authentication, ILogger<CircuitLiveSignals> logger) : IDisposable
{
    private readonly object _gate = new();
    private readonly List<Handle> _handles = [];
    private readonly List<IDisposable> _listeners = [];
    private bool _disposed;

    // The person's own screens: «Вхідні», «Потребує дії», a conversation they are in.
    public async Task<IDisposable> SubscribeAsync(LiveSignalKind kind, Func<Task> onSignal)
        => Register(kind, onSignal, await OwnActorScopeAsync().ConfigureAwait(false));

    // A studio's host screens — and only the studio the signed-in person belongs to (their own tenant claim). That a
    // person MAY see a given host screen is still decided by the screen's own query when it re-reads; this only
    // stops a circuit from listening to a studio that is not its own.
    public async Task<IDisposable> SubscribeToOwnTenantAsync(LiveSignalKind kind, Func<Task> onSignal)
        => Register(kind, onSignal, await OwnTenantScopeAsync().ConfigureAwait(false));

    // The person's own screens, for something that must happen when a signal ARRIVES and not when a screen re-reads (D52-X32: a sound). The listener gets the signal itself, and it is NOT run again after a
    // reconnect: a signal lost in an outage that played late would sound like a new event.
    public async Task<IDisposable> ListenAsync(LiveSignalKind kind, Func<LiveSignal, Task> onSignal)
    {
        ArgumentNullException.ThrowIfNull(onSignal);
        if (await OwnActorScopeAsync().ConfigureAwait(false) is not { } own)
            return NoSubscription.Instance;

        var subscription = signals.Subscribe(own, signal => signal.Kind == kind ? onSignal(signal) : Task.CompletedTask);
        lock (_gate)
        {
            if (!_disposed)
            {
                _listeners.Add(subscription);
                return subscription;
            }
        }

        subscription.Dispose();
        return NoSubscription.Instance;
    }

    // After a circuit reconnect every signal that was published while the connection was down is lost, and nothing
    // replays it (D22-L4). The honest recovery is to re-read everything: run each live handler once.
    internal async Task NotifyReconnectedAsync()
    {
        Handle[] handles;
        lock (_gate)
            handles = [.. _handles];

        // One screen's failed re-read must not stop the others, and must not escape into the circuit's own event —
        // a circuit whose reconnect handler throws is a circuit in a worse state than one with a stale screen.
        foreach (var handle in handles)
        {
            try
            {
                await handle.RunAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "A live screen failed to re-read after a reconnect; the others were not affected");
            }
        }
    }

    public void Dispose()
    {
        Handle[] handles;
        IDisposable[] listeners;
        lock (_gate)
        {
            _disposed = true;
            handles = [.. _handles];
            listeners = [.. _listeners];
        }

        foreach (var handle in handles)
            handle.Dispose();
        foreach (var listener in listeners)
            listener.Dispose();
    }

    private IDisposable Register(LiveSignalKind kind, Func<Task> onSignal, LiveSignalScope? scope)
    {
        ArgumentNullException.ThrowIfNull(onSignal);

        // Nobody signed in: nothing to listen to. A handle that does nothing, so the caller's code is one path.
        if (scope is not { } own)
            return NoSubscription.Instance;

        var handle = new Handle(this, onSignal);
        lock (_gate)
        {
            if (_disposed)
                return NoSubscription.Instance;

            _handles.Add(handle);
        }

        handle.Attach(signals.Subscribe(own, signal => signal.Kind == kind ? onSignal() : Task.CompletedTask));
        return handle;
    }

    private async Task<LiveSignalScope?> OwnActorScopeAsync()
    {
        var user = (await authentication.GetAuthenticationStateAsync().ConfigureAwait(false)).User;
        return Guid.TryParse(user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value, out var actor)
            ? LiveSignalScope.ForActor(new PlatformActorId(actor))
            : null;
    }

    private async Task<LiveSignalScope?> OwnTenantScopeAsync()
    {
        var user = (await authentication.GetAuthenticationStateAsync().ConfigureAwait(false)).User;
        var claim = user.FindFirst(FlowClaimTypes.TenantIdSnakeCase) ?? user.FindFirst(FlowClaimTypes.TenantIdCamelCase);
        return Guid.TryParse(claim?.Value, out var tenant)
            ? LiveSignalScope.ForTenant(new TenantId(tenant))
            : null;
    }

    private void Forget(Handle handle)
    {
        lock (_gate)
            _handles.Remove(handle);
    }

    private sealed class Handle(CircuitLiveSignals owner, Func<Task> onSignal) : IDisposable
    {
        private IDisposable? _inner;
        private int _disposed;

        // Disposed while the subscription was still being made — in the window between this handle entering the list
        // and the broker returning its subscription: the inner one would outlive the handle, a live subscription in the
        // broker that nothing can dispose. So the order is fixed: store it, THEN look at the flag, and dispose if it is
        // already set. Dispose does the mirror image (set the flag, THEN dispose what is stored); whichever runs second
        // sees the other's work, and the inner Dispose is idempotent when both do.
        public void Attach(IDisposable inner)
        {
            Volatile.Write(ref _inner, inner);
            if (Volatile.Read(ref _disposed) == 1)
                inner.Dispose();
        }

        public Task RunAsync() => Volatile.Read(ref _disposed) == 1 ? Task.CompletedTask : onSignal();

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;

            Volatile.Read(ref _inner)?.Dispose();
            owner.Forget(this);
        }
    }

    private sealed class NoSubscription : IDisposable
    {
        public static readonly NoSubscription Instance = new();

        public void Dispose()
        {
        }
    }
}

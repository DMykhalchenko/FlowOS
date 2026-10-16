// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components.Authorization;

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
    ILiveSignals signals, AuthenticationStateProvider authentication) : IDisposable
{
    private readonly object _gate = new();
    private readonly List<Handle> _handles = [];
    private bool _disposed;

    // The person's own screens: «Вхідні», «Потребує дії», a conversation they are in.
    public async Task<IDisposable> SubscribeAsync(LiveSignalKind kind, Func<Task> onSignal)
        => Register(kind, onSignal, await OwnActorScopeAsync().ConfigureAwait(false));

    // A studio's host screens — and only the studio the signed-in person belongs to (their own tenant claim). That a
    // person MAY see a given host screen is still decided by the screen's own query when it re-reads; this only
    // stops a circuit from listening to a studio that is not its own.
    public async Task<IDisposable> SubscribeToOwnTenantAsync(LiveSignalKind kind, Func<Task> onSignal)
        => Register(kind, onSignal, await OwnTenantScopeAsync().ConfigureAwait(false));

    // After a circuit reconnect every signal that was published while the connection was down is lost, and nothing
    // replays it (D22-L4). The honest recovery is to re-read everything: run each live handler once.
    internal async Task NotifyReconnectedAsync()
    {
        Handle[] handles;
        lock (_gate)
            handles = [.. _handles];

        foreach (var handle in handles)
            await handle.RunAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        Handle[] handles;
        lock (_gate)
        {
            _disposed = true;
            handles = [.. _handles];
        }

        foreach (var handle in handles)
            handle.Dispose();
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

        public void Attach(IDisposable inner) => _inner = inner;

        public Task RunAsync() => Volatile.Read(ref _disposed) == 1 ? Task.CompletedTask : onSignal();

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;

            _inner?.Dispose();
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

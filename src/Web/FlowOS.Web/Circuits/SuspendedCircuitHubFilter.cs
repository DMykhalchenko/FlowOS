// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;

namespace FlowOS.Web.Circuits;

// DEC-296 item 4 (#7540) — see SuspendedCircuitPolicy. A suspended space's user may open the pages of the read-only
// set (the middleware's half) and look at them; here, every action from the browser is dropped, except on the tariff
// page. Dropped, not thrown: a HubException ends the circuit and shows the reconnect error, where a dropped click is
// simply a control that does nothing — the state the page is in.
internal sealed class SuspendedCircuitHubFilter : IHubFilter
{
    // A status read per click would be a query per click; five seconds is as stale as a suspension may go unnoticed
    // inside a circuit that opened before it.
    private static readonly TimeSpan StatusTtl = TimeSpan.FromSeconds(5);

    private readonly ConcurrentDictionary<string, string> _paths = new();
    private readonly IServiceScopeFactory _scopes;
    private readonly IMemoryCache _cache;
    private readonly ILogger<SuspendedCircuitHubFilter> _logger;

    public SuspendedCircuitHubFilter(IServiceScopeFactory scopes, IMemoryCache cache, ILogger<SuspendedCircuitHubFilter> logger)
    {
        _scopes = scopes;
        _cache = cache;
        _logger = logger;
    }

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var connection = invocationContext.Context.ConnectionId;
        var method = invocationContext.HubMethodName;

        if (SuspendedCircuitPolicy.PathAnnounced(method, invocationContext.HubMethodArguments) is { } path)
            _paths[connection] = path;

        if (SuspendedCircuitPolicy.IsUserAction(method)
            && !SuspendedCircuitPolicy.MayAct(_paths.GetValueOrDefault(connection))
            && await IsSuspendedAsync(invocationContext.Context.User).ConfigureAwait(false))
        {
            _logger.LogInformation("Dropped {HubMethod} from a suspended space's circuit on {Path}", method, _paths.GetValueOrDefault(connection));
            return null;
        }

        return await next(invocationContext).ConfigureAwait(false);
    }

    public Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        _paths.TryRemove(context.Context.ConnectionId, out _);
        return next(context, exception);
    }

    private async Task<bool> IsSuspendedAsync(ClaimsPrincipal? user)
    {
        var raw = user?.FindFirstValue("tenant_id") ?? user?.FindFirstValue("tenantId");
        if (raw is null || !TenantId.TryParse(raw, out var tenantId))
            return false;

        var status = await _cache.GetOrCreateAsync(("suspended-circuit", tenantId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = StatusTtl;
            await using var scope = _scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ITenantStatusQuery>()
                .GetStatusAsync(tenantId, CancellationToken.None).ConfigureAwait(false);
        }).ConfigureAwait(false);

        return status is TenantStatus.Suspended or TenantStatus.Deactivated;
    }
}

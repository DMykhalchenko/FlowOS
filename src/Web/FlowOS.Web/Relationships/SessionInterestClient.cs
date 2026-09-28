// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// #6292 — the student entry point: RequestSessionInterestCommand (#6232) had no caller until this.
public interface ISessionInterestClient
{
    Task<SessionInterestRequestId> RequestAsync(
        PlatformActorId studentId,
        PlatformActorId practitionerId,
        DateTimeOffset windowStartsAt,
        string? note,
        TenantId? studioHint,
        CancellationToken cancellationToken);
}

// ADR-0014 (#2454/#3154): resolves the handler from a fresh DI child scope per call, so overlapping
// calls on the same Blazor circuit never share (and race on) the one circuit-scoped DbContext.
public sealed class SessionInterestClient : ISessionInterestClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SessionInterestClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<SessionInterestRequestId> RequestAsync(
        PlatformActorId studentId,
        PlatformActorId practitionerId,
        DateTimeOffset windowStartsAt,
        string? note,
        TenantId? studioHint,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RequestSessionInterestHandler>();
        return await handler.HandleAsync(
            new RequestSessionInterestCommand(studentId, practitionerId, windowStartsAt, note, studioHint),
            cancellationToken).ConfigureAwait(false);
    }
}

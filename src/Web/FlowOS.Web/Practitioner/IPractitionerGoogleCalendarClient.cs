// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

public sealed record PractitionerGoogleCalendarStatus(
    PractitionerIntegrationStatus Status, DateTimeOffset? UpdatedAtUtc, IntegrationFailureReason? DegradeReason);

public interface IPractitionerGoogleCalendarClient
{
    Task<PractitionerGoogleCalendarStatus> GetStatusAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task DisconnectAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #4746 — Degraded -> attempt-now, wired to the aggregate's RetrySync() plus an immediate sync
    // attempt (not just the status flip — see PractitionerCalendarPullSyncJob.RetryAsync for why leaving
    // it at RetrySync alone would strand the row in Syncing forever).
    Task<PractitionerCalendarRetryOutcome> RetryAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

// Twin of PublicCalendarFeedClient (ADR-0014) — each operation resolves its handler from a fresh DI
// child scope so an overlapping read from this settings body never races the circuit-scoped
// PractitionerDbContext against the rest of the Settings page.
public sealed class PractitionerGoogleCalendarClient : IPractitionerGoogleCalendarClient
{
    private const PractitionerIntegrationProvider Provider = PractitionerIntegrationProvider.GoogleCalendar;

    private readonly IServiceScopeFactory _scopeFactory;

    public PractitionerGoogleCalendarClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PractitionerGoogleCalendarStatus> GetStatusAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPractitionerIntegrationStatusHandler>();
        var dto = await handler.HandleAsync(new GetPractitionerIntegrationStatusQuery(actorId, Provider), cancellationToken).ConfigureAwait(false);
        return new PractitionerGoogleCalendarStatus(dto.Status, dto.UpdatedAtUtc, dto.DegradeReason);
    }

    public async Task DisconnectAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RevokePractitionerIntegrationHandler>();
        await handler.HandleAsync(new RevokePractitionerIntegrationCommand(actorId, Provider), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerCalendarRetryOutcome> RetryAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var job = scope.ServiceProvider.GetRequiredService<PractitionerCalendarPullSyncJob>();
        return await job.RetryAsync(actorId, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
    }
}

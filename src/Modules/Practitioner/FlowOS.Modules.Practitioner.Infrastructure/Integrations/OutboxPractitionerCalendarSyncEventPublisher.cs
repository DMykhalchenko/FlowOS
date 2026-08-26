// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Application.Integrations;

namespace FlowOS.Modules.Practitioner.Infrastructure.Integrations;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4436) — writes
// PractitionerCalendarSyncCompleted/Failed directly into OutboxDbContext.Messages, NOT through
// DomainEventOutboxInterceptor's IHasDomainEvents drain (see IPractitionerCalendarSyncEventPublisher's own
// remarks for why). Same row shape (OutboxMessage.For) as the interceptor writes, so OutboxDrainer and any
// future IOutboxEventHandler subscriber consume it identically — the only difference is who writes the row
// and in which transaction: this write commits in its OWN OutboxDbContext SaveChanges, separate from the
// PractitionerCalendarSyncRecord/PractitionerCalendarBusyBlock save that produced the outcome it describes.
// That is an accepted, deliberate gap (no consumer exists yet, per this task's own DoD — nothing today
// depends on these two writes being atomic with each other), not an oversight.
//
// PractitionerIntegration is IPlatformOwned, so TenantId is always null here — OutboxMessage's own
// convention for platform scope (a tenant-owned aggregate's events carry its tenant; a platform-owned
// one's carry none, never a guessed one).
public sealed class OutboxPractitionerCalendarSyncEventPublisher : IPractitionerCalendarSyncEventPublisher
{
    private readonly OutboxDbContext _outbox;

    public OutboxPractitionerCalendarSyncEventPublisher(OutboxDbContext outbox) => _outbox = outbox;

    public Task PublishAsync(PractitionerCalendarSyncCompleted syncCompleted, CancellationToken cancellationToken) =>
        WriteAsync(syncCompleted, syncCompleted.OccurredAtUtc, cancellationToken);

    public Task PublishAsync(PractitionerCalendarSyncFailed syncFailed, CancellationToken cancellationToken) =>
        WriteAsync(syncFailed, syncFailed.OccurredAtUtc, cancellationToken);

    private async Task WriteAsync(object cycleEvent, DateTimeOffset occurredAtUtc, CancellationToken cancellationToken)
    {
        _outbox.Add(OutboxMessage.For(
            tenantId: null,
            cycleEvent.GetType().FullName ?? cycleEvent.GetType().Name,
            JsonSerializer.Serialize(cycleEvent, cycleEvent.GetType()),
            occurredAtUtc));

        await _outbox.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

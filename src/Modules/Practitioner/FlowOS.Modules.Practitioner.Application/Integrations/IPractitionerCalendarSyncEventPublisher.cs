// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Application.Integrations;

// Publishes the cycle-level events defined in PractitionerCalendarSyncCycleEvents.cs directly into the
// outbox (ADR-0015) — deliberately NOT via PractitionerIntegration's own IHasDomainEvents, since these
// events are additive to, not part of, that aggregate's own state-transition events. The Infrastructure
// implementation writes the SAME OutboxMessage row shape the DomainEventOutboxInterceptor drain writes,
// so OutboxDrainer and any future IOutboxEventHandler subscriber consume it identically.
public interface IPractitionerCalendarSyncEventPublisher
{
    Task PublishAsync(PractitionerCalendarSyncCompleted syncCompleted, CancellationToken cancellationToken);

    Task PublishAsync(PractitionerCalendarSyncFailed syncFailed, CancellationToken cancellationToken);
}

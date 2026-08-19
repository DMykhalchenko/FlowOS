// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Events;

// Carries no TenantId and no PlatformActorId — the first events in this module that carry no scope
// identifier at all, because a legal document belongs to the platform itself. The outbox supports
// this today: OutboxMessage.TenantId is deliberately nullable, and null there means "platform scope",
// never "we didn't know".
public sealed record LegalDocumentDrafted(
    LegalDocumentId DocumentId,
    LegalDocumentKind Kind,
    DocumentVersion Version,
    DateTimeOffset OccurredAt);

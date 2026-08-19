// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Events;

// The trigger the consent slice will subscribe to: "re-prompt at next sign-in on a material version
// change" (docs/ui/blueprints/privacy-consent-legal-ux.md). No IOutboxEventHandler is registered for
// it yet and none should be added here — the acceptance record it would drive does not exist. The
// drainer marks an event type with no subscriber as handled-with-no-subscriber by design, so raising
// it now costs nothing and gives that slice a live event log to attach to.
public sealed record LegalDocumentPublished(
    LegalDocumentId DocumentId,
    LegalDocumentKind Kind,
    DocumentVersion Version,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset OccurredAt);

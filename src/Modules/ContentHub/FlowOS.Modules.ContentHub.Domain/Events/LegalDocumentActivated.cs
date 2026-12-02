// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Events;

// An announced version reached its date of effect and became the instrument in force (DEC-304 item 3). Nobody pressed
// a key, so there is no operator; the audit entry of the decision is the publish that announced it.
public sealed record LegalDocumentActivated(
    LegalDocumentId DocumentId,
    LegalDocumentKind Kind,
    DocumentVersion Version,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset OccurredAt);

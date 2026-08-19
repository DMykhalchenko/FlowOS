// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Events;

public sealed record LegalDocumentSuperseded(
    LegalDocumentId DocumentId,
    LegalDocumentKind Kind,
    DocumentVersion Version,
    DateTimeOffset OccurredAt);

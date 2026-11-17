// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Events;

// The trigger the consent slice will subscribe to: "re-prompt at next sign-in on a material version
// change" (docs/ui/blueprints/privacy-consent-legal-ux.md). The consent slice's handler does not exist —
// the acceptance record it would drive does not exist — and none should be added for THAT purpose here.
// The one subscriber that IS registered (#5971) is the operator audit bridge in Web, which reads only
// OperatorId to record who published; it drives no consent behaviour.
//
// OperatorId is the PlatformActorId of the operator who published, and null when nobody did: the startup
// seeder (LegalDocumentSeeder) publishes the platform's own baseline documents, and attributing that to an
// operator would be a false audit entry. The bridge skips a null.
public sealed record LegalDocumentPublished(
    LegalDocumentId DocumentId,
    LegalDocumentKind Kind,
    DocumentVersion Version,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset OccurredAt,
    PlatformActorId? OperatorId = null,
    // DEC-306 (#7560): why the operator published — null for the startup seeder, which has no operator.
    string? Reason = null);

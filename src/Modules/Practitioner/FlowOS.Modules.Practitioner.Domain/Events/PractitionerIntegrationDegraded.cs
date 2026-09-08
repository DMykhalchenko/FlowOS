// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record PractitionerIntegrationDegraded(
    PlatformActorId ActorId,
    PractitionerIntegrationId IntegrationId,
    PractitionerIntegrationProvider Provider,
    IntegrationFailureReason Reason,
    DateTimeOffset OccurredAt);

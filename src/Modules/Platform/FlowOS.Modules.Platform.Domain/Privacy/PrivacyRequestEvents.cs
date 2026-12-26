// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Privacy;

public sealed record DataExportRequested(PlatformActorId ActorId, PrivacyRequestId RequestId, DateTimeOffset RequestedAtUtc);
public sealed record AccountDeletionRequested(PlatformActorId ActorId, PrivacyRequestId RequestId, DateTimeOffset RequestedAtUtc);
public sealed record DataCorrectionRequested(PlatformActorId ActorId, PrivacyRequestId RequestId, DateTimeOffset RequestedAtUtc);

// The terminal pair (#3860). Both carry RequestType because a subscriber acting on the outcome — telling
// the person their export is ready, or that their deletion is done — needs to know WHICH obligation was
// discharged, and the request id alone would force every consumer back into the Platform module to ask.
public sealed record PrivacyRequestCompleted(
    PlatformActorId ActorId,
    PrivacyRequestId RequestId,
    PrivacyRequestType RequestType,
    string ResolvedBy,
    DateTimeOffset ResolvedAtUtc);

// DEC-326 (#7594): the person withdrew the request. Carries no operator — the actor of the entry IS the person.
public sealed record PrivacyRequestCancelled(
    PlatformActorId ActorId,
    PrivacyRequestId RequestId,
    DateTimeOffset CancelledAtUtc);

public sealed record PrivacyRequestRejected(
    PlatformActorId ActorId,
    PrivacyRequestId RequestId,
    PrivacyRequestType RequestType,
    string ResolvedBy,
    string Reason,
    DateTimeOffset ResolvedAtUtc);

/// <summary>The operator reminded the spaces of the account about its deletion request (#13553).</summary>
public sealed record PrivacySpacesReminded(
    PlatformActorId ActorId,
    PrivacyRequestId RequestId,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset OccurredAtUtc);

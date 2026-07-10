using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Privacy;

public sealed record DataExportRequested(PlatformActorId ActorId, PrivacyRequestId RequestId, DateTimeOffset RequestedAtUtc);
public sealed record AccountDeletionRequested(PlatformActorId ActorId, PrivacyRequestId RequestId, DateTimeOffset RequestedAtUtc);

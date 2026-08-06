using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Domain.Events;

public sealed record MessengerIdentityBindingRevoked(
    TenantId TenantId,
    MessengerBindingId BindingId,
    PlatformActorId ActorId,
    string Reason,
    DateTimeOffset OccurredAtUtc);

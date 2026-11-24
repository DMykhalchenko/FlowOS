// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using NSubstitute;

namespace FlowOS.Tests.Component;

// A push-subscription repository that knows one person's one device, or none — for a handler test that asks «is the student pushed».
internal static class PushDevices
{
    public static IPushSubscriptionRepository For(PlatformActorId? owner)
    {
        var repository = Substitute.For<IPushSubscriptionRepository>();
        if (owner is { } actor)
            repository.GetByActorAsync(actor, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PushSubscription>>(
                [PushSubscription.Register(actor, "https://push.example.net/a", "key", "auth", "phone", new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero))]));
        return repository;
    }
}

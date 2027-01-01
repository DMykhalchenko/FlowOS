// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>A conversion to tell a teacher's dataset.</summary>
public sealed class TeacherPendingAdsConversion : PendingAdsConversion, IPlatformOwned
{
    public PlatformActorId ActorId { get; private set; }

    private TeacherPendingAdsConversion() { }

    public static TeacherPendingAdsConversion Of(PlatformActorId actorId, Guid visitorKey, AdsConversionKind kind, Guid subjectId, DateTimeOffset now)
    {
        var conversion = new TeacherPendingAdsConversion { ActorId = actorId };
        conversion.Record(visitorKey, kind, subjectId, now);
        return conversion;
    }
}

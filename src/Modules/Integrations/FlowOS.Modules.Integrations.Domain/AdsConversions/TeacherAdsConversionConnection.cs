// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>
/// A teacher's own Meta dataset. One row per person. It serves the classes the teacher owns wherever they are held, a rented hall included
/// (DEC-456): the hall's space has no part in it.
/// </summary>
public sealed class TeacherAdsConversionConnection : AdsConversionConnection, IPlatformOwned
{
    public PlatformActorId ActorId { get; private set; }

    private TeacherAdsConversionConnection() { }

    public static TeacherAdsConversionConnection For(PlatformActorId actorId) => new() { ActorId = actorId };

    private protected override object Connected(string datasetId, AcceptedProcessingTerms terms, DateTimeOffset now) =>
        new TeacherAdsConversionsConnected(ActorId, datasetId, terms.Version, now);

    private protected override object Disconnected(DateTimeOffset now) => new TeacherAdsConversionsDisconnected(ActorId, now);
}

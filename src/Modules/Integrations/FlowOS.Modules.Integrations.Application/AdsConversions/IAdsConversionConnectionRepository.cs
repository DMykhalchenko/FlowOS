// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public interface IAdsConversionConnectionRepository
{
    Task<SpaceAdsConversionConnection?> FindForSpaceAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task<TeacherAdsConversionConnection?> FindForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>As the database has it now, for reading only: a pass over many events must see an owner who disconnected meanwhile.</summary>
    Task<AdsConversionConnection?> ReadAsync(AdsRecipient recipient, CancellationToken cancellationToken);

    /// <summary>Remembers the moment of an event this dataset took, for the owner to see. An older event, or a dataset replaced since, changes nothing.</summary>
    Task RecordEventAsync(AdsRecipient recipient, string datasetId, DateTimeOffset at, CancellationToken cancellationToken);

    // GDPR erasure: the row itself goes, not only its token.
    Task RemoveForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    void Add(AdsConversionConnection connection);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>False when somebody else changed the same connection first: two first connects at once, or a write over a row that moved on.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Releases;

namespace FlowOS.Modules.Platform.Application.Releases;

public interface IReleasePublicationRepository
{
    Task AddAsync(ReleasePublication publication, CancellationToken cancellationToken);

    // The window ids already published (announced or baselined).
    Task<IReadOnlySet<string>> GetPublishedWindowIdsAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

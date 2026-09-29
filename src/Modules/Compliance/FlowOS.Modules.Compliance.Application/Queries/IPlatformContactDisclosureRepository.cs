// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Compliance.Domain.Aggregates;

namespace FlowOS.Modules.Compliance.Application.Queries;

public interface IPlatformContactDisclosureRepository
{
    Task AddAsync(PlatformContactDisclosure disclosure, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

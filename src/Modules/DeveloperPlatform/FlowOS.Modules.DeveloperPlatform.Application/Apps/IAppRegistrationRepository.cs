// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Apps;

public interface IAppRegistrationRepository
{
    Task<AppRegistration?> FindAsync(AppRegistrationId id, CancellationToken cancellationToken);
    void Add(AppRegistration app);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

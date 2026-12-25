// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Apps;

public interface IAppRegistrationRepository
{
    Task<AppRegistration?> FindAsync(AppRegistrationId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<AppRegistration>> GetOfDeveloperAsync(DeveloperAccountId developerId, CancellationToken cancellationToken);
    /// <summary>Every app with a version waiting for the operator's review.</summary>
    Task<IReadOnlyList<AppRegistration>> GetAwaitingReviewAsync(CancellationToken cancellationToken);
    void Add(AppRegistration app);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

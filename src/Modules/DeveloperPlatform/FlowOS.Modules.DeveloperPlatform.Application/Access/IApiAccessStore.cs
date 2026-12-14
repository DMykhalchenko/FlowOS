// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Application.Access;

// Tokens and codes are found by the hash of what the caller presents: there is no ambient studio at this door.
public interface IApiAccessStore
{
    Task<AuthorizationCode?> FindCodeAsync(string hash, CancellationToken cancellationToken);
    Task<ApiToken?> FindTokenAsync(string hash, CancellationToken cancellationToken);
    void Add(ApiToken token);
    void Add(AuthorizationCode code);
    Task RemoveFamilyAsync(Guid familyId, CancellationToken cancellationToken);
    Task RemoveExpiredAsync(AppInstallationId installationId, DateTimeOffset now, CancellationToken cancellationToken);

    // False: another request used the same code or token first.
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Privacy;

/// <summary>
/// The operator's end of the privacy queue (#3860) — deliberately separate from
/// <see cref="IPrivacyRequestClient"/>, which serves a person their OWN requests.
/// </summary>
/// <remarks>
/// Splitting them keeps the disclosure boundary visible in the type system: every read here names other
/// people (the subject's email is the point), so the surfaces that may call it are exactly the surfaces
/// behind <c>AuthorizationPolicies.PlatformAdmin</c>. Mixing the two on one client would put a
/// queue-wide read one autocomplete away from the settings tab.
/// </remarks>
public interface IPrivacyRequestAdminClient
{
    Task<IReadOnlyList<PrivacyRequestQueueItem>> GetQueueAsync(CancellationToken cancellationToken);

    /// <summary>The machine half of the export requests (#5986) — state and metadata, never content.</summary>
    Task<IReadOnlyList<DataExportPackageOperatorItem>> GetExportPackagesAsync(CancellationToken cancellationToken);

    Task<PrivacyRequestResult> ResolveAsync(
        Guid requestId, bool completed, string resolvedBy, string? note, string? artifactReference,
        OperatorContext @operator, CancellationToken cancellationToken);

    /// <summary>DEC-303 (#7556): one step of an account-deletion request, with its audit entry. The execution is the last step.</summary>
    Task<PrivacyRequestResult> AdvanceStepAsync(
        Guid requestId, PrivacyRequestStepKind step, string operatorName, int notified, int total, string? note,
        OperatorContext @operator, CancellationToken cancellationToken);

    /// <summary>In how many spaces the account is a client — the «M» of «простори повідомлено N з M».</summary>
    Task<int> CountSpacesOfAccountAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>«Нагадати простору» (#13553): once a day.</summary>
    Task<PrivacyRequestResult> RemindSpacesAsync(
        Guid requestId, string operatorName, string? note, OperatorContext @operator, CancellationToken cancellationToken);
}

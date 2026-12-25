// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Web.Platform;

/// <summary>The platform operator's screen of third-party apps (#13021). The page asks the platform-admin gate before every call.
/// A refusal is an answer with a typed error key, never an exception.</summary>
public interface IPlatformAppsAdminClient
{
    Task<IReadOnlyList<OperatorVersionRow>> ListPendingVersionsAsync(CancellationToken cancellationToken);

    Task<string?> ApproveVersionAsync(OperatorContext @operator, Guid appId, int number, string reason, CancellationToken cancellationToken);

    Task<string?> RejectVersionAsync(OperatorContext @operator, Guid appId, int number, string reason, CancellationToken cancellationToken);

    Task<IReadOnlyList<OperatorReportRow>> ListReportsAsync(CancellationToken cancellationToken);

    Task<string?> FileReportAsync(OperatorContext @operator, Guid appId, bool security, string description, CancellationToken cancellationToken);

    Task<string?> DecideReportAsync(
        OperatorContext @operator, Guid reportId, OperatorReportDecision decision, string note, CancellationToken cancellationToken);

    Task<IReadOnlyList<OperatorDeveloperRow>> ListDevelopersAsync(CancellationToken cancellationToken);

    Task<string?> VerifyDeveloperAsync(OperatorContext @operator, Guid developerId, string reason, CancellationToken cancellationToken);

    Task<string?> SuspendDeveloperAsync(
        OperatorContext @operator, Guid developerId, OperatorSuspensionKind kind, string reason, CancellationToken cancellationToken);

    Task<string?> ReinstateDeveloperAsync(OperatorContext @operator, Guid developerId, string reason, CancellationToken cancellationToken);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public sealed record GetDataExportPackageByIdQuery(DataExportPackageId Id);

/// <summary>
/// What a package looks like from outside — <b>never its token</b>.
/// </summary>
/// <remarks>
/// The token is a credential guarding a complete personal dossier, and it is minted once, handed to the
/// notification, and afterwards only ever COMPARED against (<c>DataExportDeliveryLink.Matches</c>). A read
/// surface that returned it would make every caller of this query a second way to reach the dossier. The
/// link is described by what an operator actually needs — when it expires, and how much of its budget is
/// left.
/// </remarks>
public sealed record DataExportPackageDto(
    Guid PackageId,
    Guid ActorId,
    Guid PrivacyRequestId,
    string Status,
    string? ArtifactRef,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? BuiltAtUtc,
    DateTimeOffset? DeliveredAtUtc,
    DateTimeOffset? LinkExpiresAtUtc,
    int LinkUseCount,
    int LinkMaxUses,
    string? FailureReason);

public sealed class GetDataExportPackageByIdQueryHandler
{
    private readonly IDataExportPackageRepository _packages;

    public GetDataExportPackageByIdQueryHandler(IDataExportPackageRepository packages) => _packages = packages;

    public async Task<DataExportPackageDto?> HandleAsync(
        GetDataExportPackageByIdQuery query, CancellationToken cancellationToken)
    {
        var package = await _packages.FindByIdAsync(query.Id, cancellationToken).ConfigureAwait(false);
        if (package is null)
            return null;

        var link = package.DeliveryLink;
        return new DataExportPackageDto(
            package.Id.Value,
            package.ActorId.Value,
            package.PrivacyRequestId.Value,
            package.Status.ToString(),
            package.ArtifactRef,
            package.RequestedAtUtc,
            package.BuiltAtUtc,
            package.DeliveredAtUtc,
            link?.ExpiresAtUtc,
            link?.UseCount ?? 0,
            link?.MaxUses ?? 0,
            package.FailureReason);
    }
}

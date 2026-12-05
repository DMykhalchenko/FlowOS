// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>The person's own export that can still be taken in the app (#12191), for «Приватність».</summary>
public sealed record GetMyDataExportQuery(PlatformActorId Actor, DateTimeOffset Now);

/// <summary>What the person sees of their own export: which one, and until when it can be taken. Never the token.</summary>
public sealed record MyDataExportDto(Guid PackageId, Guid PrivacyRequestId, DateTimeOffset AvailableUntilUtc);

public sealed class GetMyDataExportQueryHandler
{
    private readonly IDataExportPackageRepository _packages;

    public GetMyDataExportQueryHandler(IDataExportPackageRepository packages) => _packages = packages;

    /// <summary>The newest package with an archive whose window is still open, or null.</summary>
    public async Task<MyDataExportDto?> HandleAsync(GetMyDataExportQuery query, CancellationToken cancellationToken)
    {
        var packages = await _packages.GetWithArtifactByActorAsync(query.Actor, cancellationToken).ConfigureAwait(false);

        return packages
            .Where(p => p.DeliveryLink is { } link && !link.IsExpired(query.Now))
            .OrderByDescending(p => p.RequestedAtUtc)
            .Select(p => new MyDataExportDto(p.Id.Value, p.PrivacyRequestId.Value, p.DeliveryLink!.Value.ExpiresAtUtc))
            .FirstOrDefault();
    }
}

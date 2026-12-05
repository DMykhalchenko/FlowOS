// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>The signed-in person takes their own export in the app (#12191); answers with the key the archive is stored under.</summary>
public sealed record TakeOwnDataExportCommand(PlatformActorId Actor, DataExportPackageId PackageId, DateTimeOffset Now);

public sealed class TakeOwnDataExportHandler
{
    private readonly IDataExportPackageRepository _packages;

    public TakeOwnDataExportHandler(IDataExportPackageRepository packages) => _packages = packages;

    /// <remarks>
    /// Every refusal comes out of the aggregate (<c>DataExportPackage.TakeInApp</c>): another person's
    /// package, an expired window and a package with no archive all answer <c>privacy.export_link_invalid</c>.
    /// A double click on the first download can race on <c>xmin</c>: the loser re-reads and asks again, and a
    /// package the winner already delivered is simply served.
    /// </remarks>
    public async Task<string> HandleAsync(TakeOwnDataExportCommand command, CancellationToken cancellationToken)
    {
        var package = await _packages.FindByIdAsync(command.PackageId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("privacy.export_link_invalid");

        package.TakeInApp(command.Actor, command.Now);
        if (await _packages.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false))
            return package.ArtifactRef ?? throw new InvalidOperationException("privacy.export_link_invalid");

        var reread = await _packages.ReReadAsync(package, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("privacy.export_link_invalid");
        reread.TakeInApp(command.Actor, command.Now);
        await _packages.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return reread.ArtifactRef ?? throw new InvalidOperationException("privacy.export_link_invalid");
    }
}

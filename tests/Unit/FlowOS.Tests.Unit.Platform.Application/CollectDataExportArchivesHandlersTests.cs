// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>#4666 — collecting an archive once it is no longer owed: the clock-driven sweep and the Art. 17 erasure.</summary>
public sealed class CollectDataExportArchivesHandlersTests
{
    private const string Token = "export-token-for-tests-only";

    private readonly FakeDataExportPackageRepository _packages = new();
    private readonly RecordingPrivacyExportStore _store = new();

    private CollectExpiredDataExportArchivesHandler Sweep() => new(_packages, _store);
    private CollectDataExportArchivesForErasureHandler Erasure() => new(_packages, _store);

    private DataExportPackage BuiltPackage(PlatformActorId actor, DateTimeOffset now, string artifactRef)
    {
        var package = DataExportPackage.Begin(actor, new PrivacyRequestId(Guid.NewGuid()), now);
        package.Build(artifactRef, DataExportDeliveryLink.Issue(Token, now), now);
        package.ClearDomainEvents();
        _packages.AddAsync(package, default).GetAwaiter().GetResult();
        return package;
    }

    [Fact]
    public async Task Sweep_CollectsAnExpiredPackage_AndDeletesItsArchiveFromTheStore()
    {
        var now = DateTimeOffset.UtcNow;
        var package = BuiltPackage(new PlatformActorId(Guid.NewGuid()), now, "privacy-exports/a/package.zip");
        var sweepAt = now.Add(DataExportDeliveryLink.Lifetime).AddTicks(1);

        var collected = await Sweep().HandleAsync(new CollectExpiredDataExportArchivesCommand(sweepAt), default);

        Assert.Equal(1, collected);
        Assert.Null(package.ArtifactRef);
        Assert.Equal(["privacy-exports/a/package.zip"], _store.Deleted);
    }

    [Fact]
    public async Task Sweep_NeverTouchesAPackageWithALiveLink()
    {
        var now = DateTimeOffset.UtcNow;
        var package = BuiltPackage(new PlatformActorId(Guid.NewGuid()), now, "privacy-exports/b/package.zip");

        // Well inside the seven-day lifetime — a live link the download endpoint still serves.
        var collected = await Sweep().HandleAsync(new CollectExpiredDataExportArchivesCommand(now.AddDays(1)), default);

        Assert.Equal(0, collected);
        Assert.Equal("privacy-exports/b/package.zip", package.ArtifactRef);
        Assert.Empty(_store.Deleted);
    }

    [Fact]
    public async Task Sweep_WithNothingToCollect_ReturnsZeroAndDoesNotTouchTheStore()
    {
        var collected = await Sweep().HandleAsync(new CollectExpiredDataExportArchivesCommand(DateTimeOffset.UtcNow), default);

        Assert.Equal(0, collected);
        Assert.Empty(_store.Deleted);
    }

    [Fact]
    public async Task Erasure_CollectsAnActorsPackage_EvenWhileItsLinkIsStillLive()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var package = BuiltPackage(actor, now, "privacy-exports/c/package.zip");

        var collected = await Erasure().HandleAsync(new CollectDataExportArchivesForErasureCommand(actor, now.AddMinutes(1)), default);

        Assert.Equal(1, collected);
        Assert.Null(package.ArtifactRef);
        Assert.Equal(["privacy-exports/c/package.zip"], _store.Deleted);
    }

    [Fact]
    public async Task Erasure_DoesNotTouchAnotherActorsPackage()
    {
        var erased = new PlatformActorId(Guid.NewGuid());
        var other = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var otherPackage = BuiltPackage(other, now, "privacy-exports/d/package.zip");

        var collected = await Erasure().HandleAsync(new CollectDataExportArchivesForErasureCommand(erased, now), default);

        Assert.Equal(0, collected);
        Assert.Equal("privacy-exports/d/package.zip", otherPackage.ArtifactRef);
        Assert.Empty(_store.Deleted);
    }

    [Fact]
    public async Task Erasure_ForAnActorWithNoPackage_ReturnsZeroAndDoesNotThrow()
    {
        var collected = await Erasure().HandleAsync(
            new CollectDataExportArchivesForErasureCommand(new PlatformActorId(Guid.NewGuid()), DateTimeOffset.UtcNow), default);

        Assert.Equal(0, collected);
    }
}

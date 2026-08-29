// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>#4668 — the third outcome nothing else handles: a Built package whose delivery never gets a verdict.</summary>
public sealed class FailStalledDataExportPackagesHandlerTests
{
    private const string Token = "export-token-for-tests-only";

    private readonly FakeDataExportPackageRepository _packages = new();

    private FailStalledDataExportPackagesHandler Sweep() => new(_packages);

    private DataExportPackage BuiltPackage(DateTimeOffset builtAt)
    {
        var package = DataExportPackage.Begin(
            new PlatformActorId(Guid.NewGuid()), new PrivacyRequestId(Guid.NewGuid()), builtAt);
        package.Build("privacy-exports/x/package.zip", DataExportDeliveryLink.Issue(Token, builtAt), builtAt);
        package.ClearDomainEvents();
        _packages.AddAsync(package, default).GetAwaiter().GetResult();
        return package;
    }

    [Fact]
    public async Task Sweep_FailsABuiltPackageWithNoVerdictPastTheTimeout()
    {
        var now = DateTimeOffset.UtcNow;
        var package = BuiltPackage(now - DataExportDeliveryStallTimeout.Value - TimeSpan.FromMinutes(1));

        var failed = await Sweep().HandleAsync(new FailStalledDataExportPackagesCommand(now), default);

        Assert.Equal(1, failed);
        Assert.Equal(DataExportPackageStatus.Failed, package.Status);
        Assert.Equal("privacy.export_delivery_stalled", package.FailureReason);
    }

    [Fact]
    public async Task Sweep_NeverTouchesAPackageStillWellWithinTheTimeout()
    {
        var now = DateTimeOffset.UtcNow;
        // An ordinary in-flight handover: built a minute ago, verdict due any moment.
        var package = BuiltPackage(now.AddMinutes(-1));

        var failed = await Sweep().HandleAsync(new FailStalledDataExportPackagesCommand(now), default);

        Assert.Equal(0, failed);
        Assert.Equal(DataExportPackageStatus.Built, package.Status);
        Assert.Null(package.FailureReason);
    }

    [Fact]
    public async Task Sweep_NeverTouchesADeliveredPackage_EvenOneBuiltLongAgo()
    {
        var now = DateTimeOffset.UtcNow;
        var builtAt = now - DataExportDeliveryStallTimeout.Value - TimeSpan.FromDays(1);
        var package = BuiltPackage(builtAt);
        package.RecordDelivered(builtAt.AddSeconds(5));

        var failed = await Sweep().HandleAsync(new FailStalledDataExportPackagesCommand(now), default);

        Assert.Equal(0, failed);
        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
    }

    [Fact]
    public async Task Sweep_NeverTouchesAPackageAlreadyFailed()
    {
        var now = DateTimeOffset.UtcNow;
        var builtAt = now - DataExportDeliveryStallTimeout.Value - TimeSpan.FromDays(1);
        var package = BuiltPackage(builtAt);
        package.Fail("privacy.export_notification_undeliverable", builtAt.AddSeconds(5));

        var failed = await Sweep().HandleAsync(new FailStalledDataExportPackagesCommand(now), default);

        Assert.Equal(0, failed);
        Assert.Equal("privacy.export_notification_undeliverable", package.FailureReason);
    }

    [Fact]
    public async Task Sweep_WithNothingStalled_ReturnsZero()
    {
        var failed = await Sweep().HandleAsync(new FailStalledDataExportPackagesCommand(DateTimeOffset.UtcNow), default);

        Assert.Equal(0, failed);
    }
}

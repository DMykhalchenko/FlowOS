// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>#5986 — which packages a human still owes something for, and in what order.</summary>
public sealed class GetDataExportPackagesForOperatorQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeReader _reader = new();

    private Task<IReadOnlyList<DataExportPackageOperatorItem>> RunAsync() =>
        new GetDataExportPackagesForOperatorQueryHandler(_reader)
            .HandleAsync(new GetDataExportPackagesForOperatorQuery(Now), default);

    private static DataExportPackageOperatorRow Row(
        DataExportPackageStatus status, bool requestOpen = true, DateTimeOffset? built = null, DateTimeOffset? requested = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "a@example.com", status, requestOpen,
            requested ?? Now.AddDays(-2), built, null, null, null, null);

    [Fact]
    public async Task BuiltPastTheStallTimeout_IsStalledAndNeedsAttention()
    {
        _reader.Rows = [Row(DataExportPackageStatus.Built, built: Now - DataExportDeliveryStallTimeout.Value - TimeSpan.FromMinutes(1))];

        var item = Assert.Single(await RunAsync());

        Assert.True(item.IsStalled);
        Assert.True(item.NeedsAttention);
    }

    [Fact]
    public async Task BuiltWithinTheTimeout_IsInFlight_NotStalled()
    {
        _reader.Rows = [Row(DataExportPackageStatus.Built, built: Now.AddMinutes(-5))];

        var item = Assert.Single(await RunAsync());

        Assert.False(item.IsStalled);
        Assert.False(item.NeedsAttention);
    }

    [Fact]
    public async Task Failed_NeedsAttention_OnlyWhileItsRequestIsStillOpen()
    {
        _reader.Rows =
        [
            Row(DataExportPackageStatus.Failed, requestOpen: true),
            Row(DataExportPackageStatus.Failed, requestOpen: false),
        ];

        var items = await RunAsync();

        Assert.Single(items, i => i.NeedsAttention);
        Assert.Single(items, i => !i.NeedsAttention);
    }

    [Theory]
    [InlineData(DataExportPackageStatus.Building)]
    [InlineData(DataExportPackageStatus.Delivered)]
    public async Task BuildingAndDelivered_NeverNeedAttention(DataExportPackageStatus status)
    {
        _reader.Rows = [Row(status)];

        Assert.False(Assert.Single(await RunAsync()).NeedsAttention);
    }

    [Fact]
    public async Task AttentionComesFirst_ThenNewestRequestFirst()
    {
        var quiet = Row(DataExportPackageStatus.Building, requested: Now.AddHours(-1));
        var oldBroken = Row(DataExportPackageStatus.Failed, requested: Now.AddDays(-9));
        var newBroken = Row(DataExportPackageStatus.Failed, requested: Now.AddDays(-2));
        _reader.Rows = [quiet, oldBroken, newBroken];

        var items = await RunAsync();

        Assert.Equal([newBroken.PackageId, oldBroken.PackageId, quiet.PackageId], items.Select(i => i.PackageId));
    }

    [Fact]
    public async Task AsksTheReaderForA30DayDeliveredWindow()
    {
        await RunAsync();

        Assert.Equal(Now.AddDays(-30), _reader.DeliveredSince);
    }

    private sealed class FakeReader : IDataExportPackageOperatorReader
    {
        public IReadOnlyList<DataExportPackageOperatorRow> Rows { get; set; } = [];
        public DateTimeOffset DeliveredSince { get; private set; }

        public Task<IReadOnlyList<DataExportPackageOperatorRow>> GetAsync(
            DateTimeOffset deliveredSince, int limit, CancellationToken cancellationToken)
        {
            DeliveredSince = deliveredSince;
            return Task.FromResult(Rows);
        }
    }
}

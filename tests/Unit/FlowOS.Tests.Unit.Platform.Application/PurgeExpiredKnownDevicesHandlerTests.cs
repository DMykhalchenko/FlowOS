using FlowOS.Modules.Platform.Application.KnownDevices;
using FlowOS.Modules.Platform.Domain.Identity;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-337 item 5 — the sweep asks the store to delete what was last seen 90 days ago or earlier, and nothing newer.
public sealed class PurgeExpiredKnownDevicesHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_PassesTheCutoffNinetyDaysBack_AndReturnsTheCount()
    {
        var repository = Substitute.For<IKnownDeviceRepository>();
        repository.DeleteLastSeenAtOrBeforeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(4);

        var purged = await new PurgeExpiredKnownDevicesHandler(repository).HandleAsync(Now, CancellationToken.None);

        Assert.Equal(4, purged);
        await repository.Received(1).DeleteLastSeenAtOrBeforeAsync(Now - KnownDevice.Retention, Arg.Any<CancellationToken>());
    }
}

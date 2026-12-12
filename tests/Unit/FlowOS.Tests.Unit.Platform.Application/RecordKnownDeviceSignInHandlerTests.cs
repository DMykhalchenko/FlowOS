using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.KnownDevices;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #12717 / DEC-337 item 5 — what a successful sign-in does about the device it came from.
public sealed class RecordKnownDeviceSignInHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset at) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => at;
    }

    private sealed class InMemoryDevices : IKnownDeviceRepository
    {
        public List<KnownDevice> Rows { get; } = [];

        public int Saves { get; private set; }

        public Task<KnownDevice?> FindAsync(PlatformActorId actorId, string deviceHash, CancellationToken cancellationToken)
            => Task.FromResult(Rows.FirstOrDefault(d => d.ActorId == actorId && d.DeviceHash == deviceHash));

        public Task<bool> AnyAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Rows.Any(d => d.ActorId == actorId));

        public Task AddAsync(KnownDevice device, CancellationToken cancellationToken)
        {
            Rows.Add(device);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saves++;
            return Task.CompletedTask;
        }

        public Task<int> DeleteLastSeenAtOrBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<int> DeleteAllForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private static RecordKnownDeviceSignInHandler Handler(InMemoryDevices devices, DateTimeOffset? at = null)
        => new(devices, new FixedClock(at ?? Now));

    private static RecordKnownDeviceSignInCommand Command(PlatformActorId actor, string? deviceId, string label = "Chrome · Windows", SignInWay way = SignInWay.Phone)
        => new(actor, deviceId, label, way);

    [Fact]
    public async Task TheFirstSignInOfAnAccount_IsRecorded_AndNobodyIsTold()
    {
        var devices = new InMemoryDevices();
        var actor = PlatformActorId.New();

        var result = await Handler(devices).HandleAsync(Command(actor, null), CancellationToken.None);

        Assert.False(result.IsNew);
        Assert.True(KnownDevice.IsWellFormedDeviceId(result.DeviceId));
        var row = Assert.Single(devices.Rows);
        Assert.Equal(KnownDevice.HashOf(result.DeviceId), row.DeviceHash);
        Assert.Empty(row.DomainEvents);
    }

    [Fact]
    public async Task ARepeatSignIn_FromTheMarkedDevice_MovesLastSeenOn_AndSaysNothing()
    {
        var devices = new InMemoryDevices();
        var actor = PlatformActorId.New();
        var first = await Handler(devices).HandleAsync(Command(actor, null), CancellationToken.None);

        var again = await Handler(devices, Now.AddDays(5)).HandleAsync(Command(actor, first.DeviceId, "Firefox · Linux", SignInWay.Passkey), CancellationToken.None);

        Assert.False(again.IsNew);
        Assert.Equal(first.DeviceId, again.DeviceId);
        var row = Assert.Single(devices.Rows);
        Assert.Equal(Now.AddDays(5), row.LastSeenAt);
        Assert.Equal("Firefox · Linux", row.Label);
        Assert.Empty(row.DomainEvents);
    }

    [Fact]
    public async Task ASignInFromADeviceWithNoMark_WhenTheAccountHasOthers_IsNew_AndTheEventRidesWithTheRow()
    {
        var devices = new InMemoryDevices();
        var actor = PlatformActorId.New();
        await Handler(devices).HandleAsync(Command(actor, null), CancellationToken.None);

        var result = await Handler(devices, Now.AddDays(1)).HandleAsync(Command(actor, null, "Safari · iOS", SignInWay.Google), CancellationToken.None);

        Assert.True(result.IsNew);
        Assert.Equal(2, devices.Rows.Count);
        var detected = Assert.IsType<NewSignInDetected>(Assert.Single(devices.Rows[1].DomainEvents));
        Assert.Equal(actor, detected.ActorId);
        Assert.Equal("Safari · iOS", detected.DeviceLabel);
        Assert.Equal(SignInWay.Google, detected.Way);
        Assert.Equal(Now.AddDays(1), detected.OccurredAt);
    }

    [Fact]
    public async Task AMarkThatIsNotOnRecordForThisAccount_IsNew_ButKeepsItsId_SoTwoAccountsOnOneBrowserDoNotFlap()
    {
        var devices = new InMemoryDevices();
        var one = PlatformActorId.New();
        var two = PlatformActorId.New();
        var onOne = await Handler(devices).HandleAsync(Command(one, null), CancellationToken.None);
        await Handler(devices).HandleAsync(Command(two, null), CancellationToken.None);

        var onTwo = await Handler(devices).HandleAsync(Command(two, onOne.DeviceId), CancellationToken.None);
        var backOnOne = await Handler(devices).HandleAsync(Command(one, onOne.DeviceId), CancellationToken.None);

        Assert.True(onTwo.IsNew);
        Assert.Equal(onOne.DeviceId, onTwo.DeviceId);
        Assert.False(backOnOne.IsNew);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("this-is-not-the-right-length-and-has-spaces in it")]
    public async Task AMarkOfTheWrongShape_IsNeverTrusted_ANewIdIsMade(string presented)
    {
        var devices = new InMemoryDevices();
        var actor = PlatformActorId.New();
        await Handler(devices).HandleAsync(Command(actor, null), CancellationToken.None);

        var result = await Handler(devices).HandleAsync(Command(actor, presented), CancellationToken.None);

        Assert.True(result.IsNew);
        Assert.NotEqual(presented, result.DeviceId);
        Assert.True(KnownDevice.IsWellFormedDeviceId(result.DeviceId));
    }

    [Fact]
    public async Task AfterEveryRecordAgedOut_TheNextSignInIsTheFirstAgain_AndSilent()
    {
        var devices = new InMemoryDevices();
        var actor = PlatformActorId.New();
        await Handler(devices).HandleAsync(Command(actor, null), CancellationToken.None);
        devices.Rows.Clear();

        var result = await Handler(devices, Now.AddDays(120)).HandleAsync(Command(actor, null), CancellationToken.None);

        Assert.False(result.IsNew);
    }
}

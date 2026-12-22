using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Modules.Platform.Application.KnownDevices;
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Identity;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-303 (#7556): the account of an executed deletion is erased and the row stays as a tombstone the history can point at.
public sealed class EraseDeletedAccountHandlerTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => At;
    }

    private static FlowOSUser Person()
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), "person@example.test");
        user.PasswordHash = "hash";
        user.PhoneNumberConfirmed = true;
        user.SetAvatar("avatars/a.png");
        return user;
    }

    [Fact]
    public async Task Erase_ClearsTheIdentity_KeepsTheRow_DropsTheLogins_AndSavesOnce()
    {
        var user = Person();
        var stamp = user.ConcurrencyStamp;
        var store = Substitute.For<IAccountMergeStore>();
        store.FindAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        await new EraseDeletedAccountHandler(store, Substitute.For<IKnownDeviceRepository>(), Substitute.For<IDeviceSessionRepository>(), new FixedClock())
            .HandleAsync(new EraseDeletedAccountCommand(PlatformActorId.From(user.Id)), CancellationToken.None);

        Assert.True(user.IsDeleted);
        Assert.Equal(At, user.DeletedAtUtc);
        Assert.Null(user.Email);
        Assert.Null(user.PhoneNumber);
        Assert.Null(user.PasswordHash);
        Assert.Null(user.AvatarRef);
        Assert.Equal($"released-{user.Id:N}", user.UserName);
        // #12132 — a stale UserManager update of the live row must fail rather than write over the tombstone.
        Assert.NotEqual(stamp, user.ConcurrencyStamp);
        await store.Received(1).DeleteExternalLoginsAsync(user.Id, Arg.Any<CancellationToken>());
        await store.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // FlowOS#11048 layer 3 — an archived stand account is erased like a deleted one, and its tombstone name carries the generation the weekly purge reads.
    [Fact]
    public void EraseForStandArchive_ErasesLikeADeletedAccount_AndNamesTheGenerationInTheTombstone()
    {
        var user = Person();

        user.EraseForStandArchive(At, "20261120190000");

        Assert.True(user.IsDeleted);
        Assert.Null(user.Email);
        Assert.Null(user.PhoneNumber);
        Assert.Null(user.PasswordHash);
        Assert.Equal($"old-20261120190000-{user.Id:N}", user.UserName);
        Assert.Equal(user.UserName!.ToUpperInvariant(), user.NormalizedUserName);
    }

    [Fact]
    public void AnAccountAPersonDeleted_KeepsItsReleasedTombstone_NotAGenerationOne()
    {
        var user = Person();

        user.EraseForDeletion(At);

        Assert.Equal($"released-{user.Id:N}", user.UserName);
    }

    [Fact]
    public async Task Erase_OfATombstone_DoesNothing_SoARedeliveryIsHarmless()
    {
        var user = Person();
        user.EraseForDeletion(At);
        var store = Substitute.For<IAccountMergeStore>();
        store.FindAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        await new EraseDeletedAccountHandler(store, Substitute.For<IKnownDeviceRepository>(), Substitute.For<IDeviceSessionRepository>(), new FixedClock())
            .HandleAsync(new EraseDeletedAccountCommand(PlatformActorId.From(user.Id)), CancellationToken.None);

        await store.DidNotReceive().DeleteExternalLoginsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await store.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Erase_OfAnAccountThatIsGone_DoesNothing()
    {
        var store = Substitute.For<IAccountMergeStore>();

        await new EraseDeletedAccountHandler(store, Substitute.For<IKnownDeviceRepository>(), Substitute.For<IDeviceSessionRepository>(), new FixedClock())
            .HandleAsync(new EraseDeletedAccountCommand(PlatformActorId.New()), CancellationToken.None);

        await store.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Erase_DeletesTheDevicesAndTheShellSessionsOfThePerson_EvenWhenTheAccountIsAlreadyATombstone()
    {
        var user = Person();
        user.EraseForDeletion(At);
        var store = Substitute.For<IAccountMergeStore>();
        store.FindAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var devices = Substitute.For<IKnownDeviceRepository>();
        var sessions = Substitute.For<IDeviceSessionRepository>();
        var actor = PlatformActorId.From(user.Id);

        await new EraseDeletedAccountHandler(store, devices, sessions, new FixedClock())
            .HandleAsync(new EraseDeletedAccountCommand(actor), CancellationToken.None);

        await devices.Received(1).DeleteAllForActorAsync(actor, Arg.Any<CancellationToken>());
        await sessions.Received(1).DeleteAllForActorAsync(actor, Arg.Any<CancellationToken>());
        await store.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}

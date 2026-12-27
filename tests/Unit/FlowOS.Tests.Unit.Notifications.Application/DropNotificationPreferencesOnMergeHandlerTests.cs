// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #6095, DEC-137 §4/§6 — this module's step of the orchestrated account merge: notification preferences
// are the one record type that is neither moved nor conflict-checked — the retired account's rows across
// all four shapes (the tenant-scoped "actor:<guid>" NotificationPreference, and the three platform-scoped
// PlatformNotificationPreference/PlatformQuietHours/PlatformDigestPreference aggregates) are dropped
// outright and the survivor's own preferences are never read or touched.
public sealed class DropNotificationPreferencesOnMergeHandlerTests
{
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();

    [Fact]
    public async Task Handle_RetiredAccountHasNoPreferencesOfAnyShape_IsANoOp()
    {
        var (handler, repos) = CreateHandler();
        EmptyEverything(repos, RetiredAccountId);

        await handler.HandleAsync(
            new DropNotificationPreferencesOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        await repos.TenantScoped.DidNotReceiveWithAnyArgs().RemoveRangeAsync(default!, default);
        await repos.Platform.DidNotReceiveWithAnyArgs().RemoveRangeAsync(default!, default);
        await repos.QuietHours.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
        await repos.Digest.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
        await repos.TenantScoped.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Handle_RetiredAccountHasTenantScopedPreferences_DeletesThemAndSaves()
    {
        var (handler, repos) = CreateHandler();
        EmptyEverything(repos, RetiredAccountId);
        var retiredPreferences = new List<NotificationPreference>
        {
            Preference(TenantId.New(), RetiredAccountId),
            Preference(TenantId.New(), RetiredAccountId),
        };
        repos.TenantScoped.GetByRecipientAcrossTenantsAsync($"actor:{RetiredAccountId}", Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationPreference>)retiredPreferences);

        await handler.HandleAsync(
            new DropNotificationPreferencesOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        await repos.TenantScoped.Received(1).RemoveRangeAsync(retiredPreferences, Arg.Any<CancellationToken>());
        await repos.TenantScoped.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // DEC-137 §4's scope table is headed "in the retired account's tenant-neutral platform scope" — the
    // three platform-scoped aggregates are exactly what that heading names, independent of whether the
    // tenant-scoped table has anything to drop.
    [Fact]
    public async Task Handle_RetiredAccountHasOnlyPlatformScopedRows_DropsAllThreeAndSaves()
    {
        var (handler, repos) = CreateHandler();
        EmptyEverything(repos, RetiredAccountId);

        var retiredActorId = PlatformActorId.From(RetiredAccountId);
        var platformPreferences = new List<PlatformNotificationPreference>
        {
            PlatformNotificationPreference.Create(retiredActorId, "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false),
        };
        repos.Platform.GetByActorAsync(retiredActorId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PlatformNotificationPreference>)platformPreferences);

        var quietHours = PlatformQuietHours.Create(retiredActorId, isEnabled: true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");
        repos.QuietHours.FindAsync(retiredActorId, Arg.Any<CancellationToken>()).Returns(quietHours);

        var digest = PlatformDigestPreference.Create(retiredActorId, DigestCadence.Daily);
        repos.Digest.FindAsync(retiredActorId, Arg.Any<CancellationToken>()).Returns(digest);

        var countdown = PlatformCountdownPreference.Create(retiredActorId, CountdownThreshold.Off);
        repos.Countdown.FindAsync(retiredActorId, Arg.Any<CancellationToken>()).Returns(countdown);

        await handler.HandleAsync(
            new DropNotificationPreferencesOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        await repos.Platform.Received(1).RemoveRangeAsync(platformPreferences, Arg.Any<CancellationToken>());
        await repos.QuietHours.Received(1).RemoveAsync(quietHours, Arg.Any<CancellationToken>());
        await repos.Digest.Received(1).RemoveAsync(digest, Arg.Any<CancellationToken>());
        await repos.Countdown.Received(1).RemoveAsync(countdown, Arg.Any<CancellationToken>());
        await repos.TenantScoped.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The survivor's own rows are addressed by a different actor/recipient id and this handler never
    // queries for them — a drop, not a move, so nothing survivor-side is ever at risk.
    [Fact]
    public async Task Handle_NeverQueriesTheSurvivorsOwnRows()
    {
        var (handler, repos) = CreateHandler();
        EmptyEverything(repos, RetiredAccountId);

        await handler.HandleAsync(
            new DropNotificationPreferencesOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        await repos.TenantScoped.DidNotReceive().GetByRecipientAcrossTenantsAsync(
            $"actor:{SurvivorAccountId}", Arg.Any<CancellationToken>());
        await repos.Platform.DidNotReceive().GetByActorAsync(
            PlatformActorId.From(SurvivorAccountId), Arg.Any<CancellationToken>());
        await repos.QuietHours.DidNotReceive().FindAsync(
            PlatformActorId.From(SurvivorAccountId), Arg.Any<CancellationToken>());
        await repos.Digest.DidNotReceive().FindAsync(
            PlatformActorId.From(SurvivorAccountId), Arg.Any<CancellationToken>());
    }

    // DEC-137 §6: safe to run twice, independently for each of the four shapes. The first call deletes
    // what exists; a redelivery of the same PlatformAccountsMerged finds nothing left on the retired side
    // and no-ops, for the tenant-scoped table and for every platform-scoped aggregate alike.
    [Fact]
    public async Task Handle_CalledTwice_SecondCallIsANoOpAcrossAllFourShapes()
    {
        var (handler, repos) = CreateHandler();
        var retiredActorId = PlatformActorId.From(RetiredAccountId);

        repos.TenantScoped.GetByRecipientAcrossTenantsAsync($"actor:{RetiredAccountId}", Arg.Any<CancellationToken>())
            .Returns(
                (IReadOnlyList<NotificationPreference>)[Preference(TenantId.New(), RetiredAccountId)],
                (IReadOnlyList<NotificationPreference>)[]);
        repos.Platform.GetByActorAsync(retiredActorId, Arg.Any<CancellationToken>())
            .Returns(
                (IReadOnlyList<PlatformNotificationPreference>)
                    [PlatformNotificationPreference.Create(retiredActorId, "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false)],
                (IReadOnlyList<PlatformNotificationPreference>)[]);
        repos.QuietHours.FindAsync(retiredActorId, Arg.Any<CancellationToken>())
            .Returns(
                PlatformQuietHours.Create(retiredActorId, isEnabled: true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC"),
                (PlatformQuietHours?)null);
        repos.Digest.FindAsync(retiredActorId, Arg.Any<CancellationToken>())
            .Returns(
                PlatformDigestPreference.Create(retiredActorId, DigestCadence.Daily),
                (PlatformDigestPreference?)null);

        var command = new DropNotificationPreferencesOnMergeCommand(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        await repos.TenantScoped.Received(1).RemoveRangeAsync(Arg.Any<IReadOnlyList<NotificationPreference>>(), Arg.Any<CancellationToken>());
        await repos.Platform.Received(1).RemoveRangeAsync(Arg.Any<IReadOnlyList<PlatformNotificationPreference>>(), Arg.Any<CancellationToken>());
        await repos.QuietHours.Received(1).RemoveAsync(Arg.Any<PlatformQuietHours>(), Arg.Any<CancellationToken>());
        await repos.Digest.Received(1).RemoveAsync(Arg.Any<PlatformDigestPreference>(), Arg.Any<CancellationToken>());
        // The second call finds nothing left in any of the four shapes, so it never saves at all —
        // not "saves again for nothing": a genuine no-op, matching DEC-137 §6.
        await repos.TenantScoped.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static void EmptyEverything(Repos repos, Guid retiredAccountId)
    {
        var retiredActorId = PlatformActorId.From(retiredAccountId);
        repos.TenantScoped.GetByRecipientAcrossTenantsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationPreference>)[]);
        repos.Platform.GetByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PlatformNotificationPreference>)[]);
        repos.QuietHours.FindAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns((PlatformQuietHours?)null);
        repos.Digest.FindAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns((PlatformDigestPreference?)null);
        repos.HiddenBanners.GetByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PlatformHiddenBanner>)[]);
    }

    private static (DropNotificationPreferencesOnMergeHandler Handler, Repos Repos) CreateHandler()
    {
        var repos = new Repos(
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<IHiddenBannerRepository>(),
            Substitute.For<ICountdownPreferenceRepository>());
        var handler = new DropNotificationPreferencesOnMergeHandler(
            repos.TenantScoped, repos.Platform, repos.QuietHours, repos.Digest, repos.HiddenBanners, repos.Countdown);
        return (handler, repos);
    }

    private static NotificationPreference Preference(TenantId tenantId, Guid actorId) =>
        NotificationPreference.Create(tenantId, $"actor:{actorId}", "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false);

    private sealed record Repos(
        INotificationPreferenceRepository TenantScoped,
        IPlatformNotificationPreferenceRepository Platform,
        IQuietHoursRepository QuietHours,
        IDigestPreferenceRepository Digest,
        IHiddenBannerRepository HiddenBanners,
        ICountdownPreferenceRepository Countdown);
}

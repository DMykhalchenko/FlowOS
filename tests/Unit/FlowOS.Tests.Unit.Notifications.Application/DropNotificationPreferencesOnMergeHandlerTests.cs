// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #6095, DEC-137 §4/§6 — this module's step of the orchestrated account merge: notification preferences
// are the one record type that is neither moved nor conflict-checked — the retired account's "actor:<guid>"
// rows are dropped outright and the survivor's own preferences are never read or touched.
public sealed class DropNotificationPreferencesOnMergeHandlerTests
{
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();

    [Fact]
    public async Task Handle_RetiredAccountHasNoPreferences_IsANoOp()
    {
        var repository = Substitute.For<INotificationPreferenceRepository>();
        repository.GetByRecipientAcrossTenantsAsync($"actor:{RetiredAccountId}", Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationPreference>)[]);
        var handler = new DropNotificationPreferencesOnMergeHandler(repository);

        await handler.HandleAsync(
            new DropNotificationPreferencesOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        await repository.DidNotReceiveWithAnyArgs().RemoveRangeAsync(default!, default);
        await repository.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Handle_RetiredAccountHasPreferences_DeletesThemAndSaves()
    {
        var repository = Substitute.For<INotificationPreferenceRepository>();
        var retiredPreferences = new List<NotificationPreference>
        {
            Preference(TenantId.New(), RetiredAccountId),
            Preference(TenantId.New(), RetiredAccountId),
        };
        repository.GetByRecipientAcrossTenantsAsync($"actor:{RetiredAccountId}", Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationPreference>)retiredPreferences);
        var handler = new DropNotificationPreferencesOnMergeHandler(repository);

        await handler.HandleAsync(
            new DropNotificationPreferencesOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        await repository.Received(1).RemoveRangeAsync(retiredPreferences, Arg.Any<CancellationToken>());
        await repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The survivor's own rows are addressed by a different recipient id ("actor:<survivor>") and this
    // handler never queries for it — a drop, not a move, so nothing survivor-side is ever at risk.
    [Fact]
    public async Task Handle_NeverQueriesTheSurvivorsOwnRecipientId()
    {
        var repository = Substitute.For<INotificationPreferenceRepository>();
        repository.GetByRecipientAcrossTenantsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationPreference>)[]);
        var handler = new DropNotificationPreferencesOnMergeHandler(repository);

        await handler.HandleAsync(
            new DropNotificationPreferencesOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        await repository.DidNotReceive().GetByRecipientAcrossTenantsAsync(
            $"actor:{SurvivorAccountId}", Arg.Any<CancellationToken>());
    }

    // DEC-137 §6: safe to run twice. The first call deletes what exists; a redelivery of the same
    // PlatformAccountsMerged finds nothing left on the retired side and no-ops.
    [Fact]
    public async Task Handle_CalledTwice_SecondCallIsANoOp()
    {
        var repository = Substitute.For<INotificationPreferenceRepository>();
        repository.GetByRecipientAcrossTenantsAsync($"actor:{RetiredAccountId}", Arg.Any<CancellationToken>())
            .Returns(
                (IReadOnlyList<NotificationPreference>)[Preference(TenantId.New(), RetiredAccountId)],
                (IReadOnlyList<NotificationPreference>)[]);
        var handler = new DropNotificationPreferencesOnMergeHandler(repository);
        var command = new DropNotificationPreferencesOnMergeCommand(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        await repository.Received(1).RemoveRangeAsync(Arg.Any<IReadOnlyList<NotificationPreference>>(), Arg.Any<CancellationToken>());
        await repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static NotificationPreference Preference(TenantId tenantId, Guid actorId) =>
        NotificationPreference.Create(tenantId, $"actor:{actorId}", "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application.AirAlarm;

public sealed class SpaceAlarmSourceHandlerTests
{
    private static readonly TenantId Space = new(Guid.NewGuid());
    private static readonly TenantId Other = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeRepository _repo = new();

    private SetSpaceAlarmSourceHandler Set => new(_repo, new FixedClock());

    private GetSpaceAlarmSourceHandler Get => new(_repo);

    [Fact]
    public async Task ASpaceThatNeverChose_IsOnTheMap()
    {
        Assert.Equal(SpaceAlarmSourceMode.Map, await Get.HandleAsync(new GetSpaceAlarmSourceQuery(Space), default));
    }

    [Fact]
    public async Task ChoosingTheHand_IsStored_AndRaisesOneEvent()
    {
        await Set.HandleAsync(new SetSpaceAlarmSourceCommand(Space, SpaceAlarmSourceMode.Manual, "owner"), default);

        Assert.Equal(SpaceAlarmSourceMode.Manual, await Get.HandleAsync(new GetSpaceAlarmSourceQuery(Space), default));
        var raised = Assert.IsType<SpaceAlarmSourceChanged>(Assert.Single(_repo.Saved!.DomainEvents));
        Assert.Equal((Space, SpaceAlarmSourceMode.Manual, "owner", Now), (raised.TenantId, raised.Mode, raised.Actor, raised.OccurredAt));
    }

    [Fact]
    public async Task ChoosingTheMapFirst_WritesNothing_ItIsWhatTheSpaceAlreadyIs()
    {
        await Set.HandleAsync(new SetSpaceAlarmSourceCommand(Space, SpaceAlarmSourceMode.Map, "owner"), default);

        Assert.Null(_repo.Saved);
        Assert.Equal(0, _repo.SaveCalls);
    }

    [Fact]
    public async Task GoingBackToTheMap_IsStored_AndTheSameChoiceTwiceRaisesNothingMore()
    {
        await Set.HandleAsync(new SetSpaceAlarmSourceCommand(Space, SpaceAlarmSourceMode.Manual, "owner"), default);
        _repo.Saved!.ClearDomainEvents();

        await Set.HandleAsync(new SetSpaceAlarmSourceCommand(Space, SpaceAlarmSourceMode.Manual, "owner"), default);
        Assert.Empty(_repo.Saved.DomainEvents);

        await Set.HandleAsync(new SetSpaceAlarmSourceCommand(Space, SpaceAlarmSourceMode.Map, "owner"), default);
        Assert.Equal(SpaceAlarmSourceMode.Map, await Get.HandleAsync(new GetSpaceAlarmSourceQuery(Space), default));
        Assert.Single(_repo.Saved.DomainEvents);
    }

    [Fact]
    public async Task OneSpacesChoice_IsNeverReadByAnother()
    {
        await Set.HandleAsync(new SetSpaceAlarmSourceCommand(Space, SpaceAlarmSourceMode.Manual, "owner"), default);

        Assert.Equal(SpaceAlarmSourceMode.Map, await Get.HandleAsync(new GetSpaceAlarmSourceQuery(Other), default));
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeRepository : ISpaceAlarmSourceRepository
    {
        public SpaceAlarmSource? Saved { get; private set; }

        public int SaveCalls { get; private set; }

        public Task<SpaceAlarmSource?> FindAsync(TenantId tenantId, CancellationToken cancellationToken) =>
            Task.FromResult(Saved is not null && Saved.TenantId == tenantId ? Saved : null);

        public Task<IReadOnlySet<TenantId>> ListManualAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<TenantId>>(Saved is { Mode: SpaceAlarmSourceMode.Manual } ? new HashSet<TenantId> { Saved.TenantId } : new HashSet<TenantId>());

        public Task AddAsync(SpaceAlarmSource source, CancellationToken cancellationToken)
        {
            Saved = source;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCalls++;
            return Task.CompletedTask;
        }
    }
}

using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// DEC-251 (D21-I1, #7430) — the result of an import is N drafts and nothing is created in the schedule directly.
public sealed class ConfirmScheduleImportAsDraftsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 17, 0, 0, TimeSpan.Zero);

    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeHallRepository _halls = new();

    private ConfirmScheduleImportAsDraftsHandler Handler() => new(new CreateScheduleSlotDraftHandler(_slots, _halls));

    private static ScheduleImportDraftRow Row(int number, string title = "Morning Flow", HallId? hall = null)
        => new(number, new CreateScheduleSlotDraftCommand(Tenant, title, StartUtc: Start, EndUtc: Start.AddHours(1), Capacity: 10, Discipline: "Hatha", HallId: hall));

    [Fact]
    public async Task EveryReadyRow_BecomesADraft_NotAClassInTheSchedule()
    {
        var results = await Handler().HandleAsync(new ConfirmScheduleImportAsDraftsCommand(Tenant, [Row(1, "A"), Row(2, "B"), Row(3, "C")]), CancellationToken.None);

        Assert.All(results, r => Assert.NotNull(r.DraftId));
        foreach (var result in results)
        {
            var slot = (await _slots.FindByIdAsync(result.DraftId!.Value, CancellationToken.None))!;
            Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
            Assert.True(slot.CreationPending);
            Assert.DoesNotContain(slot.DomainEvents, e => e.GetType().Name == "ScheduleCreated");
        }
    }

    [Fact]
    public async Task EachResult_NamesItsRow_InOrder()
    {
        var results = await Handler().HandleAsync(new ConfirmScheduleImportAsDraftsCommand(Tenant, [Row(4), Row(7)]), CancellationToken.None);

        Assert.Equal([4, 7], results.Select(r => r.RowNumber));
    }

    [Fact]
    public async Task ARowThatIsRefused_IsReportedAgainstItsRow_AndTheSiblingsAreStillCreated()
    {
        var unknownHall = new HallId(Guid.NewGuid());

        var results = await Handler().HandleAsync(
            new ConfirmScheduleImportAsDraftsCommand(Tenant, [Row(1, "A"), Row(2, "B", unknownHall), Row(3, "C")]), CancellationToken.None);

        Assert.NotNull(results[0].DraftId);
        Assert.Null(results[1].DraftId);
        Assert.Equal("schedule.hall_not_found", results[1].Error);
        Assert.NotNull(results[2].DraftId);
    }

    [Fact]
    public async Task ARowOfAnotherTenant_RefusesTheWholeBatch_AndCreatesNothing()
    {
        var foreign = new ScheduleImportDraftRow(2, Row(2).Command with { TenantId = TenantId.New() });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(new ConfirmScheduleImportAsDraftsCommand(Tenant, [Row(1), foreign]), CancellationToken.None));

        Assert.Equal("schedule.import_batch.row_tenant_mismatch", ex.Message);
        Assert.Empty(await _slots.GetByTenantAsync(Tenant, 0, 50, CancellationToken.None));
    }

    [Fact]
    public async Task AnEmptyBatch_CreatesNothing()
    {
        var results = await Handler().HandleAsync(new ConfirmScheduleImportAsDraftsCommand(Tenant, []), CancellationToken.None);

        Assert.Empty(results);
    }

    [Fact]
    public async Task AStorageFailureOnOneRow_ReportsTheKeyOfTheRowNotCreated_AndGoesOn()
    {
        var adds = 0;
        var repository = Substitute.For<IScheduleSlotRepository>();
        repository.AddAsync(default!, default).ReturnsForAnyArgs(_ => ++adds == 2 ? throw new IOException("storage") : Task.CompletedTask);
        var failing = new ConfirmScheduleImportAsDraftsHandler(new CreateScheduleSlotDraftHandler(repository, _halls));

        var results = await failing.HandleAsync(new ConfirmScheduleImportAsDraftsCommand(Tenant, [Row(1), Row(2), Row(3)]), CancellationToken.None);

        Assert.NotNull(results[0].DraftId);
        Assert.Equal(DomainErrorCodes.Schedule.ImportRowNotCreated, results[1].Error);
        Assert.NotNull(results[2].DraftId);
    }
}

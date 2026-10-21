using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// D21-O3 — the teacher's draft of a request to a foreign studio against a REAL database: that a slot with no tenant whose organiser is another studio
// round-trips, that no studio-scoped read finds it, that the online quota does not count it, and that sending it leaves exactly one pending request and no draft.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class SlotHostingRequestDraftPersistenceTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public SlotHostingRequestDraftPersistenceTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ADraftOfARequest_IsTheAuthorsAlone_UntilItIsSent_ThenItIsThePendingRequestAndNoDraft()
    {
        var studio = new TenantId(Guid.NewGuid());
        var teacher = new PlatformActorId(Guid.NewGuid());
        var start = DateTimeOffset.UtcNow.AddDays(3);
        ScheduleSlotId id;

        await using (var db = Scheduling())
        {
            id = await new CreateScheduleSlotDraftHandler(new ScheduleSlotRepository(db), new HallRepository(db)).HandleAsync(
                new CreateScheduleSlotDraftCommand(
                    null, "Гостьове заняття", teacher, start, start.AddHours(1), 10, "Hatha",
                    Format: FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online, MeetingLink: "https://meet.example.com/room",
                    Organizer: SlotOrganizer.HostStudio(studio)),
                CancellationToken.None);
        }

        await using (var db = Scheduling())
        {
            var slots = new ScheduleSlotRepository(db);
            var draft = (await slots.FindByIdAsync(id, CancellationToken.None))!;
            Assert.True(draft.IsHostingRequestDraft);
            Assert.Null(draft.TenantId);
            Assert.Equal(SlotOwner.Practitioner(teacher), draft.Owner);

            // The asked studio reads by its tenant and finds nothing; neither does the studio's request list.
            Assert.Null(await slots.FindAsync(id, studio, CancellationToken.None));
            Assert.Empty(await slots.GetByTenantAsync(studio, 0, 50, CancellationToken.None));
            Assert.Empty(await new SlotHostingRequestRepository(db).ListForStudioAsync(studio, CancellationToken.None));

            // An online draft of a request is not yet one of the teacher's own online classes.
            Assert.Equal(0, await slots.CountOnlineByOwnerAsync(
                SlotOwner.Practitioner(teacher), start.AddDays(-1), start.AddDays(1), CancellationToken.None));
        }

        await using (var db = Scheduling())
        {
            var request = await new SendSlotHostingRequestFromDraftHandler(
                new ScheduleSlotRepository(db), new SlotHostingRequestRepository(db), TimeProvider.System)
                .HandleAsync(new SendSlotHostingRequestFromDraftCommand(id, teacher), CancellationToken.None);
            Assert.Equal(SlotHostingStatus.Pending, request.Status);
        }

        await using (var db = Scheduling())
        {
            Assert.Null(await new ScheduleSlotRepository(db).FindByIdAsync(id, CancellationToken.None));
            var asked = await new SlotHostingRequestRepository(db).ListForStudioAsync(studio, CancellationToken.None);
            Assert.Equal(teacher, Assert.Single(asked).RequesterActorId);
        }
    }
}

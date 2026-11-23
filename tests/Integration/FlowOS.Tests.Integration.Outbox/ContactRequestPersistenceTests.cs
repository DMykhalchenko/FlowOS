using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// DEC-422 (#11042) — ContactRequest against real PostgreSQL, where the partial unique index, the string-mapped enums, the xmin row version and the emptiness probe actually live.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ContactRequestPersistenceTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Moment = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public ContactRequestPersistenceTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static ContactRequest Fresh(ContactAskerRef asker, PlatformActorId student, PlatformActorId? by = null, string? reason = "причина")
        => ContactRequest.Ask(asker, by ?? PlatformActorId.New(), student, reason, Moment);

    private async Task<ContactRequest> SeedAsync(ContactRequest row)
    {
        await using var db = Relationships();
        var repository = new EfContactRequestRepository(db);
        await repository.AddAsync(row, default);
        await repository.SaveChangesAsync(default);
        return row;
    }

    private async Task<int> EventsAsync<TEvent>(ContactRequestId id)
    {
        await using var log = Log();
        var type = typeof(TEvent).FullName!;
        var idText = id.Value.ToString();
        return await log.Messages.CountAsync(m => m.EventType == type && m.Payload.Contains(idText));
    }

    [Fact]
    public async Task Request_RoundTrips_WithStatusAndAskerKindStoredAsStrings()
    {
        var asker = ContactAskerRef.Teacher(Guid.NewGuid());
        var row = await SeedAsync(Fresh(asker, PlatformActorId.New()));

        await using var db = Relationships();
        var stored = await db.ContactRequests.SingleAsync(r => r.Id == row.Id);
        Assert.Equal(asker, stored.Asker);
        Assert.Equal(ContactRequestStatus.Open, stored.Status);
        Assert.Equal("причина", stored.Reason);
        var raw = await db.Database
            .SqlQuery<string>($"SELECT asker_kind || '/' || status AS \"Value\" FROM relationships.contact_requests WHERE id = {row.Id.Value}")
            .SingleAsync();
        Assert.Equal("Teacher/Open", raw);
    }

    [Fact]
    public async Task TheAskedEvent_ReachesTheOutbox_InTheSameCommit()
    {
        var row = await SeedAsync(Fresh(ContactAskerRef.Space(Guid.NewGuid()), PlatformActorId.New()));

        Assert.Equal(1, await EventsAsync<ContactAsked>(row.Id));
    }

    // The race the handler's check cannot see: both writers passed it. The INDEX must refuse the second and answer with the same code as the check, not with a raw DbUpdateException.
    [Fact]
    public async Task SecondOpenRequestOfThePair_IsRefusedByTheIndex_WhenTheCheckIsBypassed()
    {
        var asker = ContactAskerRef.Space(Guid.NewGuid());
        var student = PlatformActorId.New();
        await SeedAsync(Fresh(asker, student));

        await using var second = Relationships();
        var racing = new EfContactRequestRepository(second);
        await racing.AddAsync(Fresh(asker, student), default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => racing.SaveChangesAsync(default));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskAlreadyOpen, ex.Message);
        Assert.IsType<DbUpdateException>(ex.InnerException);
    }

    // The index is partial and keyed on the kind too: an answered row frees the pair (the waiting time is the handler's rule), and a space and a teacher that merely share a Guid are different askers.
    [Fact]
    public async Task AnAnsweredRow_DoesNotBlockThePair_AndASpaceAndATeacherOfTheSameGuidAreDifferentPairs()
    {
        var id = Guid.NewGuid();
        var student = PlatformActorId.New();
        var asker = ContactAskerRef.Space(id);
        var declined = await SeedAsync(Fresh(asker, student));
        await using (var db = Relationships())
        {
            var repository = new EfContactRequestRepository(db);
            (await repository.FindAsync(declined.Id, default))!.Decline(Moment.AddHours(1));
            await repository.SaveChangesAsync(default);
        }

        await SeedAsync(Fresh(asker, student));
        await SeedAsync(Fresh(ContactAskerRef.Teacher(id), student));

        await using var read = Relationships();
        Assert.Equal(3, await read.ContactRequests.CountAsync(r => r.StudentId == student));
    }

    // Two answers racing to close the same Open row: the first commits, the second hits xmin and reads as «already answered», and its event never reaches the outbox.
    [Fact]
    public async Task TwoAnswersRacing_ForTheSameRequest_CommitOnce_AndTheLoserWritesNoEvent()
    {
        var row = await SeedAsync(Fresh(ContactAskerRef.Space(Guid.NewGuid()), PlatformActorId.New()));

        await using var first = Relationships();
        await using var second = Relationships();
        var repoA = new EfContactRequestRepository(first);
        var repoB = new EfContactRequestRepository(second);
        var inA = (await repoA.FindAsync(row.Id, default))!;
        var inB = (await repoB.FindAsync(row.Id, default))!;

        inA.Open(phone: true, email: false, Moment.AddHours(1));
        await repoA.SaveChangesAsync(default);

        inB.Decline(Moment.AddHours(2));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => repoB.SaveChangesAsync(default));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskNotOpen, ex.Message);
        Assert.Equal(1, await EventsAsync<ContactAskOpened>(row.Id));
        Assert.Equal(0, await EventsAsync<ContactAskDeclined>(row.Id));
        await using var read = Relationships();
        Assert.Equal(ContactRequestStatus.Opened, (await read.ContactRequests.AsNoTracking().SingleAsync(r => r.Id == row.Id)).Status);
    }

    // Every read is scoped to the pair, so another asker's rows — and another person's — are never seen. There is no tenant filter on a platform-owned row: this is the isolation there is (DEC-422 item 4).
    // DEC-422 item 10 (D52-X7a): the expiry on real PostgreSQL — the status stored by name, only OPEN rows past the lifetime found, the event in the outbox, and the pair free to ask again through the partial index.
    [Fact]
    public async Task AnExpiredAsk_IsStoredByName_FoundOnlyWhenOpenAndDue_RaisesItsEvent_AndFreesThePair()
    {
        var asker = ContactAskerRef.Space(Guid.NewGuid());
        var student = PlatformActorId.New();
        var old = await SeedAsync(Fresh(asker, student));
        var young = await SeedAsync(ContactRequest.Ask(ContactAskerRef.Space(Guid.NewGuid()), PlatformActorId.New(), student, null, Moment.AddDays(10)));
        var now = Moment + ContactRequest.ExpiresAfter;

        await using (var db = Relationships())
        {
            var due = await new EfContactRequestRepository(db).GetOpenDueAsync(now, 100, default);
            Assert.DoesNotContain(due, r => r.Id == young.Id);
            var row = Assert.Single(due, r => r.Id == old.Id);
            row.Expire(now);
            Assert.True(await new EfContactRequestRepository(db).TrySaveConcurrentlyAsync(row, default));
        }

        await using (var db = Relationships())
        {
            var raw = await db.Database.SqlQuery<string>($"SELECT status AS \"Value\" FROM relationships.contact_requests WHERE id = {old.Id.Value}").SingleAsync();
            Assert.Equal("Expired", raw);
            Assert.DoesNotContain(await new EfContactRequestRepository(db).GetOpenDueAsync(now, 100, default), r => r.Id == old.Id);
        }

        Assert.Equal(1, await EventsAsync<ContactAskExpired>(old.Id));
        await SeedAsync(Fresh(asker, student));
    }

    [Fact]
    public async Task TheSweep_LosesTheRace_ToTheStudentsAnswer_AndLeavesTheRowAnswered()
    {
        var student = PlatformActorId.New();
        var row = await SeedAsync(Fresh(ContactAskerRef.Space(Guid.NewGuid()), student));
        var now = Moment + ContactRequest.ExpiresAfter;

        await using var sweep = Relationships();
        var sweepRepo = new EfContactRequestRepository(sweep);
        var held = (await sweepRepo.GetOpenDueAsync(now, 100, default)).Single(r => r.Id == row.Id);

        await using (var answer = Relationships())
        {
            var answered = await new EfContactRequestRepository(answer).FindAsync(row.Id, default);
            answered!.Decline(Moment.AddDays(5));
            await new EfContactRequestRepository(answer).SaveChangesAsync(default);
        }

        held.Expire(now);
        Assert.False(await sweepRepo.TrySaveConcurrentlyAsync(held, default));

        await using var check = Relationships();
        Assert.Equal(ContactRequestStatus.Declined, (await check.ContactRequests.SingleAsync(r => r.Id == row.Id)).Status);
        Assert.Equal(0, await EventsAsync<ContactAskExpired>(row.Id));
    }

    [Fact]
    public async Task Queries_AreScopedToThePair_AndTheLastDeclinedIsTheLatestOne()
    {
        var asker = ContactAskerRef.Space(Guid.NewGuid());
        var student = PlatformActorId.New();
        var older = await SeedAsync(Fresh(asker, student));
        await using (var db = Relationships())
        {
            var repository = new EfContactRequestRepository(db);
            (await repository.FindAsync(older.Id, default))!.Decline(Moment.AddHours(1));
            await repository.SaveChangesAsync(default);
        }

        var newer = await SeedAsync(Fresh(asker, student));
        await using (var db = Relationships())
        {
            var repository = new EfContactRequestRepository(db);
            (await repository.FindAsync(newer.Id, default))!.Decline(Moment.AddDays(2));
            await repository.SaveChangesAsync(default);
        }

        await using var read = Relationships();
        var reads = new EfContactRequestRepository(read);
        Assert.Equal(Moment.AddDays(2), await reads.GetLastDeclinedAtAsync(asker, student, default));
        Assert.Null(await reads.GetLastDeclinedAtAsync(ContactAskerRef.Space(Guid.NewGuid()), student, default));
        Assert.Null(await reads.GetLastDeclinedAtAsync(asker, PlatformActorId.New(), default));
        Assert.False(await reads.HasOpenAsync(asker, student, default));
        Assert.Equal(ContactRequestStatus.Declined, (await reads.GetLatestForPairAsync(asker, student, default))!.Status);
        Assert.Null(await reads.GetLatestForPairAsync(ContactAskerRef.Teacher(asker.Id), student, default));
    }

    [Fact]
    public async Task AnonymisingTheRequester_IsPersisted_ForgetsTheReason_AndKeepsTheRowAndItsAsker()
    {
        var requester = PlatformActorId.New();
        var asker = ContactAskerRef.Space(Guid.NewGuid());
        var row = await SeedAsync(Fresh(asker, PlatformActorId.New(), requester, "секрет"));

        await using (var db = Relationships())
        {
            var repository = new EfContactRequestRepository(db);
            var handler = new FlowOS.Modules.Relationships.Application.Commands.AnonymiseContactRequestsHandler(repository);
            Assert.Equal(1, await handler.HandleAsync(new FlowOS.Modules.Relationships.Application.Commands.AnonymiseContactRequestsCommand(requester), default));
        }

        await using var read = Relationships();
        var stored = await read.ContactRequests.AsNoTracking().SingleAsync(r => r.Id == row.Id);
        Assert.NotEqual(requester, stored.RequestedBy);
        Assert.Null(stored.Reason);
        Assert.Equal(asker, stored.Asker);
        Assert.Equal(0, await read.ContactRequests.CountAsync(r => r.RequestedBy == requester));
    }

    // A teacher who is erased leaves no id on the row as the asker either, and two erased teachers' rows to the same person do not collide on the open-request index (each gets its own id).
    [Fact]
    public async Task AnonymisingATeacherAsker_IsPersisted_WithAFreshAskerId_ForEveryRow()
    {
        var student = PlatformActorId.New();
        var teacherOne = PlatformActorId.New();
        var teacherTwo = PlatformActorId.New();
        var one = await SeedAsync(Fresh(ContactAskerRef.Teacher(teacherOne.Value), student, teacherOne));
        var two = await SeedAsync(Fresh(ContactAskerRef.Teacher(teacherTwo.Value), student, teacherTwo));

        foreach (var teacher in new[] { teacherOne, teacherTwo })
        {
            await using var db = Relationships();
            var handler = new FlowOS.Modules.Relationships.Application.Commands.AnonymiseContactRequestsHandler(new EfContactRequestRepository(db));
            Assert.Equal(1, await handler.HandleAsync(new FlowOS.Modules.Relationships.Application.Commands.AnonymiseContactRequestsCommand(teacher), default));
        }

        await using var read = Relationships();
        var rows = await read.ContactRequests.AsNoTracking().Where(r => r.Id == one.Id || r.Id == two.Id).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(ContactAskerKind.Teacher, r.AskerKind));
        Assert.DoesNotContain(rows, r => r.AskerId == teacherOne.Value || r.AskerId == teacherTwo.Value);
        Assert.Equal(2, rows.Select(r => r.AskerId).Distinct().Count());
    }

    [Fact]
    public async Task TheEmptinessProbe_ReadsNonZeroForThePersonAskedAndForWhoPressed_AndZeroForAnyoneElse()
    {
        var student = PlatformActorId.New();
        var requester = PlatformActorId.New();
        await SeedAsync(Fresh(ContactAskerRef.Space(Guid.NewGuid()), student, requester));

        await using var db = Relationships();
        var probe = new ContactRequestEmptinessProbe(db);
        Assert.Equal("Relationships.ContactRequest", probe.SourceName);
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(student, default));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(requester, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }
}

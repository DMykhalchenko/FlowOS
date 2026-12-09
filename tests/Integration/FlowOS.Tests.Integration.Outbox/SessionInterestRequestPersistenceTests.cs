using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #6232 — SessionInterestRequest against real PostgreSQL, where the partial unique index, the string-mapped
// status and the cross-module practitioner probe actually live. Placed with the other Relationships
// persistence tests (this fixture already migrates RelationshipsDbContext AND PractitionerDbContext); there is
// no separate tests/Integration/Relationships project.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class SessionInterestRequestPersistenceTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public SessionInterestRequestPersistenceTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private PractitionerDbContext Practitioner() => new(new DbContextOptionsBuilder<PractitionerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // A real window in the future; UtcNow carries sub-microsecond ticks, which the handler must truncate for its
    // dedup check to agree with the stored value.
    private static DateTimeOffset InDays(int days) => DateTimeOffset.UtcNow.AddDays(days);

    private async Task<PlatformActorId> APractitionerAsync()
    {
        var actor = PlatformActorId.New();
        await using var db = Practitioner();
        // The slug is derived from the display name and is unique across this fixture's shared database.
        db.PractitionerProfiles.Add(PractitionerProfile.Create(actor, $"Practitioner {actor.Value:N}"));
        await db.SaveChangesAsync();
        return actor;
    }

    private async Task<SessionInterestRequestId> RequestAsync(PlatformActorId student, PlatformActorId practitioner, DateTimeOffset startsAt)
    {
        await using var rel = Relationships();
        await using var prac = Practitioner();
        var handler = new RequestSessionInterestHandler(
            new EfSessionInterestRequestRepository(rel), new EfEdgeRepository(rel), new PractitionerExistenceProbe(prac), new OneDisciplineTaxonomy());
        return await handler.HandleAsync(new RequestSessionInterestCommand(student, practitioner, startsAt, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, null, null), default);
    }

    // D52-X29 (#11658) — the optional discipline round-trips, and a row written before it existed reads as none.
    // D52-X63v (2): a confirmed dateless request stays Open, keeps its stamp, leaves the teacher's inbox and stays in the student's list.
    [Fact]
    public async Task ADatelessRequestTheTeacherConfirmed_StaysOpen_LeavesTheInbox_AndStaysInTheStudentsList()
    {
        var student = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var stamp = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var request = SessionInterestRequest.Seek(student, teacher, new SeekWhen(SeekDays.Monday, PartsOfDay.Evening, null), SessionInterestRequest.DefaultFormat, null, null, stamp);
        request.Acknowledge(stamp.AddHours(1));
        await using (var write = Relationships())
        {
            write.SessionInterestRequests.Add(request);
            await write.SaveChangesAsync();
        }

        await using var read = Relationships();
        var repository = new EfSessionInterestRequestRepository(read);
        var stored = await read.SessionInterestRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id);

        Assert.Equal(RequestStatus.Open, stored.Status);
        Assert.Equal(stamp.AddHours(1), stored.AcknowledgedAtUtc);
        Assert.Empty(await repository.GetOpenForPractitionerAsync(teacher, CancellationToken.None));
        Assert.Contains(await repository.GetSeekOfStudentAsync(student, CancellationToken.None), r => r.Id == request.Id);
    }

    [Fact]
    public async Task Discipline_RoundTrips_AndARowWithoutOneReadsAsNone()
    {
        var practitioner = await APractitionerAsync();
        await using var rel = Relationships();
        await using var prac = Practitioner();
        var handler = new RequestSessionInterestHandler(
            new EfSessionInterestRequestRepository(rel), new EfEdgeRepository(rel), new PractitionerExistenceProbe(prac), new OneDisciplineTaxonomy());
        var id = await handler.HandleAsync(
            new RequestSessionInterestCommand(PlatformActorId.New(), practitioner, InDays(2), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionFormat.Group, null, null, "yin"), default);
        var without = await RequestAsync(PlatformActorId.New(), practitioner, InDays(2));

        await using var db = Relationships();
        Assert.Equal("Yin", (await db.SessionInterestRequests.SingleAsync(r => r.Id == id)).Discipline);
        Assert.Null((await db.SessionInterestRequests.SingleAsync(r => r.Id == without)).Discipline);
    }

    private sealed class OneDisciplineTaxonomy : FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "Metal";
            return string.Equals(disciplineName, "Yin", StringComparison.OrdinalIgnoreCase);
        }

        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetAll() => [new("Yin", "Metal")];
    }

    [Fact]
    public async Task Request_RoundTrips_WithTheStatusStoredAsAString()
    {
        var practitioner = await APractitionerAsync();
        var student = PlatformActorId.New();

        var id = await RequestAsync(student, practitioner, InDays(2));

        await using var db = Relationships();
        var stored = await db.SessionInterestRequests.SingleAsync(r => r.Id == id);
        Assert.Equal(RequestStatus.Open, stored.Status);
        var raw = await db.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM relationships.session_interest_requests WHERE id = {id.Value}")
            .SingleAsync();
        Assert.Equal("Open", raw);
    }

    // #6768 — the format is a string too, and a row that never stated one reads as the default.
    [Fact]
    public async Task Format_RoundTripsAsAString_AndARowWithoutOneReadsAsTheDefault()
    {
        var practitioner = await APractitionerAsync();
        await using var rel = Relationships();
        await using var prac = Practitioner();
        var handler = new RequestSessionInterestHandler(
            new EfSessionInterestRequestRepository(rel), new EfEdgeRepository(rel), new PractitionerExistenceProbe(prac), new OneDisciplineTaxonomy());
        var id = await handler.HandleAsync(
            new RequestSessionInterestCommand(PlatformActorId.New(), practitioner, InDays(2), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionFormat.Group, null, null), default);

        await using var db = Relationships();
        Assert.Equal(SessionFormat.Group, (await db.SessionInterestRequests.SingleAsync(r => r.Id == id)).Format);
        var raw = await db.Database
            .SqlQuery<string>($"SELECT format AS \"Value\" FROM relationships.session_interest_requests WHERE id = {id.Value}")
            .SingleAsync();
        Assert.Equal("Group", raw);

        var legacyId = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO relationships.session_interest_requests (id, student_actor_id, practitioner_actor_id, window_starts_at, status, requested_at) VALUES ({legacyId}, {Guid.NewGuid()}, {practitioner.Value}, {InDays(3)}, 'Open', {InDays(0)})");
        await using var fresh = Relationships();
        var legacy = await fresh.SessionInterestRequests.SingleAsync(r => r.Id == SessionInterestRequestId.From(legacyId));
        Assert.Equal(SessionInterestRequest.DefaultFormat, legacy.Format);
    }

    [Fact]
    public async Task DuplicateOpenRequest_IsRefusedByTheCheck()
    {
        var practitioner = await APractitionerAsync();
        var student = PlatformActorId.New();
        var window = InDays(2);
        await RequestAsync(student, practitioner, window);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(student, practitioner, window));

        Assert.Equal(DomainErrorCodes.Relationships.DuplicateInterestRequest, ex.Message);
    }

    // The race the check cannot see: both writers passed it. The second must be refused by the INDEX, and
    // answer with the same code as the check does, not with a raw DbUpdateException.
    [Fact]
    public async Task DuplicateOpenRequest_IsRefusedByTheIndex_WhenTheCheckIsBypassed()
    {
        var student = PlatformActorId.New();
        var practitioner = PlatformActorId.New();
        var window = new RequestedWindow(new DateTimeOffset(2030, 1, 15, 9, 0, 0, TimeSpan.Zero));
        var now = DateTimeOffset.UtcNow;

        await using (var first = Relationships())
        {
            var repo = new EfSessionInterestRequestRepository(first);
            await repo.AddAsync(SessionInterestRequest.Request(student, practitioner, window, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, null, null, now), default);
            await repo.SaveChangesAsync(default);
        }

        await using var second = Relationships();
        var racing = new EfSessionInterestRequestRepository(second);
        await racing.AddAsync(SessionInterestRequest.Request(student, practitioner, window, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, null, null, now), default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => racing.SaveChangesAsync(default));

        Assert.Equal(DomainErrorCodes.Relationships.DuplicateInterestRequest, ex.Message);
        Assert.IsType<DbUpdateException>(ex.InnerException);
    }

    // The index is partial: a resolved request does not stop the student asking for the same time again.
    [Fact]
    public async Task ResolvedRequest_DoesNotBlockTheSameWindowAgain()
    {
        var practitioner = await APractitionerAsync();
        var student = PlatformActorId.New();
        var window = InDays(2);
        var first = await RequestAsync(student, practitioner, window);
        await using (var db = Relationships())
            await new WithdrawSessionInterestHandler(new EfSessionInterestRequestRepository(db))
                .HandleAsync(new WithdrawSessionInterestCommand(student, first), default);

        await RequestAsync(student, practitioner, window);

        await using var read = Relationships();
        Assert.Equal(2, await read.SessionInterestRequests.CountAsync(r => r.StudentId == student));
    }

    [Fact]
    public async Task SpamCap_IsEnforced()
    {
        var practitioner = await APractitionerAsync();
        var student = PlatformActorId.New();
        for (var i = 1; i <= RequestSessionInterestHandler.MaxOpenRequestsPerPractitioner; i++)
            await RequestAsync(student, practitioner, InDays(i));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(student, practitioner, InDays(20)));

        Assert.Equal(DomainErrorCodes.Relationships.TooManyOpenRequests, ex.Message);
    }

    // Owner decision 2: the target must hold a PractitionerProfile — asked across the module boundary through
    // IPractitionerExistenceProbe, answered here by the real Practitioner module against its own table.
    [Fact]
    public async Task Request_ToAnActorWithNoPractitionerProfile_IsRefusedAsUnavailable()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RequestAsync(PlatformActorId.New(), PlatformActorId.New(), InDays(2)));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestUnavailable, ex.Message);
    }

    // A deleted profile is a soft delete: the row stays, and the probe must not count it.
    [Fact]
    public async Task Request_ToAPractitionerWhoseProfileIsDeleted_IsRefusedAsUnavailable()
    {
        var practitioner = PlatformActorId.New();
        await using (var db = Practitioner())
        {
            var profile = PractitionerProfile.Create(practitioner, $"Practitioner {practitioner.Value:N}");
            profile.Delete();
            db.PractitionerProfiles.Add(profile);
            await db.SaveChangesAsync();
        }

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RequestAsync(PlatformActorId.New(), practitioner, InDays(2)));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestUnavailable, ex.Message);
    }

    // Owner decision 1: a FollowBlock refuses the request with the SAME code as above, so it is not revealed.
    [Fact]
    public async Task Request_FromABlockedStudent_IsRefusedWithTheSameCode()
    {
        var practitioner = await APractitionerAsync();
        var student = PlatformActorId.New();
        await using (var db = Relationships())
        {
            db.FollowBlocks.Add(FollowBlock.Open(practitioner, student));
            await db.SaveChangesAsync();
        }

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(student, practitioner, InDays(2)));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestUnavailable, ex.Message);
        await using var read = Relationships();
        Assert.False(await read.SessionInterestRequests.AnyAsync(r => r.StudentId == student));
    }

    [Fact]
    public async Task ANonOwner_CannotAcknowledgeDeclineOrWithdraw()
    {
        var practitioner = await APractitionerAsync();
        var student = PlatformActorId.New();
        var stranger = PlatformActorId.New();
        var id = await RequestAsync(student, practitioner, InDays(2));

        await using (var db = Relationships())
        {
            var repo = new EfSessionInterestRequestRepository(db);
            var refusals = new[]
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => new AcknowledgeSessionInterestHandler(repo)
                    .HandleAsync(new AcknowledgeSessionInterestCommand(stranger, id), default)),
                await Assert.ThrowsAsync<InvalidOperationException>(() => new DeclineSessionInterestHandler(repo)
                    .HandleAsync(new DeclineSessionInterestCommand(student, id), default)),
                await Assert.ThrowsAsync<InvalidOperationException>(() => new WithdrawSessionInterestHandler(repo)
                    .HandleAsync(new WithdrawSessionInterestCommand(practitioner, id), default)),
            };
            Assert.All(refusals, ex => Assert.Equal(DomainErrorCodes.Relationships.InterestRequestNotFound, ex.Message));
        }

        await using var read = Relationships();
        Assert.Equal(RequestStatus.Open, (await read.SessionInterestRequests.SingleAsync(r => r.Id == id)).Status);
    }

    [Fact]
    public async Task TheAddressedPractitioner_CanAcknowledge_AndItPersists()
    {
        var practitioner = await APractitionerAsync();
        var student = PlatformActorId.New();
        var id = await RequestAsync(student, practitioner, InDays(2));

        await using (var db = Relationships())
            await new AcknowledgeSessionInterestHandler(new EfSessionInterestRequestRepository(db))
                .HandleAsync(new AcknowledgeSessionInterestCommand(practitioner, id), default);

        await using var read = Relationships();
        var stored = await read.SessionInterestRequests.SingleAsync(r => r.Id == id);
        Assert.Equal(RequestStatus.Acknowledged, stored.Status);
        Assert.NotNull(stored.ResolvedAtUtc);
    }

    // #6794 — the link is a nullable column: a row that never had one reads as null, a linked one round-trips,
    // and the second link is refused against the stored row, not just against a fresh instance.
    [Fact]
    public async Task LinkedSession_PersistsOnce_AndAnUnlinkedRowReadsAsNull()
    {
        var practitioner = await APractitionerAsync();
        var id = await RequestAsync(PlatformActorId.New(), practitioner, InDays(2));
        await using (var db = Relationships())
            await new AcknowledgeSessionInterestHandler(new EfSessionInterestRequestRepository(db))
                .HandleAsync(new AcknowledgeSessionInterestCommand(practitioner, id), default);
        await using (var before = Relationships())
            Assert.Null((await before.SessionInterestRequests.SingleAsync(r => r.Id == id)).LinkedSessionId);

        var session = Guid.NewGuid();
        await using (var db = Relationships())
            await new LinkSessionInterestToSessionHandler(new EfSessionInterestRequestRepository(db))
                .HandleAsync(new LinkSessionInterestToSessionCommand(practitioner, id, session), default);

        await using var read = Relationships();
        Assert.Equal(session, (await read.SessionInterestRequests.SingleAsync(r => r.Id == id)).LinkedSessionId);

        await using var again = Relationships();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new LinkSessionInterestToSessionHandler(new EfSessionInterestRequestRepository(again))
                .HandleAsync(new LinkSessionInterestToSessionCommand(practitioner, id, Guid.NewGuid()), default));
        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestAlreadyLinked, ex.Message);
    }

    // Actor isolation — the platform-scoped equivalent of tenant isolation: each query returns only the acting
    // actor's rows, even with other actors' requests in the same table.
    // «Мої запити» (#12147): the student's «Шукаю» requests only — not a dated one from the sheet, not a cancelled one, not another
    // student's — newest first, and a renewal persists its new end.
    [Fact]
    public async Task SeekList_HoldsOnlyTheStudentsOwnUndatedRequests_NewestFirst_AndARenewalPersists()
    {
        var student = PlatformActorId.New();
        var practitioner = await APractitionerAsync();
        var sent = InDays(0);
        var when = new SeekWhen(SeekDays.Monday, PartsOfDay.Evening, null);
        var older = SessionInterestRequest.Seek(student, null, when, SessionFormat.Group, null, null, sent.AddMinutes(-2));
        var newer = SessionInterestRequest.Seek(student, practitioner, when, SessionFormat.Individual, null, null, sent.AddMinutes(-1));
        var cancelled = SessionInterestRequest.Seek(student, null, when, SessionFormat.Online, null, null, sent);
        cancelled.Withdraw(sent);
        var someoneElses = SessionInterestRequest.Seek(PlatformActorId.New(), null, when, SessionFormat.Group, null, null, sent);
        await using (var rel = Relationships())
        {
            rel.SessionInterestRequests.AddRange(older, newer, cancelled, someoneElses);
            await rel.SaveChangesAsync();
        }

        var dated = await RequestAsync(student, practitioner, InDays(2));

        await using (var rel = Relationships())
        {
            var listed = await new EfSessionInterestRequestRepository(rel).GetSeekOfStudentAsync(student, default);
            Assert.Equal([newer.Id, older.Id], listed.Select(r => r.Id));
            Assert.DoesNotContain(dated, listed.Select(r => r.Id));
        }

        var renewedAt = sent.AddDays(10);
        await using (var rel = Relationships())
        {
            await new RenewSessionInterestHandler(new EfSessionInterestRequestRepository(rel), new PinnedClock(renewedAt))
                .HandleAsync(new RenewSessionInterestCommand(student, older.Id), default);
        }

        await using var read = Relationships();
        var expires = (await read.SessionInterestRequests.SingleAsync(r => r.Id == older.Id)).ExpiresAtUtc;
        Assert.InRange(expires, renewedAt + SessionInterestRequest.ExpiresAfter - TimeSpan.FromMilliseconds(1), renewedAt + SessionInterestRequest.ExpiresAfter);
    }

    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task Queries_ReturnOnlyTheActingActorsRows()
    {
        var practitioner = await APractitionerAsync();
        var otherPractitioner = await APractitionerAsync();
        var student = PlatformActorId.New();
        var otherStudent = PlatformActorId.New();

        var mineToHer = await RequestAsync(student, practitioner, InDays(3));
        var mineToOther = await RequestAsync(student, otherPractitioner, InDays(3));
        var theirsToHer = await RequestAsync(otherStudent, practitioner, InDays(1));
        await RequestAsync(otherStudent, otherPractitioner, InDays(1));

        await using var db = Relationships();
        var repo = new EfSessionInterestRequestRepository(db);

        var inbox = await new GetPractitionerOpenInterestRequestsHandler(repo)
            .HandleAsync(new GetPractitionerOpenInterestRequestsQuery(practitioner), default);
        Assert.Equal([theirsToHer.Value, mineToHer.Value], inbox.Select(r => r.Id));

        var own = await new GetStudentInterestRequestsHandler(repo)
            .HandleAsync(new GetStudentInterestRequestsQuery(student), default);
        Assert.Equal(new[] { mineToHer.Value, mineToOther.Value }.Order(), own.Select(r => r.Id).Order());
    }
}

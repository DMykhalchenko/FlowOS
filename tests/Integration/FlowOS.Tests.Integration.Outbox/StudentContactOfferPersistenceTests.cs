using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// DEC-422 item 7 (D52-V4, D52-X7b) — the one-time contact offer against real PostgreSQL: the nullable string column, the candidate query that narrows the sweep, and the events in the outbox.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class StudentContactOfferPersistenceTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public StudentContactOfferPersistenceTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // A profile as it was before the DEC-391 migration: older than the cutoff, teachers closed.
    private static StudentProfile Old(bool teacherPhone = false)
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Марія");
        typeof(StudentProfile).GetProperty(nameof(StudentProfile.CreatedAtUtc))!.SetValue(profile, StudentProfile.ContactOfferCutoffUtc.AddDays(-20));
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, teacherPhone, Now);
        profile.SetContactShared(TeacherContactDisclosureKind.Email, false, Now);
        profile.ClearDomainEvents();
        return profile;
    }

    private async Task SeedAsync(params StudentProfile[] profiles)
    {
        await using var db = Relationships();
        var repository = new EfStudentProfileRepository(db);
        foreach (var profile in profiles)
            await repository.AddAsync(profile, default);

        await repository.SaveChangesAsync(default);
    }

    private async Task<int> EventsAsync<TEvent>(StudentProfileId id)
    {
        await using var log = Log();
        var type = typeof(TEvent).FullName!;
        var idText = id.Value.ToString();
        return await log.Messages.CountAsync(m => m.EventType == type && m.Payload.Contains(idText));
    }

    [Fact]
    public async Task TheCandidateQuery_FindsOnlyTheEligible_TheSweepOffersThemOnce_AndTheStateIsStoredByName()
    {
        var eligible = Old();
        var teachersOpen = Old(teacherPhone: true);
        var fresh = StudentProfile.Provision(PlatformActorId.New(), "Нова");
        await SeedAsync(eligible, teachersOpen, fresh);

        await using (var db = Relationships())
        {
            var candidates = await new EfStudentProfileRepository(db).GetContactOfferCandidatesAsync(500, default);
            Assert.Contains(candidates, p => p.Id == eligible.Id);
            Assert.DoesNotContain(candidates, p => p.Id == teachersOpen.Id);
            Assert.DoesNotContain(candidates, p => p.Id == fresh.Id);
        }

        await using (var db = Relationships())
            Assert.True(await new OfferContactOnceHandler(new EfStudentProfileRepository(db)).HandleAsync(new OfferContactOnceCommand(Now, 500), default) >= 1);

        await using (var db = Relationships())
        {
            var raw = await db.Database.SqlQuery<string>($"SELECT contact_offer AS \"Value\" FROM relationships.student_profiles WHERE id = {eligible.Id.Value}").SingleAsync();
            Assert.Equal("Pending", raw);
            Assert.DoesNotContain(await new EfStudentProfileRepository(db).GetContactOfferCandidatesAsync(500, default), p => p.Id == eligible.Id);
            var untouched = await db.Database.SqlQuery<string?>($"SELECT contact_offer AS \"Value\" FROM relationships.student_profiles WHERE id = {teachersOpen.Id.Value}").SingleAsync();
            Assert.Null(untouched);
        }

        Assert.Equal(1, await EventsAsync<StudentContactOfferMade>(eligible.Id));
        Assert.Equal(0, await EventsAsync<StudentContactOfferMade>(teachersOpen.Id));
    }

    [Fact]
    public async Task ShowAndNotNow_ArePersisted_WithTheirEvents_AndShowTouchesOnlyTheTeachersFlags()
    {
        var shown = Old();
        var declined = Old();
        await SeedAsync(shown, declined);
        await using (var db = Relationships())
            await new OfferContactOnceHandler(new EfStudentProfileRepository(db)).HandleAsync(new OfferContactOnceCommand(Now, 500), default);

        await using (var db = Relationships())
        {
            var handlers = new ContactOfferHandlers(new EfStudentProfileRepository(db));
            await handlers.AcceptAsync(new AcceptContactOfferCommand(shown.ActorId, Phone: true, Email: false), default);
        }

        await using (var db = Relationships())
            await new ContactOfferHandlers(new EfStudentProfileRepository(db)).DeclineAsync(new DeclineContactOfferCommand(declined.ActorId), default);

        await using var check = Relationships();
        var storedShown = await check.StudentProfiles.SingleAsync(p => p.Id == shown.Id);
        Assert.Equal(ContactOfferState.Opened, storedShown.ContactOffer);
        Assert.True(storedShown.ShareContactPhone);
        Assert.False(storedShown.ShareContactEmail);
        Assert.True(storedShown.ShareContactPhoneWithSpaces);
        Assert.Equal(ContactOfferState.Declined, (await check.StudentProfiles.SingleAsync(p => p.Id == declined.Id)).ContactOffer);
        Assert.Equal(1, await EventsAsync<StudentContactOfferOpened>(shown.Id));
        Assert.Equal(1, await EventsAsync<StudentContactOfferDeclined>(declined.Id));
    }

    // D52-X7c: an offer nobody answered in thirty days lapses on real PostgreSQL — the moment it was made is stored, only a Pending offer past its thirty days is found, and it becomes Declined with its event.
    [Fact]
    public async Task AnOfferNobodyAnswered_IsFoundWhenDue_AndLapsesToDeclined_WithItsEvent()
    {
        var old = Old();
        var young = Old();
        await SeedAsync(old, young);
        await using (var db = Relationships())
        {
            var repository = new EfStudentProfileRepository(db);
            var offered = (await repository.GetContactOfferCandidatesAsync(500, default)).Where(p => p.Id == old.Id || p.Id == young.Id).ToList();
            offered.Single(p => p.Id == old.Id).OfferContactOnce(Now);
            offered.Single(p => p.Id == young.Id).OfferContactOnce(Now.AddDays(20));
            await repository.SaveChangesAsync(default);
        }

        var later = Now + StudentProfile.ContactOfferExpiresAfter;
        await using (var db = Relationships())
        {
            var due = await new EfStudentProfileRepository(db).GetContactOffersDueAsync(later, 500, default);
            Assert.Contains(due, p => p.Id == old.Id);
            Assert.DoesNotContain(due, p => p.Id == young.Id);
        }

        await using (var db = Relationships())
            Assert.True(await new ExpireContactOffersHandler(new EfStudentProfileRepository(db)).HandleAsync(new ExpireContactOffersCommand(later, 500), default) >= 1);

        await using var check = Relationships();
        Assert.Equal(ContactOfferState.Declined, (await check.StudentProfiles.SingleAsync(p => p.Id == old.Id)).ContactOffer);
        Assert.Equal(ContactOfferState.Pending, (await check.StudentProfiles.SingleAsync(p => p.Id == young.Id)).ContactOffer);
        Assert.NotNull((await check.StudentProfiles.SingleAsync(p => p.Id == old.Id)).ContactOfferedAtUtc);
        Assert.Equal(1, await EventsAsync<StudentContactOfferExpired>(old.Id));
        Assert.Equal(0, await EventsAsync<StudentContactOfferExpired>(young.Id));
    }
}

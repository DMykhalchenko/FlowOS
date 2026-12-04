using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #12147 layer 2a — the «Шукаю» shape against real PostgreSQL: the day and part sets, the time, the place slugs, the level and the
// stored expiry come back as they were written, and the due read follows expires_at, so a renewed request is not swept at the
// expiry it had before.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class SessionInterestSeekShapePersistenceTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset SentAt = new(2031, 3, 3, 9, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public SessionInterestSeekShapePersistenceTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private static SessionInterestRequest ARequest(SeekWhen when, SeekPlace? place, SeekLevel? level) =>
        SessionInterestRequest.Request(
            PlatformActorId.New(), PlatformActorId.New(), new RequestedWindow(SentAt.AddDays(1)), when,
            SessionInterestRequest.DefaultFormat, note: null, studioHint: null, SentAt, place: place, level: level);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheShape_RoundTrips(bool withPlaceAndLevel)
    {
        var when = withPlaceAndLevel
            ? new SeekWhen(SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Morning | PartsOfDay.Evening, null)
            : new SeekWhen(SeekDays.Sunday, PartsOfDay.None, new TimeOnly(19, 30));
        SeekPlace? place = withPlaceAndLevel ? new SeekPlace("kyiv", "podil") : null;
        SeekLevel? level = withPlaceAndLevel ? SeekLevel.Experienced : null;
        var request = ARequest(when, place, level);
        await using (var db = Relationships())
        {
            db.SessionInterestRequests.Add(request);
            await db.SaveChangesAsync();
        }

        await using var read = Relationships();
        var stored = await read.SessionInterestRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id);

        Assert.Equal(when, stored.When);
        Assert.Equal(place, stored.Place);
        Assert.Equal(level, stored.Level);
        Assert.Equal(SentAt + SessionInterestRequest.ExpiresAfter, stored.ExpiresAtUtc);
    }

    [Fact]
    public async Task ARenewedRequest_IsNotDueAtItsOldExpiry_AndIsDueAtItsNewOne()
    {
        var request = ARequest(new SeekWhen(SeekDays.Monday, PartsOfDay.Evening, null), null, null);
        var renewedAt = SentAt.AddDays(25);
        request.Renew(renewedAt);
        await using (var db = Relationships())
        {
            db.SessionInterestRequests.Add(request);
            await db.SaveChangesAsync();
        }

        // No batch limit: the database is shared by the collection, so older due rows must not push this one out of the read.
        await using var read = Relationships();
        var repository = new EfSessionInterestRequestRepository(read);
        var atOldExpiry = await repository.GetOpenDueAsync(SentAt + SessionInterestRequest.ExpiresAfter, int.MaxValue, default);
        var atNewExpiry = await repository.GetOpenDueAsync(renewedAt + SessionInterestRequest.ExpiresAfter, int.MaxValue, default);

        Assert.DoesNotContain(atOldExpiry, r => r.Id == request.Id);
        Assert.Contains(atNewExpiry, r => r.Id == request.Id);
    }
}

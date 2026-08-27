using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4618. The projection is a SECOND copy of personal data, so Client.Erase() scrubbing the aggregate's
// own fields does not reach it. These are the tests for the half that closes that — a mechanism built
// for the right of access must not leave a right-to-erasure hole behind it.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PersonalDataErasureTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public PersonalDataErasureTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private async Task<List<PersonalDataRecord>> RecordsForAsync(TenantId tenant)
    {
        await using var log = Log();
        return await log.PersonalDataRecords.Where(r => r.SubjectTenantId == tenant).ToListAsync();
    }

    private static Client NewClient(TenantId tenant) =>
        Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);

    // The whole point, end to end: a client is created, described into the projection, erased, and the
    // description goes with them.
    //
    // It is also the only test here that proves the WIRING. Measured by deleting the IErasesPersonalData
    // branch from the interceptor: this one goes red and the other three stay green, because they seed
    // the instruction directly and exercise the sweep rather than what records it. Worth knowing before
    // anyone reads three green erasure tests as three pieces of evidence.
    [Fact]
    public async Task ErasedClient_LosesItsProjectedRecords()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Crm())
        {
            var client = NewClient(tenant);
            db.Clients.Add(client);
            await db.SaveChangesAsync();

            Assert.NotEmpty(await RecordsForAsync(tenant));

            client.Erase(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        // Still there: the instruction is recorded in the erasing transaction, the removal is a sweep.
        Assert.NotEmpty(await RecordsForAsync(tenant));

        await using (var log = Log())
        {
            await new PersonalDataEraser(log, TimeProvider.System).EraseAsync(50, CancellationToken.None);
        }

        Assert.Empty(await RecordsForAsync(tenant));
    }

    // The instruction exists if and only if the erasure committed — the same claim ADR-0015 makes for
    // the log, and the reason this is written by the interceptor rather than attempted afterwards.
    [Fact]
    public async Task RolledBackErasure_LeavesNoInstruction()
    {
        var tenant = new TenantId(Guid.NewGuid());
        Client client;

        await using (var db = Crm())
        {
            client = NewClient(tenant);
            db.Clients.Add(client);
            await db.SaveChangesAsync();
        }

        await using (var db = Crm())
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var tracked = await db.Clients.FirstAsync(c => c.Id == client.Id);
            tracked.Erase(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        }

        await using (var log = Log())
        {
            await new PersonalDataEraser(log, TimeProvider.System).EraseAsync(50, CancellationToken.None);
        }

        // The erasure never happened, so the records must still be here — a sweep acting on a
        // rolled-back instruction would delete data nobody asked to lose.
        Assert.NotEmpty(await RecordsForAsync(tenant));
    }

    // Records projected BEFORE a client was linked to an account carry no actor; ones projected after
    // carry one. Matching on the account would leave the first kind behind, which is exactly the data
    // an erasure is about.
    [Fact]
    public async Task Erasure_RemovesRecordsWhetherOrNotTheyReachedAnAccount()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var clientId = Guid.NewGuid();
        var subject = PersonalDataSubject.Client(tenant, clientId);

        await using (var log = Log())
        {
            log.PersonalDataRecords.Add(PersonalDataRecord.Described(subject, "crm.client", "{}", DateTimeOffset.UtcNow));
            var resolved = PersonalDataRecord.Described(subject, "booking.booking", "{}", DateTimeOffset.UtcNow);
            resolved.ResolveActor(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());
            log.PersonalDataRecords.Add(resolved);
            log.Set<PersonalDataErasure>().Add(PersonalDataErasure.Requested(subject, DateTimeOffset.UtcNow));
            await log.SaveChangesAsync();
        }

        await using (var log = Log())
        {
            Assert.Equal(2, await new PersonalDataEraser(log, TimeProvider.System).EraseAsync(50, CancellationToken.None));
        }

        Assert.Empty(await RecordsForAsync(tenant));
    }

    // A completed instruction is kept rather than deleted: that an erasure was carried out is itself
    // the audit trail, and a row that vanishes proves nothing. It must also not be swept twice.
    [Fact]
    public async Task CompletedInstruction_IsKeptAndNotRepeated()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var subject = PersonalDataSubject.Client(tenant, Guid.NewGuid());

        await using (var log = Log())
        {
            log.PersonalDataRecords.Add(PersonalDataRecord.Described(subject, "crm.client", "{}", DateTimeOffset.UtcNow));
            log.Set<PersonalDataErasure>().Add(PersonalDataErasure.Requested(subject, DateTimeOffset.UtcNow));
            await log.SaveChangesAsync();
        }

        await using (var log = Log())
        {
            Assert.Equal(1, await new PersonalDataEraser(log, TimeProvider.System).EraseAsync(50, CancellationToken.None));
        }

        await using (var log = Log())
        {
            var instruction = await log.Set<PersonalDataErasure>()
                .SingleAsync(e => e.SubjectId == subject.Id);
            Assert.NotNull(instruction.CompletedAtUtc);
            Assert.Equal(1, instruction.RemovedRecords);

            Assert.Equal(0, await new PersonalDataEraser(log, TimeProvider.System).EraseAsync(50, CancellationToken.None));
        }
    }
}

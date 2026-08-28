using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Web.Privacy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4619. The claim under test is the one a compliance defect hides behind: the archive handed to a person
// is COMPLETE for them and carries NOBODY ELSE. Both halves need a real database — the read is one indexed
// query over a shared table every module writes into, and a filter that silently matched too much would
// look identical to a correct one against a single-actor fixture.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class DataExportPackageAssemblerTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public DataExportPackageAssemblerTests(OutboxFixture db) => _db = db;

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private DataExportPackageAssembler Assembler(OutboxDbContext log) =>
        new(log, new ExportTrustHistoryHandler(new NoTrustLedger()), TimeProvider.System);

    // Two tenants, because a person's dossier spans every studio they take part in and a tenant-scoped
    // read would return a plausible, incomplete archive.
    private static async Task<(PlatformActorId Subject, PlatformActorId Stranger)> SeedAsync(OutboxDbContext log)
    {
        var subject = PlatformActorId.New();
        var stranger = PlatformActorId.New();
        var studio = new TenantId(Guid.NewGuid());
        var otherStudio = new TenantId(Guid.NewGuid());

        var mine = Described(PersonalDataSubject.Actor(subject), "platform.actor", "ніна@example.com", 3);

        var atOneStudio = Described(PersonalDataSubject.Client(studio, Guid.NewGuid()), "crm.client", "ніна@example.com", 1);
        atOneStudio.ResolveActor(subject);

        var atAnother = Described(PersonalDataSubject.Client(otherStudio, Guid.NewGuid()), "booking.booking", "ніна@example.com", 2);
        atAnother.ResolveActor(subject);

        // The stranger's rows: same sections, same studios, a different person. Without these, "the
        // archive contains the subject's data" passes against a filter that returns the whole table.
        var theirs = Described(PersonalDataSubject.Client(studio, Guid.NewGuid()), "crm.client", "олег@example.com", 1);
        theirs.ResolveActor(stranger);

        // Unresolved: written for a client nothing has attached to an account yet. It belongs in NOBODY's
        // export until the resolution pass runs — which is exactly what the manifest's high-water mark
        // exists to say out loud.
        var unattached = Described(PersonalDataSubject.Client(studio, Guid.NewGuid()), "crm.client", "хтось@example.com", 1);

        log.PersonalDataRecords.AddRange(mine, atOneStudio, atAnother, theirs, unattached);
        await log.SaveChangesAsync();

        return (subject, stranger);
    }

    private static PersonalDataRecord Described(PersonalDataSubject subject, string section, string email, int day) =>
        PersonalDataRecord.Described(
            subject,
            section,
            JsonSerializer.Serialize(new Dictionary<string, string> { ["email"] = email }),
            new DateTimeOffset(2026, 8, day, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Archive_CarriesEverySectionForTheActor_AndNoOtherActorAnywhere()
    {
        await using var log = Log();
        var (subject, _) = await SeedAsync(log);

        var entries = Read(await Assembler(log).AssembleAsync(subject, CancellationToken.None));

        Assert.Equal(
            new[] { "booking.booking.json", "crm.client.json", "manifest.json", "platform.actor.json" },
            entries.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());

        // The whole archive as one string: the isolation claim is about the BYTES handed over, not about
        // one entry that was remembered to be checked.
        var everything = string.Join("\n", entries.Values);
        Assert.Contains("ніна@example.com", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("олег@example.com", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("хтось@example.com", everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Manifest_StatesItsOwnFreshness()
    {
        await using var log = Log();
        var (subject, _) = await SeedAsync(log);

        var manifest = JsonDocument.Parse(Read(await Assembler(log).AssembleAsync(subject, CancellationToken.None))["manifest.json"]);
        var root = manifest.RootElement;

        Assert.Equal(subject.Value, root.GetProperty("ActorId").GetGuid());
        Assert.Equal(1, root.GetProperty("SchemaVersion").GetInt32());

        // The freshness marker the #4619 rescope asked for: a record written after this id is not in this
        // file. Zero would mean "no records", which is a different claim than "nothing newer".
        Assert.True(root.GetProperty("ProjectionHighWaterMark").GetInt64() > 0);

        var sections = root.GetProperty("Sections").EnumerateArray()
            .ToDictionary(s => s.GetProperty("Section").GetString()!, s => s.GetProperty("Records").GetInt32());
        Assert.Equal(3, sections.Count);
        Assert.Equal(1, sections["crm.client"]);
        Assert.Equal(1, sections["booking.booking"]);
        // The actor-kind row: filed directly, never through the resolution pass, and it must be in the
        // same archive as the two client-kind ones — a person's file is one file.
        Assert.Equal(1, sections["platform.actor"]);
    }

    // An actor the projection knows nothing about still gets a well-formed archive rather than an error:
    // "we hold nothing about you" is a complete and legitimate answer to a data-subject request, and a
    // failure here would hand the request to a human for no reason.
    [Fact]
    public async Task ActorWithNoRecords_StillGetsAManifest()
    {
        await using var log = Log();

        var entries = Read(await Assembler(log).AssembleAsync(PlatformActorId.New(), CancellationToken.None));

        Assert.Equal(new[] { "manifest.json" }, entries.Keys.ToArray());
        var root = JsonDocument.Parse(entries["manifest.json"]).RootElement;
        Assert.Equal(0, root.GetProperty("ProjectionHighWaterMark").GetInt64());
        Assert.Empty(root.GetProperty("Sections").EnumerateArray());
    }

    // The described fields are a jsonb column, and they must arrive as JSON rather than as an escaped
    // string a person has to unpick by hand.
    [Fact]
    public async Task DescribedFields_ArriveAsJson_NotAsAnEscapedString()
    {
        await using var log = Log();
        var (subject, _) = await SeedAsync(log);

        var rows = JsonDocument.Parse(Read(await Assembler(log).AssembleAsync(subject, CancellationToken.None))["crm.client.json"]);

        var row = Assert.Single(rows.RootElement.EnumerateArray().ToList());
        Assert.Equal(JsonValueKind.Object, row.GetProperty("Fields").ValueKind);
        Assert.Equal("ніна@example.com", row.GetProperty("Fields").GetProperty("email").GetString());
    }

    private static Dictionary<string, string> Read(byte[] archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(
            e => e.FullName,
            e =>
            {
                using var reader = new StreamReader(e.Open(), Encoding.UTF8);
                return reader.ReadToEnd();
            },
            StringComparer.Ordinal);
    }

    // A practitioner ledger nobody opened. The trust rollup is exported when there IS one (DEC-089); its
    // absence must not be an error, which is the case every non-practitioner falls into.
    private sealed class NoTrustLedger : ITrustLedgerRepository
    {
        public Task<TrustLedger?> FindAsync(TrustLedgerId id, CancellationToken cancellationToken) =>
            Task.FromResult<TrustLedger?>(null);

        public Task<TrustLedger?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<TrustLedger?>(null);

        public Task AddAsync(TrustLedger ledger, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

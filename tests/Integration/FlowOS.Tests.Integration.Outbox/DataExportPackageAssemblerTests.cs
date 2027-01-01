using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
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

    private DataExportPackageAssembler Assembler(OutboxDbContext log, IAccountProfileSource? account = null, StudentProfile? student = null) =>
        new(log, new ExportTrustHistoryHandler(new NoTrustLedger()), Conversations(), ClientNotes(), MarketingConsents(), new ExportStudentProfileHandler(new StudentProfileRepositoryDouble(student)), account ?? new NoAccount(), TimeProvider.System);

    private ExportMarketingConsentsHandler MarketingConsents() => new(new ClientRepository(
        new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_db.ConnectionString).Options)));

    // #7465 — the export reads each space's private note about the person, straight from CRM.
    private ExportClientNotesHandler ClientNotes() => new(new ClientRepository(
        new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_db.ConnectionString).Options)));

    // #7845 — the export reads Conversations too; a person with none gets no conversations entry.
    private ExportConversationsHandler Conversations() => new(
        new EfConversationRepository(Ctx(_db.ConnectionString)),
        new EfUserMessageTemplateRepository(Ctx(_db.ConnectionString)));

    private static ConversationsDbContext Ctx(string connectionString) =>
        new(new DbContextOptionsBuilder<ConversationsDbContext>().UseNpgsql(connectionString).Options);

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

    // #7673 (R8, F11) — the disciplines a person declared and their city were held in no export. The profile is read directly (it changes after it was created), and only for the person asking.
    [Fact]
    public async Task Archive_CarriesTheStudentProfileOfTheActor_AndOfNoOneElse()
    {
        await using var log = Log();
        var (subject, stranger) = await SeedAsync(log);

        var profile = StudentProfile.Provision(subject, "Ніна");
        profile.SetDisciplinePreferences(["yoga", "pilates"]);
        profile.SetLocation(new FlowOS.Modules.Relationships.Domain.ValueObjects.Location("Львів"));

        var mine = Read(await Assembler(log, student: profile).AssembleAsync(subject, CancellationToken.None));
        var entry = JsonElement.Parse(mine["relationships.student_profile.json"]);
        Assert.Equal("Ніна", entry.GetProperty("display_name").GetString());
        Assert.Equal(["yoga", "pilates"], entry.GetProperty("disciplines").EnumerateArray().Select(d => d.GetString()!).ToArray());
        Assert.Equal("Львів", entry.GetProperty("city").GetString());
        Assert.Contains(JsonElement.Parse(mine["manifest.json"]).GetProperty("Sections").EnumerateArray(),
            s => s.GetProperty("Section").GetString() == "relationships.student_profile");

        var theirs = Read(await Assembler(log, student: profile).AssembleAsync(stranger, CancellationToken.None));
        Assert.DoesNotContain("relationships.student_profile.json", theirs.Keys);
        Assert.DoesNotContain("Львів", string.Join("\n", theirs.Values), StringComparison.Ordinal);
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
        var root = JsonElement.Parse(entries["manifest.json"]);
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

    // #7845 (D24-Q7, D38-D1) — «Забрати копію даних» includes a person's conversations and THEIR OWN messages, and nothing of the
    // counterpart's. The archive is built by the real assembler from the real tables.
    [Fact]
    public async Task TheArchive_CarriesTheirOwnConversationMessages_AndNotTheCounterparts()
    {
        var me = PlatformActorId.New();
        var other = PlatformActorId.New();
        await using (var conversations = new ConversationsDbContext(
                         new DbContextOptionsBuilder<ConversationsDbContext>().UseNpgsql(_db.ConnectionString).Options))
        {
            var conversation = FlowOS.Modules.Conversations.Domain.Aggregates.Conversation.Start(
                FlowOS.Modules.Conversations.Domain.ValueObjects.ConversationParty.Person(me),
                FlowOS.Modules.Conversations.Domain.ValueObjects.ConversationParty.Person(other),
                DateTimeOffset.UtcNow);
            conversations.Conversations.Add(conversation);
            conversations.Messages.Add(conversation.Send(
                me, FlowOS.Modules.Conversations.Domain.ValueObjects.ConversationParty.Person(me), "Мій текст",
                FlowOS.Modules.Conversations.Domain.ValueObjects.WriteBasis.Platform, DateTimeOffset.UtcNow));
            conversations.Messages.Add(conversation.Send(
                other, FlowOS.Modules.Conversations.Domain.ValueObjects.ConversationParty.Person(other), "Чужий текст",
                FlowOS.Modules.Conversations.Domain.ValueObjects.WriteBasis.Platform, DateTimeOffset.UtcNow));
            await conversations.SaveChangesAsync();
        }

        await using var log = Log();
        var entries = Read(await Assembler(log).AssembleAsync(me, CancellationToken.None));

        Assert.True(entries.ContainsKey("conversations.messages.json"), "the conversations entry is missing from the archive");
        var body = entries["conversations.messages.json"];
        Assert.Contains("Мій текст", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Чужий текст", body, StringComparison.Ordinal);
        Assert.Contains("conversations.messages", entries["manifest.json"], StringComparison.Ordinal);

        // a person with no conversations gets no such entry
        await using var log2 = Log();
        var stranger = Read(await Assembler(log2).AssembleAsync(PlatformActorId.New(), CancellationToken.None));
        Assert.False(stranger.ContainsKey("conversations.messages.json"));
    }

    // DEC-363 (owner, 2026-10-17) — «Забрати копію даних» carries the person's OWN templates and no one else's, a space's included.
    [Fact]
    public async Task TheArchive_CarriesTheirOwnTemplates_AndNotAnotherPersonsNorASpaces()
    {
        var me = PlatformActorId.New();
        var other = PlatformActorId.New();
        await using (var conversations = new ConversationsDbContext(
                         new DbContextOptionsBuilder<ConversationsDbContext>().UseNpgsql(_db.ConnectionString).Options))
        {
            var now = DateTimeOffset.UtcNow;
            conversations.UserMessageTemplates.Add(FlowOS.Modules.Conversations.Domain.Aggregates.UserMessageTemplate.Create(
                FlowOS.Modules.Conversations.Domain.ValueObjects.ConversationParty.Person(me), "Моє вітання", "Привіт, {{name}}!", now));
            conversations.UserMessageTemplates.Add(FlowOS.Modules.Conversations.Domain.Aggregates.UserMessageTemplate.Create(
                FlowOS.Modules.Conversations.Domain.ValueObjects.ConversationParty.Person(other), "Чуже вітання", "Чужий шаблон", now));
            conversations.UserMessageTemplates.Add(FlowOS.Modules.Conversations.Domain.Aggregates.UserMessageTemplate.Create(
                FlowOS.Modules.Conversations.Domain.ValueObjects.ConversationParty.Space(TenantId.New()), "Шаблон простору", "Шаблон простору", now));
            await conversations.SaveChangesAsync();
        }

        await using var log = Log();
        var entries = Read(await Assembler(log).AssembleAsync(me, CancellationToken.None));

        Assert.True(entries.ContainsKey("conversations.messages.json"), "a person with only templates still gets the conversations entry");
        var body = entries["conversations.messages.json"];
        Assert.Contains("Моє вітання", body, StringComparison.Ordinal);
        Assert.Contains("Привіт, {{name}}!", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Чуже вітання", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Шаблон простору", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Archive_CarriesThePrivateNoteOfEverySpaceHoldingOneAboutThePerson_AndNobodyElses()
    {
        await using var log = Log();
        var subject = PlatformActorId.New();
        var stranger = PlatformActorId.New();
        var studio = new TenantId(Guid.NewGuid());
        var otherStudio = new TenantId(Guid.NewGuid());

        var atStudio = Client.CreateLinked(studio, subject, "nina@example.com");
        atStudio.SetNote("Студія 1: боїться висоти");
        var atOther = Client.CreateLinked(otherStudio, subject, "nina@example.com");
        atOther.SetNote("Студія 2: приходить зранку");
        var noNote = Client.CreateLinked(new TenantId(Guid.NewGuid()), subject, "nina@example.com");
        var theirs = Client.CreateLinked(studio, stranger, "oleh@example.com");
        theirs.SetNote("чужа нотатка");

        await using (var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_db.ConnectionString).Options))
        {
            crm.Clients.AddRange(atStudio, atOther, noNote, theirs);
            await crm.SaveChangesAsync();
        }

        var entries = Read(await Assembler(log).AssembleAsync(subject, CancellationToken.None));

        Assert.Contains("crm.client_notes.json", entries.Keys);
        var rows = JsonElement.Parse(entries["crm.client_notes.json"]).EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(
            new[] { atStudio.TenantId.Value, atOther.TenantId.Value }.OrderBy(x => x).ToArray(),
            rows.Select(r => r.GetProperty("space_id").GetGuid()).OrderBy(x => x).ToArray());

        var everything = string.Join("\n", entries.Values);
        Assert.Contains("Студія 1: боїться висоти", everything, StringComparison.Ordinal);
        Assert.Contains("Студія 2: приходить зранку", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("чужа нотатка", everything, StringComparison.Ordinal);
        Assert.Contains("\"crm.client_notes\"", entries["manifest.json"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ErasedClient_LeavesNoNoteInTheArchive()
    {
        await using var log = Log();
        var subject = PlatformActorId.New();
        var client = Client.CreateLinked(new TenantId(Guid.NewGuid()), subject, "nina@example.com");
        client.SetNote("не для архіву після стирання");
        client.Erase(new DateTimeOffset(2026, 10, 26, 12, 0, 0, TimeSpan.Zero));

        await using (var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_db.ConnectionString).Options))
        {
            crm.Clients.Add(client);
            await crm.SaveChangesAsync();
        }

        var entries = Read(await Assembler(log).AssembleAsync(subject, CancellationToken.None));

        Assert.DoesNotContain("crm.client_notes.json", entries.Keys);
    }

    // DEC-281 item 2 — «Новини простору»: the archive says when, which wording and through which door the person agreed, per space; a space that holds none, and a stranger's, are absent; erasure leaves nothing.
    [Fact]
    public async Task Archive_CarriesTheMarketingConsentOfEverySpaceHoldingOne_AndClearedOnErase()
    {
        await using var log = Log();
        var subject = PlatformActorId.New();
        var given = new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);
        var consenting = Client.CreateLinked(new TenantId(Guid.NewGuid()), subject, "nina@example.com");
        consenting.GiveMarketingConsent(2, FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentChannel.Widget, FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis.TurnedOn, given);
        var silent = Client.CreateLinked(new TenantId(Guid.NewGuid()), subject, "nina@example.com");
        var erased = Client.CreateLinked(new TenantId(Guid.NewGuid()), subject, "nina@example.com");
        erased.GiveMarketingConsent(1, FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentChannel.PublicPage, FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis.TurnedOn, given);
        erased.Erase(given);

        await using (var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_db.ConnectionString).Options))
        {
            crm.Clients.AddRange(consenting, silent, erased);
            await crm.SaveChangesAsync();
        }

        var entries = Read(await Assembler(log).AssembleAsync(subject, CancellationToken.None));

        var rows = JsonElement.Parse(entries["crm.marketing_consents.json"]).EnumerateArray().ToList();
        var row = Assert.Single(rows);
        Assert.Equal(consenting.TenantId.Value, row.GetProperty("space_id").GetGuid());
        Assert.Equal((2, "Widget"), (row.GetProperty("version").GetInt32(), row.GetProperty("channel").GetString()));
        Assert.Contains("\"crm.marketing_consents\"", entries["manifest.json"], StringComparison.Ordinal);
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

    // #4698 — the account itself. Everything else here arrives through the projection, which is fed by
    // domain events; Identity raises none, so before this the archive said nothing about the account at
    // all — and for a person holding no studio's client row, that meant an archive about nobody.
    [Fact]
    public async Task TheArchiveCarriesTheAccountProfile()
    {
        await using var log = Log();
        var (subject, _) = await SeedAsync(log);

        var archive = await Assembler(log, new OneAccount(subject))
            .AssembleAsync(subject, CancellationToken.None);

        var account = Entry(archive, "platform.account.json");
        Assert.NotNull(account);
        Assert.Contains("ніна@example.com", account, StringComparison.Ordinal);

        // The manifest names it too: a file the index does not mention is a file the reader does not know
        // to open.
        Assert.Contains("platform.account", Entry(archive, "manifest.json")!, StringComparison.Ordinal);
    }

    // The control that makes the section safe to add at all. An export is read by whoever holds the link,
    // so a hash or a stamp in it is a credential handed to a mailbox — Art. 15 asks for the personal data,
    // not for the lock.
    [Fact]
    public async Task TheAccountSectionCarriesNoCredentials()
    {
        await using var log = Log();
        var (subject, _) = await SeedAsync(log);

        var archive = await Assembler(log, new OneAccount(subject))
            .AssembleAsync(subject, CancellationToken.None);

        var account = Entry(archive, "platform.account.json")!;
        foreach (var forbidden in new[] { "passwordHash", "securityStamp", "concurrencyStamp", "lockout" })
            Assert.DoesNotContain(forbidden, account, StringComparison.OrdinalIgnoreCase);
    }

    // No account behind the actor (a studio's client row that no login has ever been attached to) is not
    // an error: the archive is still valid and simply carries no account file.
    [Fact]
    public async Task NoAccountBehindTheActor_LeavesTheArchiveValidWithNoAccountEntry()
    {
        await using var log = Log();
        var (subject, _) = await SeedAsync(log);

        var archive = await Assembler(log).AssembleAsync(subject, CancellationToken.None);

        Assert.Null(Entry(archive, "platform.account.json"));
        Assert.NotNull(Entry(archive, "manifest.json"));
        Assert.DoesNotContain("platform.account", Entry(archive, "manifest.json")!, StringComparison.Ordinal);
    }

    private static string? Entry(byte[] archiveBytes, string entryName)
    {
        using var buffer = new MemoryStream(archiveBytes);
        using var zip = new ZipArchive(buffer, ZipArchiveMode.Read);
        var entry = zip.GetEntry(entryName);
        if (entry is null) return null;

        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private sealed class NoAccount : IAccountProfileSource
    {
        public Task<AccountProfileExport?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<AccountProfileExport?>(null);
    }

    private sealed class OneAccount(PlatformActorId owner) : IAccountProfileSource
    {
        public Task<AccountProfileExport?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(actorId == owner
                ? new AccountProfileExport(
                    actorId.Value, "ніна@example.com", true, "ніна@example.com", "+380000000000", false, false,
                    null, "Student", null, null, null, ["Student"])
                : null);
    }
}

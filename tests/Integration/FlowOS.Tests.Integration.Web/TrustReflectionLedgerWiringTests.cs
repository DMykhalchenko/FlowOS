using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Web.Student;
using TrustSubjectRef = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef;
using ActRole = FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #2723 — a reflection signal used to be recorded in Attendance (occurrence_issued_signals) and go
/// nowhere else: the trust ledger's only write path (AppendActEntryHandler) had no production caller
/// anywhere in the app. This exercises the real DI-composed TrustReflectionClient end to end (real
/// aggregates, real handlers, EF in-memory — not a hand-built fake) and proves the effect actually
/// reaches the recipient's ledger, not just that the attendance signal was accepted.
/// </summary>
public sealed class TrustReflectionLedgerWiringTests(TrustReflectionWebFactory factory) : IClassFixture<TrustReflectionWebFactory>
{
    private readonly TrustReflectionWebFactory _factory = factory;


    [Fact]
    public async Task IssueAsync_StrengthenedTeacherEdge_MovesRecipientLedgerBalance()
    {
        using var scope = _factory.Services.CreateScope();
        var (occurrenceId, tenant, student, teacher) = await SeedSealedOccurrenceAsync(scope.ServiceProvider);

        var client = scope.ServiceProvider.GetRequiredService<ITrustReflectionClient>();
        await client.IssueAsync(occurrenceId, student.Opaque, teacher.Opaque, ActRole.Teacher, TrustSentiment.Strengthened, CancellationToken.None);

        var ledgers = scope.ServiceProvider.GetRequiredService<ITrustLedgerRepository>();
        var ledger = await ledgers.FindByActorAsync(new PlatformActorId(teacher.Opaque), CancellationToken.None);

        Assert.NotNull(ledger);
        Assert.Equal(1, ledger!.EntryCount);
        Assert.Equal(1m, ledger.Balance);
        Assert.Equal(TrustActType.KnowledgeStrengthened, Assert.Single(ledger.Entries).ActType);

        // The attendance signal itself is still recorded — this was already true before #2723.
        var occurrences = scope.ServiceProvider.GetRequiredService<IActOccurrenceRepository>();
        var occurrence = await occurrences.FindAsync(new ActOccurrenceId(occurrenceId), tenant, CancellationToken.None);
        Assert.Single(occurrence!.IssuedSignals);
    }

    // DEC-078 (#2743) — a Weakened edge now reaches the ledger too, at −1. This test previously asserted
    // the OPPOSITE (EntryCount == 0, the "sanctioned withhold" of #2723) because the act type was
    // unpriced; that withhold is what made a student's reflection able to move a balance only upward,
    // and pricing the pair symmetrically is the ruling that removed it.
    [Fact]
    public async Task IssueAsync_WeakenedTeacherEdge_AppendsNegativeEntry_AndRecordsAttendanceSignal()
    {
        using var scope = _factory.Services.CreateScope();
        var (occurrenceId, tenant, student, teacher) = await SeedSealedOccurrenceAsync(scope.ServiceProvider);

        var client = scope.ServiceProvider.GetRequiredService<ITrustReflectionClient>();
        await client.IssueAsync(occurrenceId, student.Opaque, teacher.Opaque, ActRole.Teacher, TrustSentiment.Weakened, CancellationToken.None);

        var ledgers = scope.ServiceProvider.GetRequiredService<ITrustLedgerRepository>();
        var ledger = await ledgers.FindByActorAsync(new PlatformActorId(teacher.Opaque), CancellationToken.None);

        Assert.NotNull(ledger);
        Assert.Equal(1, ledger!.EntryCount);

        var entry = Assert.Single(ledger.Entries);
        Assert.Equal(TrustActType.KnowledgeWeakened, entry.ActType);
        Assert.Equal(-1m, entry.EffectiveDelta);

        // The ENTRY is negative; the BALANCE is floored at zero (inv 5) because this recipient had
        // earned nothing to spend. Asserting both is the point — a test that checked only the balance
        // would pass identically against the old withhold, where nothing was written at all.
        Assert.Equal(0m, ledger.Balance);

        var occurrences = scope.ServiceProvider.GetRequiredService<IActOccurrenceRepository>();
        var occurrence = await occurrences.FindAsync(new ActOccurrenceId(occurrenceId), tenant, CancellationToken.None);
        Assert.Single(occurrence!.IssuedSignals);
    }

    // The floor bites only against EARNED balance: a Strengthened edge from one student and a Weakened
    // edge from another cancel to zero, which is a different zero from the one above — two entries, not
    // none. This is the case the #2723 withhold could not express at all.
    [Fact]
    public async Task IssueAsync_StrengthenedThenWeakened_FromDifferentStudents_NetsToZeroOverTwoEntries()
    {
        using var scope = _factory.Services.CreateScope();
        var (occurrenceId, first, second, teacher) = await SeedSealedOccurrenceWithTwoStudentsAsync(scope.ServiceProvider);

        var client = scope.ServiceProvider.GetRequiredService<ITrustReflectionClient>();
        await client.IssueAsync(occurrenceId, first.Opaque, teacher.Opaque, ActRole.Teacher, TrustSentiment.Strengthened, CancellationToken.None);
        await client.IssueAsync(occurrenceId, second.Opaque, teacher.Opaque, ActRole.Teacher, TrustSentiment.Weakened, CancellationToken.None);

        var ledgers = scope.ServiceProvider.GetRequiredService<ITrustLedgerRepository>();
        var ledger = await ledgers.FindByActorAsync(new PlatformActorId(teacher.Opaque), CancellationToken.None);

        Assert.NotNull(ledger);
        Assert.Equal(2, ledger!.EntryCount);
        Assert.Equal(0m, ledger.Balance);
    }

    // #9482 — a teacher or host reflecting on a PARTICIPANT is an edge of kind Student. The ledger has no such dimension, but the call used to throw AFTER the attendance signal was written,
    // so the page said «не вдалося зберегти» for a reflection that was stored. It must record the signal, throw nothing and leave the participant's ledger alone.
    [Theory]
    [InlineData(TrustSentiment.Strengthened)]
    [InlineData(TrustSentiment.Weakened)]
    public async Task IssueAsync_TeacherOnStudentEdge_RecordsTheSignal_ThrowsNothing_AndWritesNoLedgerEntry(TrustSentiment sentiment)
    {
        using var scope = _factory.Services.CreateScope();
        var (occurrenceId, tenant, student, teacher) = await SeedSealedOccurrenceAsync(scope.ServiceProvider);

        var client = scope.ServiceProvider.GetRequiredService<ITrustReflectionClient>();
        await client.IssueAsync(occurrenceId, teacher.Opaque, student.Opaque, ActRole.Student, sentiment, CancellationToken.None);

        var occurrences = scope.ServiceProvider.GetRequiredService<IActOccurrenceRepository>();
        var occurrence = await occurrences.FindAsync(new ActOccurrenceId(occurrenceId), tenant, CancellationToken.None);
        var signal = Assert.Single(occurrence!.IssuedSignals);
        Assert.Equal(ActRole.Student, signal.EdgeKind);

        var ledgers = scope.ServiceProvider.GetRequiredService<ITrustLedgerRepository>();
        var ledger = await ledgers.FindByActorAsync(new PlatformActorId(student.Opaque), CancellationToken.None);
        Assert.True(ledger is null || ledger.EntryCount == 0);
    }

    // #13699 — the real client over the real store: after the answer the form has nothing to ask, and no signal or ledger entry appears.
    [Fact]
    public async Task FinishAsync_EndsTheQuestion_AndMovesNoTrust()
    {
        using var scope = _factory.Services.CreateScope();
        var (occurrenceId, tenant, student, teacher) = await SeedSealedOccurrenceAsync(scope.ServiceProvider);
        var client = new TrustReflectionClient(
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            NSubstitute.Substitute.For<FlowOS.Web.Scheduling.IEventDetailClient>());
        Assert.NotNull(await client.GetAsync(student.Opaque, occurrenceId, CancellationToken.None));

        await client.FinishAsync(occurrenceId, student.Opaque, CancellationToken.None);

        Assert.Null(await client.GetAsync(student.Opaque, occurrenceId, CancellationToken.None));
        using var after = _factory.Services.CreateScope();
        var occurrence = await after.ServiceProvider.GetRequiredService<IActOccurrenceRepository>()
            .FindAsync(new ActOccurrenceId(occurrenceId), tenant, CancellationToken.None);
        Assert.Empty(occurrence!.IssuedSignals);
        Assert.Null(await after.ServiceProvider.GetRequiredService<ITrustLedgerRepository>()
            .FindByActorAsync(new PlatformActorId(teacher.Opaque), CancellationToken.None));
    }

    // #6853 — the closing form mapped every non-Teacher edge to Host, so a teacher reflecting on a student
    // saw the STUDIO name and «conditions and safety». The edge toward a participant must say so.
    [Fact]
    public async Task GetAsync_TeacherReflectingOnStudent_LabelsTheEdgeAsStudentNotHost()
    {
        var studentClient = NSubstitute.Substitute.For<IStudentClient>();
        // The profile and recap reads need databases this fixture does not stand up; the edge mapping
        // under test depends only on what they return.
        using var factory = _factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped(_ => studentClient)));
        using var scope = factory.Services.CreateScope();
        var (occurrenceId, _, student, teacher) = await SeedSealedOccurrenceAsync(scope.ServiceProvider);
        studentClient.GetOwnProfileAsync(new PlatformActorId(student.Opaque), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<StudentProfileDto?>(new StudentProfileDto(Guid.NewGuid(), student.Opaque, "Ірина Student", "Active", [], false, null, DateTimeOffset.UtcNow)));

        var client = new TrustReflectionClient(
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            NSubstitute.Substitute.For<FlowOS.Web.Scheduling.IEventDetailClient>());
        var model = await client.GetAsync(teacher.Opaque, occurrenceId, CancellationToken.None);

        var edge = Assert.Single(model!.Edges, e => e.Subject == student.Opaque);
        Assert.Equal(ActRole.Student, edge.EdgeKind);
        Assert.Equal(student.Opaque, edge.Subject);
        Assert.Equal("Ірина Student", edge.DisplayName);
        Assert.NotEmpty(edge.About);
        Assert.DoesNotContain("safety", edge.About, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("безпек", edge.About, StringComparison.OrdinalIgnoreCase);
    }

    // Two students on one sealed act, so the teacher can receive one edge of each direction. Separate
    // from SeedSealedOccurrenceAsync rather than parameterising it: a second student must be recorded
    // BEFORE the seal, and the aggregate has no post-seal path to add one.
    private static async Task<(Guid OccurrenceId, TrustSubjectRef First, TrustSubjectRef Second, TrustSubjectRef Teacher)>
        SeedSealedOccurrenceWithTwoStudentsAsync(IServiceProvider services)
    {
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var teacher = TrustSubjectRef.From(PlatformActorId.New());
        var first = TrustSubjectRef.From(PlatformActorId.New());
        var second = TrustSubjectRef.From(PlatformActorId.New());

        var occurrence = ActOccurrence.Open(tenant, slot, host, DateTimeOffset.UtcNow);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(first, host, CommitKind.Booked);
        occurrence.RecordStudentPresent(second, host, CommitKind.Booked);

        occurrence.SealOnTimeout(services.GetRequiredService<IPresenceProof>());

        var occurrences = services.GetRequiredService<IActOccurrenceRepository>();
        await occurrences.AddAsync(occurrence, CancellationToken.None);
        await occurrences.SaveChangesAsync(CancellationToken.None);

        return (occurrence.Id.Value, first, second, teacher);
    }

    private static async Task<(Guid OccurrenceId, TenantId Tenant, TrustSubjectRef Student, TrustSubjectRef Teacher)> SeedSealedOccurrenceAsync(IServiceProvider services)
    {
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var teacher = TrustSubjectRef.From(PlatformActorId.New());
        var student = TrustSubjectRef.From(PlatformActorId.New());

        var occurrence = ActOccurrence.Open(tenant, slot, host, DateTimeOffset.UtcNow);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);

        var proof = services.GetRequiredService<IPresenceProof>();
        occurrence.SealOnTimeout(proof);

        var occurrences = services.GetRequiredService<IActOccurrenceRepository>();
        await occurrences.AddAsync(occurrence, CancellationToken.None);
        await occurrences.SaveChangesAsync(CancellationToken.None);

        return (occurrence.Id.Value, tenant, student, teacher);
    }
}

public sealed class TrustReflectionWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-trust-reflection-tests", Guid.NewGuid().ToString("N"));

    private readonly string _dbSuffix = Guid.NewGuid().ToString("N");

    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Practitioner"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            SwapToInMemory<AttendanceDbContext>(services, inMemoryProvider, "attendance-" + _dbSuffix);
            SwapToInMemory<PractitionerDbContext>(services, inMemoryProvider, "practitioner-" + _dbSuffix);
        });
    }

    private static void SwapToInMemory<TContext>(IServiceCollection services, IServiceProvider inMemoryProvider, string dbName)
        where TContext : DbContext
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(TContext)
                        || (d.ServiceType.IsGenericType
                            && d.ServiceType.GetGenericArguments() is [var arg]
                            && arg == typeof(TContext)))
            .ToList();
        foreach (var descriptor in descriptors)
            services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options
            .UseInMemoryDatabase(dbName)
            .UseInternalServiceProvider(inMemoryProvider));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}

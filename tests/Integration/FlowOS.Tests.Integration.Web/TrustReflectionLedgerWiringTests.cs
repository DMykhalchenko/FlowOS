using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Application.Queries;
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
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #2723 — a reflection signal used to be recorded in Attendance (occurrence_issued_signals) and go
/// nowhere else: the trust ledger's only write path (AppendActEntryHandler) had no production caller
/// anywhere in the app. This exercises the real DI-composed TrustReflectionClient end to end (real
/// aggregates, real handlers, EF in-memory — not a hand-built fake) and proves the effect actually
/// reaches the recipient's ledger, not just that the attendance signal was accepted.
/// </summary>
public sealed class TrustReflectionLedgerWiringTests : IDisposable
{
    private readonly TrustReflectionWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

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

    // Weakened's magnitude is a community-governance decision not yet made (DEC-027; #2723 follow-up)
    // — the ledger append is sanctioned-withheld (no throw to the caller), while the attendance signal
    // is still recorded. This is the "silence, not a crash" contract the interim wiring promises.
    [Fact]
    public async Task IssueAsync_WeakenedTeacherEdge_WithholdsLedgerAppend_ButRecordsAttendanceSignal()
    {
        using var scope = _factory.Services.CreateScope();
        var (occurrenceId, tenant, student, teacher) = await SeedSealedOccurrenceAsync(scope.ServiceProvider);

        var client = scope.ServiceProvider.GetRequiredService<ITrustReflectionClient>();
        await client.IssueAsync(occurrenceId, student.Opaque, teacher.Opaque, ActRole.Teacher, TrustSentiment.Weakened, CancellationToken.None);

        var ledgers = scope.ServiceProvider.GetRequiredService<ITrustLedgerRepository>();
        var ledger = await ledgers.FindByActorAsync(new PlatformActorId(teacher.Opaque), CancellationToken.None);

        // Find-or-open still ran (so the ledger exists for when governance sets the weight), but no
        // entry was appended — the config guard refused the unconfigured act type and IssueAsync
        // withheld the exception instead of propagating it to the caller.
        Assert.NotNull(ledger);
        Assert.Equal(0, ledger!.EntryCount);

        var occurrences = scope.ServiceProvider.GetRequiredService<IActOccurrenceRepository>();
        var occurrence = await occurrences.FindAsync(new ActOccurrenceId(occurrenceId), tenant, CancellationToken.None);
        Assert.Single(occurrence!.IssuedSignals);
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
        occurrence.Seal(proof);

        var occurrences = services.GetRequiredService<IActOccurrenceRepository>();
        await occurrences.AddAsync(occurrence, CancellationToken.None);
        await occurrences.SaveChangesAsync(CancellationToken.None);

        return (occurrence.Id.Value, tenant, student, teacher);
    }
}

internal sealed class TrustReflectionWebFactory : WebApplicationFactory<Program>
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

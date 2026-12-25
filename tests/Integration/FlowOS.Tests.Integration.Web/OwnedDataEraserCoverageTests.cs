// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Erasure;
using FlowOS.Web.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 3 — the census the purge stands on: the eraser is driven by each module's EF model, so a table is covered when its type carries the ownership marker the architecture already
// enforces and the plan reaches it. This walks the REAL models of every module database (no connection is opened) and fails when an owned table is left out — the day someone adds a tenant-owned
// entity whose owner column the eraser cannot find, the purge would silently leave it behind, and this is where that shows.
public sealed class OwnedDataEraserCoverageTests
{
    private static DbContext Build(Type type)
    {
        var optionsType = typeof(DbContextOptions<>).MakeGenericType(type);
        var builder = (DbContextOptionsBuilder)Activator.CreateInstance(typeof(DbContextOptionsBuilder<>).MakeGenericType(type))!;
        builder.UseNpgsql("Host=unused;Database=unused");
        var constructor = type.GetConstructors().First(c => c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType == optionsType);
        return (DbContext)constructor.Invoke([builder.Options]);
    }

    private static IEnumerable<(Type Context, IModel Model)> Models() =>
        StandGenerationPurge.ModuleContexts()
            .Where(t => t.GetConstructors().Any(c => c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType == typeof(DbContextOptions<>).MakeGenericType(t)))
            .Select(t =>
            {
                using var db = Build(t);
                return (t, db.Model);
            });

    [Fact]
    public void EveryModuleDatabaseIsFound_SoTheCensusIsNotWalkingAnEmptySet()
    {
        var contexts = StandGenerationPurge.ModuleContexts();

        Assert.True(contexts.Length >= 20, "found " + contexts.Length + " module contexts: " + string.Join(", ", contexts.Select(c => c.Name)));
        Assert.Contains(contexts, c => c.Name == "PlatformDbContext");
        Assert.Contains(contexts, c => c.Name == "BookingDbContext");
    }

    [Fact]
    public void EveryTenantOwnedTable_OfEveryModule_IsInTheErasePlan()
    {
        var left = new List<string>();
        foreach (var (context, model) in Models())
        {
            var planned = OwnedDataEraser.Plan(model, OwnerKind.Tenant).Select(s => s.Entity).ToHashSet();
            left.AddRange(model.GetEntityTypes()
                .Where(e => e.BaseType is null && !e.IsOwned() && e.GetTableName() is not null)
                .Where(e => typeof(ITenantOwned).IsAssignableFrom(e.ClrType) || typeof(INullableTenantOwned).IsAssignableFrom(e.ClrType))
                .Where(e => !planned.Contains(e))
                .Select(e => $"{context.Name}: {e.ClrType.Name}"));
        }

        Assert.True(left.Count == 0, "tenant-owned tables the purge would leave behind:\n  " + string.Join("\n  ", left));
    }

    [Fact]
    public void EveryPersonOwnedTable_OfEveryModule_IsInTheErasePlan()
    {
        var left = new List<string>();
        foreach (var (context, model) in Models())
        {
            var planned = OwnedDataEraser.Plan(model, OwnerKind.Person).Select(s => s.Entity).ToHashSet();
            left.AddRange(model.GetEntityTypes()
                .Where(e => e.BaseType is null && !e.IsOwned() && e.GetTableName() is not null)
                .Where(e => typeof(IPlatformOwned).IsAssignableFrom(e.ClrType))
                .Where(e => !planned.Contains(e) && !OwnedDataEraser.IsRetained(e))
                .Select(e => $"{context.Name}: {e.ClrType.Name}"));
        }

        Assert.True(left.Count == 0, "person-owned tables the purge would leave behind:\n  " + string.Join("\n  ", left));
    }

    [Fact]
    public void TheCensusCanFail_ATableTheEraserCannotReachIsReported()
    {
        // The control: a model whose owned type maps no tenant column of the names the eraser looks for is left out of the plan, and the walk above reports it by exactly this rule.
        var left = new List<string>();
        using var db = new ControlContext(new DbContextOptionsBuilder<ControlContext>().UseNpgsql("Host=unused;Database=unused").Options);
        var planned = OwnedDataEraser.Plan(db.Model, OwnerKind.Tenant).Select(s => s.Entity).ToHashSet();
        left.AddRange(db.Model.GetEntityTypes().Where(e => typeof(ITenantOwned).IsAssignableFrom(e.ClrType) && !planned.Contains(e)).Select(e => e.ClrType.Name));

        Assert.Equal(["MisnamedOwner"], left);
    }

    internal sealed class MisnamedOwner : ITenantOwned
    {
        public Guid Id { get; set; }
        public TenantId TenantId { get; set; }
        public Guid Elsewhere { get; set; }
    }

    internal sealed class ControlContext(DbContextOptions<ControlContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder b) =>
            b.Entity<MisnamedOwner>(e =>
            {
                e.HasKey(x => x.Id);
                e.Ignore(x => x.TenantId);
            });
    }
}

// The plan is SQL generated from the model; a column or a table name that does not exist in the real schema would only show when the purge ran on the stand. So every module database is migrated
// on a real Postgres and both plans are run with an id nothing owns: each DELETE must be valid against the real tables, and must remove nothing.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001", Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class OwnedDataEraserRealSchemaTests : IAsyncLifetime
{
    private readonly FlowOS.Tests.TestKit.SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_erase_schema_" + Guid.NewGuid().ToString("N");

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task EveryModulesErasePlan_RunsAgainstItsRealSchema_AndRemovesNothingForAnIdNobodyOwns()
    {
        var connection = _postgres.GetConnectionString(_databaseName);
        var contexts = new List<DbContext>();
        try
        {
            foreach (var type in StandGenerationPurge.ModuleContexts().Where(t => t.GetConstructors().Any(c => c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType == typeof(DbContextOptions<>).MakeGenericType(t))))
            {
                var optionsType = typeof(DbContextOptions<>).MakeGenericType(type);
                var builder = (DbContextOptionsBuilder)Activator.CreateInstance(typeof(DbContextOptionsBuilder<>).MakeGenericType(type))!;
                builder.UseNpgsql(connection, o => o.MigrationsHistoryTable("__EFMigrationsHistory", type.Name.Replace("DbContext", string.Empty, StringComparison.Ordinal).ToLowerInvariant() + "_history"));
                contexts.Add((DbContext)type.GetConstructors().First(c => c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType == optionsType).Invoke([builder.Options]));
            }

            // Every module first: the outbox table is created by one module's migration and mapped by all of them, so a plan run right after its own migration can meet a table not yet there.
            foreach (var db in contexts.Where(c => c.Database.GetMigrations().Any())) // EF 11 throws for a context with none (#11153)
                await db.Database.MigrateAsync();

            var failures = new List<string>();
            var nobody = Guid.NewGuid();
            foreach (var db in contexts)
            {
                try
                {
                    var removed = await OwnedDataEraser.EraseAsync(db, OwnerKind.Tenant, nobody, CancellationToken.None)
                                + await OwnedDataEraser.EraseAsync(db, OwnerKind.Person, nobody, CancellationToken.None);
                    Assert.Equal(0, removed);
                }
                catch (Exception e)
                {
                    failures.Add($"{db.GetType().Name}: {e.GetType().Name}: {e.Message.Split('\n')[0]}");
                }
            }

            Assert.True(failures.Count == 0, "erase plans that do not run against the real schema:\n  " + string.Join("\n  ", failures));
            Assert.True(contexts.Count >= 20, "ran " + contexts.Count);
        }
        finally
        {
            foreach (var db in contexts)
                await db.DisposeAsync();
        }
    }

    // #12864 — the first erase of a person who owned a trust ledger threw «trust_ledger_entries is append-only» and rolled the whole account back, on every run, so nothing was ever purged. The plan on an empty
    // schema above cannot see a trigger that only fires on a row: this one has a ledger with an entry.
    [Fact]
    public async Task ErasingAPersonWhoOwnsATrustLedger_LeavesTheLedgerAndDoesNotThrow()
    {
        var connection = _postgres.GetConnectionString(_databaseName);
        await using var db = new FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext(
            new DbContextOptionsBuilder<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>().UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();

        var actor = new PlatformActorId(Guid.NewGuid());
        var signaller = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));
        var ledger = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustLedger.Open(actor);
        ledger.AppendActEntry(
            FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustActType.KnowledgeStrengthened,
            new FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustDelta(1m),
            FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustMultiplier.Neutral(),
            signaller,
            [signaller, FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()))],
            new FlowOS.Modules.Practitioner.Domain.TrustLedger.WeightConfigVersion("neutral-v1"));
        db.Add(ledger);
        await db.SaveChangesAsync();

        await OwnedDataEraser.EraseAsync(db, OwnerKind.Person, actor.Value, CancellationToken.None);

        Assert.Equal(1, await db.Set<FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustLedger>().AsNoTracking().CountAsync(l => l.ActorId == actor));
    }
}

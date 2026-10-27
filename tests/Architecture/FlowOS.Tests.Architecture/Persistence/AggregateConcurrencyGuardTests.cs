using FlowOS.Tests.Architecture.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace FlowOS.Tests.Architecture.Persistence;

// ADR-0029 / DEC-383, decision 6. An aggregate that is loaded, mutated and saved can be loaded by two writers at once, and the
// loser's save then overwrites the winner's with no error (membership visit count, #8798; occurrence seal, #8652). The ADR picks the
// mechanism per kind of invariant; this guard makes the choice visible and stops the set of unprotected aggregates from growing.
//
// What it can see is the EF model, built offline (no connection): an aggregate root (IsMutableAggregate) is PROTECTED when the model gives
// it a concurrency token (the xmin row version, ADR-0029). An aggregate with no token is listed in AggregateConcurrencyBaseline.txt: the
// list is a ratchet, so it may only SHRINK — a new unprotected aggregate fails here, and an aggregate that gained a token must leave the list. Being on the list is not a finding that
// the aggregate is unsafe: many are held by a unique index, an advisory lock, or are written by one actor only. It records that nobody
// has had to say which. To add one, give it a row version or a named constraint/lock, and say which in the baseline's comment.
public sealed class AggregateConcurrencyGuardTests
{
    private const string BaselineFile = "AggregateConcurrencyBaseline.txt";

    [Fact]
    public void TheModelWalk_FindsTheKnownProtectedAndUnprotectedAggregates()
    {
        var roots = AggregateRoots();

        Assert.True(roots.Count > 40, $"found only {roots.Count} aggregate roots — the walk is not walking");
        Assert.Contains(roots, r => r.Name == "ActOccurrence" && r.Protected);
        Assert.Contains(roots, r => r.Name == "Membership" && r.Protected);
        Assert.Contains(roots, r => r.Name == "ScheduleSlot" && !r.Protected);

        // The entities that raise no events and change state (#8833): the SMS code is protected since #8829, the calendar sync record is not.
        Assert.Contains(roots, r => r.Name == "PhoneVerificationCode" && r.Protected);
        Assert.Contains(roots, r => r.Name == "TenantCalendarSyncRecord" && !r.Protected);

        // The shared plumbing is out, and so is a row that is written once.
        Assert.DoesNotContain(roots, r => r.Name is "OutboxMessage" or "PersonalDataRecord" or "PersonalDataErasure");
        Assert.DoesNotContain(roots, r => r.Name == "OperatorAuditEntry");
    }

    [Fact]
    public void NoAggregateGainsAnUnprotectedStatus_AndNoProtectedOneStaysOnTheList()
    {
        var baseline = ReadBaseline();
        var roots = AggregateRoots();

        var unprotected = roots.Where(r => !r.Protected).Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        var added = unprotected.Except(baseline.Keys).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var stale = baseline.Keys.Where(k => !unprotected.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

        Assert.True(
            added.Count == 0,
            "These aggregates are persisted, loaded and saved, and have no concurrency token (ADR-0029): "
            + string.Join(", ", added)
            + ". Give each a row version (Property<uint>(\"Version\").HasColumnName(\"xmin\").IsRowVersion()) with the shared retry, or — if a "
            + $"unique index / exclusion constraint / advisory lock already holds its invariant — add it to {BaselineFile} and name that mechanism.");

        Assert.True(
            stale.Count == 0,
            $"These are listed in {BaselineFile} but are protected now or no longer exist: " + string.Join(", ", stale)
            + ". Remove them — the list may only shrink.");
    }

    // An aggregate root is a persisted entity that is loaded, mutated and saved. Two signs of that, either is enough:
    //  - a public DomainEvents collection (the project's own convention for an aggregate that raises events);
    //  - a public instance method of its own that is not a property accessor — an entity that changes state through behaviour but raises
    //    no event is invisible to the first sign (measured 2026-10-27: 13 of them, #8833; one, the SMS code's attempt counter, was
    //    bypassable by parallel requests, #8829). A row written once and never changed has no such method.
    // Out: types that are not an aggregate of any module — the outbox message (claimed by FOR UPDATE SKIP LOCKED, its own mechanism) and the
    // privacy erasure records are ONE definition mapped into every context — and anything outside the FlowOS assemblies (ASP.NET Identity).
    private static bool IsMutableAggregate(Type clr)
    {
        if (clr.Assembly.GetName().Name?.StartsWith("FlowOS.", StringComparison.Ordinal) != true
            || clr.Namespace is "FlowOS.BuildingBlocks.Infrastructure.Outbox" or "FlowOS.BuildingBlocks.Infrastructure.Privacy")
            return false;

        if (clr.GetProperty("DomainEvents") is not null)
            return true;

        return clr.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Any(m => !m.IsSpecialName);
    }

    private sealed record Root(string Context, string Name, bool Protected)
    {
        public string Key => $"{Context}.{Name}";
    }

    private static List<Root> AggregateRoots()
    {
        var roots = new List<Root>();

        var contexts = ScopeMemberScan.FlowOsAssemblies
            .SelectMany(a => { try { return a.GetTypes(); } catch { return []; } })
            .Where(t => t is { IsAbstract: false, IsGenericTypeDefinition: false } && t.IsSubclassOf(typeof(DbContext)))
            .OrderBy(t => t.FullName, StringComparer.Ordinal);

        var unbuildable = new List<string>();

        foreach (var contextType in contexts)
        {
            var optionsType = typeof(DbContextOptions<>).MakeGenericType(contextType);
            var constructor = contextType.GetConstructor([optionsType]);
            if (constructor is null)
            {
                unbuildable.Add(contextType.Name);
                continue;
            }

            // Enough of a connection string for the Npgsql provider to build a model and no more: it is never opened.
            var builder = (DbContextOptionsBuilder)Activator.CreateInstance(typeof(DbContextOptionsBuilder<>).MakeGenericType(contextType))!;
            builder.UseNpgsql("Host=model-only");

            using var context = (DbContext)constructor.Invoke([builder.Options]);
            foreach (var entity in context.GetService<IDesignTimeModel>().Model.GetEntityTypes())
            {
                if (entity.IsOwned() || !IsMutableAggregate(entity.ClrType))
                    continue;

                roots.Add(new Root(contextType.Name, entity.ClrType.Name, entity.GetProperties().Any(p => p.IsConcurrencyToken)));
            }
        }

        Assert.True(unbuildable.Count == 0, "These DbContexts have no constructor taking only their options, so their model was not read: "
                                            + string.Join(", ", unbuildable));
        return roots;
    }

    private static Dictionary<string, string> ReadBaseline()
    {
        var path = Path.Combine(AppContext.BaseDirectory, BaselineFile);
        if (!File.Exists(path))
            path = Path.Combine(FindRepoRoot(), "tests/Architecture/FlowOS.Tests.Architecture", BaselineFile);

        return File.ReadAllLines(path)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t', 2))
            .ToDictionary(p => p[0], p => p.Length > 1 ? p[1] : string.Empty, StringComparer.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}

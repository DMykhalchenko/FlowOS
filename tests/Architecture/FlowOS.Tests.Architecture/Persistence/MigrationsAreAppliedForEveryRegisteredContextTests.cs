using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FlowOS.Tests.Architecture.Persistence;

/// <summary>
/// #3837 — every <see cref="DbContext"/> that HAS migrations must have them applied at startup.
///
/// <para>The startup migration block in <c>Program.cs</c> is a hand-maintained list of
/// <c>GetRequiredService&lt;X&gt;().Database.MigrateAsync()</c> calls. <c>MessengerDbContext</c> was never
/// added to it. Its <c>InitialSchema</c> migration was written on 2026-08-06 (#3718) and simply had no
/// caller, so <c>messenger.*</c> was created on no environment — and NOTHING said so: a migration that is
/// never applied throws nowhere, fails no test, and leaves no trace. It surfaced five days later as a
/// P1 (Npgsql 42P01) the moment #3708 put an unconditional Messenger row in the settings component every
/// account opens.</para>
///
/// <para><b>The list is the defect, not the missing line.</b> Fixing only the line leaves the next module
/// to repeat it, discovered the same way — in production, by a user. So this asserts the RULE.</para>
///
/// <para><b>Why "has migrations" and not an allowlist of names:</b> <c>OutboxDbContext</c> legitimately
/// belongs to no migration of its own — <c>outbox_messages</c> is created by <c>PlatformDbContext</c>'s
/// <c>AddDomainEventOutbox</c> and this context only reads it. A name-based exclusion would have to be
/// maintained by hand, which is the very thing that failed here. Deriving the question from whether the
/// context owns migrations needs no maintenance, and the day someone gives that context migrations of its
/// own, this test starts demanding the call.</para>
/// </summary>
public sealed class MigrationsAreAppliedForEveryRegisteredContextTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    [Fact]
    public void EveryContextWithMigrations_IsMigratedAtStartup()
    {
        var program = ProgramWithoutComments();

        var missing = ContextsOwningMigrations()
            .Where(context => !Regex.IsMatch(
                program,
                @"GetRequiredService<" + context.Name + @">\(\)\s*\.Database\s*\.MigrateAsync\(\)"))
            .Select(c => c.Name)
            .OrderBy(n => n)
            .ToList();

        Assert.True(
            missing.Count == 0,
            $"These DbContexts own migrations that Program.cs never applies: {string.Join(", ", missing)}. "
            + "A migration with no caller creates nothing, throws nowhere and fails no test — it surfaces "
            + "as a 42P01 in production the first time someone opens the screen that needs the table (#3837).");
    }

    // The control, and it is the whole test's licence to be believed: if the reflection walk finds nothing,
    // the assertion above passes vacuously and would keep passing through exactly the defect it exists for.
    // Named contexts are asserted rather than a bare count, so a walk that found some OTHER assembly's
    // types could not satisfy it either.
    [Fact]
    public void TheReflectionWalk_FindsTheKnownContexts()
    {
        var names = ContextsOwningMigrations().Select(c => c.Name).ToList();

        Assert.Contains("PlatformDbContext", names);
        Assert.Contains("BookingDbContext", names);
        Assert.Contains("PaymentsDbContext", names);
        Assert.Contains("MessengerDbContext", names);

        // The negative half. OutboxDbContext is a real, registered context that owns no migrations —
        // PlatformDbContext's AddDomainEventOutbox creates outbox_messages and this one only reads it. It
        // must stay OUT, or the rule above would demand a MigrateAsync that has nothing to apply.
        Assert.DoesNotContain("OutboxDbContext", names);
    }

    /// <summary>
    /// Every <see cref="DbContext"/> type that some <see cref="Migration"/> in the same assembly declares
    /// itself to belong to (EF stamps <see cref="DbContextAttribute"/> on every generated migration).
    /// </summary>
    private static IReadOnlyList<Type> ContextsOwningMigrations()
    {
        var contexts = new HashSet<Type>();

        foreach (var assembly in FlowOSAssemblies())
        {
            foreach (var type in Types(assembly))
            {
                if (!type.IsSubclassOf(typeof(Migration)))
                    continue;

                var owner = type.GetCustomAttribute<DbContextAttribute>()?.ContextType;
                if (owner is not null)
                    contexts.Add(owner);
            }
        }

        return [.. contexts];
    }

    // Walk the reference graph from the Web assembly rather than AppDomain.CurrentDomain.GetAssemblies():
    // the CLR loads assemblies lazily, so the latter returns whatever this test happened to touch first —
    // a walk that silently finds fewer contexts than exist is the failure mode this whole file guards.
    private static IReadOnlyList<Assembly> FlowOSAssemblies()
    {
        var web = typeof(FlowOS.Web.Components.App).Assembly;
        var seen = new Dictionary<string, Assembly> { [web.GetName().Name!] = web };
        var queue = new Queue<Assembly>([web]);

        while (queue.Count > 0)
        {
            foreach (var reference in queue.Dequeue().GetReferencedAssemblies())
            {
                if (reference.Name is null || !reference.Name.StartsWith("FlowOS.", StringComparison.Ordinal))
                    continue;

                if (seen.ContainsKey(reference.Name))
                    continue;

                var loaded = Assembly.Load(reference);
                seen[reference.Name] = loaded;
                queue.Enqueue(loaded);
            }
        }

        return [.. seen.Values];
    }

    private static IEnumerable<Type> Types(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            return e.Types.Where(t => t is not null)!;
        }
    }

    /// <summary>
    /// Program.cs with comments removed. A COMMENTED-OUT MigrateAsync is not a call, and a regex over raw
    /// text cannot tell the difference — the mistake that left a sibling guard green through its own
    /// mutation check (#3830). Cutting at <c>//</c> can only hide a real call, never invent one.
    /// </summary>
    private static string ProgramWithoutComments()
    {
        var source = Regex.Replace(File.ReadAllText(ProgramFile), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        return string.Join('\n', source.Split('\n').Select(line =>
        {
            var comment = line.IndexOf("//", StringComparison.Ordinal);
            return comment < 0 ? line : line[..comment];
        }));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}

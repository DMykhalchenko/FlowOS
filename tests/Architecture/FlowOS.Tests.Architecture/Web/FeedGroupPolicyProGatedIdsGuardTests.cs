using System.Reflection;
using System.Text.RegularExpressions;
using FlowOS.Web.Feed;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #4325/#4329 review finding (Zenbook) — <c>FeedGroupPolicy.ProGatedIds</c> is a second copy of the rule
/// whose original is the <c>isProSubject</c> guard on <c>DefaultActiveFeedStore.GetGroupsAsync</c>'s switch.
/// The unit test that was meant to keep them in sync
/// (<c>FeedGroupPolicyTests.ProGatedIds_NamesExactlyTheThreeStoreGatedCells</c>) built its expected set from
/// the same three literals as <c>ProGatedIds</c> itself and never read the store — a fourth Pro-gated cell
/// would stay green there while the <c>?group=</c> redirect fallback (#4325) silently stopped recognising it
/// as "gated" and fell through to the ring default instead.
///
/// This guard reads <c>DefaultActiveFeedStore.cs</c>'s source, extracts every
/// <c>case FeedRole.X when tenantId.HasValue &amp;&amp; isProSubject:</c> site, maps each <c>FeedRole</c> name to
/// its <c>FeedGroupPolicy</c> id constant by naming convention (<c>X</c> → <c>XId</c>), and compares that set
/// against <c>ProGatedIds</c> — the same read-the-source-not-the-copy shape as
/// <see cref="SeedMediaUrlShapeGuardTests"/>.
/// </summary>
public sealed class FeedGroupPolicyProGatedIdsGuardTests
{
    private static readonly string StorePath = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Feed", "DefaultActiveFeedStore.cs");

    // `case FeedRole.Achievements when tenantId.HasValue && isProSubject:` — the exact shape the store
    // uses for a Pro-gated cell. Deliberately does NOT match the `!isProSubject` case (#3183's ProUpgrade
    // cell is the inverse gate, not a Pro-gated one) or a case with no isProSubject guard at all.
    private static readonly Regex ProGatedCase = new(
        @"case\s+FeedRole\.(?<role>\w+)\s+when\s+tenantId\.HasValue\s*&&\s*isProSubject\s*:",
        RegexOptions.Compiled);

    [Fact]
    public void ProGatedIds_MatchesEveryIsProSubjectGatedCaseInTheStore()
    {
        var source = File.ReadAllText(StorePath);
        var roleNames = ProGatedCase.Matches(source).Select(m => m.Groups["role"].Value).ToHashSet();

        Assert.NotEmpty(roleNames);

        var idFieldsByName = typeof(FeedGroupPolicy)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string) && f.Name.EndsWith("Id", StringComparison.Ordinal))
            .ToDictionary(f => f.Name[..^"Id".Length], f => (string)f.GetRawConstantValue()!);

        var expected = new HashSet<string>();
        foreach (var role in roleNames)
        {
            Assert.True(idFieldsByName.TryGetValue(role, out var id),
                $"DefaultActiveFeedStore gates FeedRole.{role} on isProSubject, but FeedGroupPolicy has no "
                + $"matching `{role}Id` constant to name it by. Either the naming convention broke or this "
                + "guard needs a manual mapping entry.");
            expected.Add(id!);
        }

        Assert.Equal(expected, FeedGroupPolicy.ProGatedIds);
    }

    // Same reach-check discipline as SeedMediaUrlShapeGuardTests.TheGuard_StillMatchesTheRealSeederUploads:
    // if the store's switch changes shape (e.g. reformatted, or the guard clause reworded), the assertion
    // above would start comparing two empty sets and pass vacuously — green because it saw nothing, which
    // reads identically to green because everything matched.
    [Fact]
    public void TheGuard_StillMatchesTheRealStoreCases()
    {
        var source = File.ReadAllText(StorePath);
        var count = ProGatedCase.Matches(source).Count;

        Assert.True(count >= 1,
            $"Expected at least the known Pro-gated «Замовлення» case (Products retired as a feed cell by "
            + $"#6956 → the shop settings category; Achievements hidden until #6274, #6945) in "
            + $"DefaultActiveFeedStore.GetGroupsAsync, found {count}. Either the store's switch changed "
            + "shape (update the pattern) or this guard has gone blind.");
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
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

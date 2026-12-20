using FlowOS.Tests.Architecture.Web;
using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// #12190 (DEC-432, DEC-133). Since DEC-432 an account key may be a phone, a confirmed e-mail or `tg-<id>`, and the doors that read the key or
// the sign-in claims as a contact or a name shipped the key where a contact or a name belonged: a booking sent `tg-…` to the CRM as an e-mail
// (#12166), a studio was named «+380…». A door reads an account through FlowOS.Web.Account.AccountIdentity / IAccountIdentityReader instead.
//
// A ratchet, like WallClockReadGuardTests: AccountIdentityReadAllowlist.txt holds how many direct reads each file has now, and why —
// `door` (a contact or a name taken from the key; moved to the source by a later layer of #12190) or `plumbing` (the key IS the subject:
// sign-in, key change, an external provider's own claims, a rate-limit partition, the person's own data export). A file may not gain a read,
// a new file may not start with one, and a file that lost some must say so. To lower the counts after a cleanup:
//   FLOWOS_UPDATE_IDENTITY_ALLOWLIST=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter AccountIdentityRead
// The update never raises a count or adds a file: that is a decision for review, by editing the file by hand with its reason.
public sealed class AccountIdentityReadGuardTests
{
    private const string AllowlistFile = "AccountIdentityReadAllowlist.txt";
    private const string UpdateVariable = "FLOWOS_UPDATE_IDENTITY_ALLOWLIST";
    private static readonly string[] Reasons = ["door", "plumbing"];

    private static readonly string RepoRoot = FindRepoRoot();

    // The key (`ClaimTypes.Name`, `Identity.Name`, `UserName`) and the contact claims. `NameIdentifier` and `NormalizedUserName` are not matched.
    private static readonly Regex DirectRead = new(
        @"ClaimTypes\s*\.\s*(Name|Email|MobilePhone)\b|\bIdentity\s*\??\s*\.\s*Name\b|\.\s*UserName\b|FindFirst(Value)?\(\s*""(email|phone_number)""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Scope = new(@"^src/.*\.(cs|razor)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Skip = new(@"/(bin|obj|Migrations)/", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [Fact]
    public void NoFileGainsADirectReadOfTheKeyOrAContactClaim()
    {
        var allowlist = ReadAllowlist();
        var current = Measure(RepoRoot);

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            var raised = current.Where(kv => kv.Value > (allowlist.TryGetValue(kv.Key, out var a) ? a.Count : 0)).Select(kv => kv.Key).ToList();
            Assert.True(
                raised.Count == 0,
                $"[IDENT-001] {UpdateVariable}=1 only lowers the allowlist. These files gained reads — read the account through IAccountIdentityReader, "
                + "or, if the key is the subject, add the file by hand with its reason:\n  " + string.Join("\n  ", raised));
            File.WriteAllText(AllowlistPath(), Render(current, allowlist), new UTF8Encoding(false));
            return;
        }

        var gained = current
            .Where(kv => kv.Value > (allowlist.TryGetValue(kv.Key, out var a) ? a.Count : 0))
            .Select(kv => $"{kv.Key}: {(allowlist.TryGetValue(kv.Key, out var a) ? a.Count : 0)} -> {kv.Value}")
            .ToList();

        Assert.True(
            gained.Count == 0,
            "[IDENT-001] These files read the account key (ClaimTypes.Name, Identity.Name, UserName) or a contact claim directly, more than "
            + "AccountIdentityReadAllowlist.txt allows. Since DEC-432 the key may be a phone, an e-mail or tg-<id>, so it is neither a contact "
            + "nor a name:\n  " + string.Join("\n  ", gained)
            + "\nRemediation: read the contact and the name through FlowOS.Web.Account.IAccountIdentityReader (AccountIdentity); with no name, "
            + "show Account.Unnamed («Без імені»).");
    }

    [Fact]
    public void TheAllowlistIsLoweredWhenAFileLosesReads()
    {
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1") return;

        var current = Measure(RepoRoot);
        var stale = ReadAllowlist()
            .Where(kv => current.GetValueOrDefault(kv.Key) < kv.Value.Count)
            .Select(kv => $"{kv.Key}: allowlist {kv.Value.Count}, now {current.GetValueOrDefault(kv.Key)}")
            .ToList();

        Assert.True(
            stale.Count == 0,
            $"[IDENT-002] The allowlist is higher than the code — lower it so the room is not spent on a new read elsewhere: {UpdateVariable}=1 "
            + "dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter AccountIdentityRead\n  " + string.Join("\n  ", stale));
    }

    [Fact]
    public void EveryAllowedFileSaysWhyTheKeyIsReadThere()
    {
        var unexplained = ReadAllowlist().Where(kv => !Reasons.Contains(kv.Value.Reason)).Select(kv => $"{kv.Key}: '{kv.Value.Reason}'").ToList();

        Assert.True(
            unexplained.Count == 0,
            $"[IDENT-003] Each allowed file names its reason, one of {string.Join(", ", Reasons)}:\n  " + string.Join("\n  ", unexplained));
    }

    // A guard that can only pass has not been shown to answer "no".
    [Theory]
    [InlineData("var email = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue(ClaimTypes.Name);", 2)]
    [InlineData("var who = state.User.Identity?.Name ?? \"admin\";", 1)]
    [InlineData("var who = state.User.Identity.Name;", 1)]
    [InlineData("var key = user.UserName ?? string.Empty;", 1)]
    [InlineData("var e = principal.FindFirstValue(\"email\");", 1)]
    [InlineData("var p = principal.FindFirst(ClaimTypes.MobilePhone);", 1)]
    [InlineData("var id = user.FindFirstValue(ClaimTypes.NameIdentifier);", 0)]
    [InlineData("var n = user.NormalizedUserName;", 0)]
    [InlineData("var n = profile.DisplayName;", 0)]
    [InlineData("// user.UserName in a comment", 0)]
    public void TheDetectorCountsADirectReadAndNothingElse(string source, int expected) =>
        Assert.Equal(expected, CountReads(source));

    [Fact]
    public void ThePlantedOffenderIsMeasured()
    {
        var root = Path.Combine(Path.GetTempPath(), "identity-read-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "src", "Migrations"));
        try
        {
            File.WriteAllText(Path.Combine(root, "src", "Planted.razor"), "var email = auth.User.FindFirst(ClaimTypes.Name)?.Value;");
            File.WriteAllText(Path.Combine(root, "src", "Migrations", "Snapshot.cs"), "b.Property<string>(\"UserName\"); x.UserName = 1;");

            var measured = Measure(root);

            Assert.Equal(1, measured["src/Planted.razor"]);
            Assert.False(measured.ContainsKey("src/Migrations/Snapshot.cs"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TheTreeIsActuallyWalked()
    {
        var current = Measure(RepoRoot);

        // A count floor would go red as the allowlist shrinks (it reached 9 files in #12190 layer 5); a file that must always read the key
        // (the sign-in endpoints) proves the walk reached src/Web and the pattern still matches.
        Assert.True(current.TryGetValue("src/Web/FlowOS.Web/Account/AccountEndpoints.cs", out var reads) && reads > 0,
            $"[IDENT-004] The sign-in endpoints were not found with a direct read ({current.Count} files found) — the walk is broken.");
    }

    private static int CountReads(string source) =>
        source
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            .Sum(line => DirectRead.Matches(line).Count);

    private static SortedDictionary<string, int> Measure(string repoRoot)
    {
        var result = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var src = Path.Combine(repoRoot, "src");
        if (!Directory.Exists(src)) return result;

        foreach (var path in WebSources.Enumerate(src, "*", SearchOption.AllDirectories))
        {
            var relative = WebSources.Relative(repoRoot, path).Replace('\\', '/');
            if (!Scope.IsMatch(relative) || Skip.IsMatch(relative)) continue;

            var count = CountReads(File.ReadAllText(path));
            if (count > 0) result[relative] = count;
        }

        return result;
    }

    private static string AllowlistPath() =>
        Path.Combine(RepoRoot, "tests", "Architecture", "FlowOS.Tests.Architecture", AllowlistFile);

    private static Dictionary<string, (int Count, string Reason)> ReadAllowlist() =>
        File.ReadAllLines(AllowlistPath())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t'))
            .ToDictionary(
                p => p[0],
                p => (int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), p.Length > 2 ? p[2] : string.Empty),
                StringComparer.Ordinal);

    private static string Render(SortedDictionary<string, int> counts, Dictionary<string, (int Count, string Reason)> allowlist)
    {
        var sb = new StringBuilder();
        sb.Append("# Direct reads of the account key or a contact claim per file — a ratchet, see AccountIdentityReadGuardTests (#12190).\n");
        sb.Append("# path<TAB>count<TAB>reason (door | plumbing). Only ever lowered; regenerate with FLOWOS_UPDATE_IDENTITY_ALLOWLIST=1.\n");
        foreach (var (path, count) in counts)
        {
            sb.Append(path).Append('\t').Append(count.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\t')
                .Append(allowlist.TryGetValue(path, out var a) ? a.Reason : string.Empty).Append('\n');
        }

        return sb.ToString();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}

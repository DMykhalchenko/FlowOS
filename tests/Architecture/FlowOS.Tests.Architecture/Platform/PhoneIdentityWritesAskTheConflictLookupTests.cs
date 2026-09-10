// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// FlowOS#5556. The rule this guard enforces is stated once, where it belongs — in
/// <c>AccountPhoneConflictLookup</c>'s own remarks. Here is only the enforcement: a door that writes a
/// phone identity must ask that lookup FIRST.
///
/// <para>It exists because the same miss was found three times — #5403 (create path), #5520
/// (<c>ActorPhoneVerification.ConfirmAsync</c>), #5552 (the post-OAuth interstitial) — and never once by
/// a failing test. Each was caught by a person reading neighbouring code, and two of the three were
/// written AFTER the lookup's remarks already described the miss in detail. A rule stated in prose next
/// to the correct answer did not stop the fourth door from being written wrong.</para>
///
/// <para>Every miss has one shape: the door asks <c>UserManager.FindByNameAsync(phoneKey)</c>, which
/// sees only accounts KEYED by the number. An account created before #5135 keeps an email-shaped
/// <c>UserName</c> while holding that number in <c>PhoneNumber</c>, so it is invisible there — and the
/// door then confirms the number onto, or creates, a second holder. That is the DEC-116/DEC-117 split
/// production actually carried (flowos-ops#1984).</para>
///
/// <para>Read at SOURCE level, deliberately, and not by reflecting over compiled IL: every door here is
/// <c>async</c>, so each one's body is a compiler-generated state machine and a call from it is not a
/// call from the method that declares it. An existing guard in this repo was found blind to exactly
/// that. The instrument is shown able to answer "no" by
/// <see cref="TheScanner_FindsAWriteThatSkipsTheLookup"/>, which feeds it a door that IS wrong.</para>
///
/// <para>Matched on the WRITE — <c>PhoneNumberConfirmed = true</c>, <c>CreatePlatformUser</c>,
/// <c>CreateTenantUser</c> — never on a handler's name, which drifts the first time a door is renamed.
/// Both factories key the new account by the phone (<c>UserName = phone.Value</c>), so every call to
/// either one creates a phone-keyed account; there is no narrower subset to match.</para>
/// </summary>
public sealed class PhoneIdentityWritesAskTheConflictLookupTests
{
    private const string Lookup = "AccountPhoneConflictLookup";

    /// The write, not the writer. `PhoneNumberConfirmed = true` is the confirmation half;
    /// CreatePlatformUser/CreateTenantUser are the creation half — both factories key the account by
    /// the number, so either call is a phone-keyed account coming into existence.
    private static readonly Regex PhoneIdentityWrite = new(
        @"\bPhoneNumberConfirmed\s*=\s*true|\bCreate(Platform|Tenant)User\s*\(",
        RegexOptions.Compiled);

    /// Where the two factories are DECLARED. A declaration is not a door — it is the shape every door
    /// uses — and the object initialisers inside it name the very properties this guard matches.
    private const string FactoryDeclarationFile =
        "src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs";

    /// <summary>
    /// Whole trees whose writes are exempt, each with the reason. Kept narrow on purpose: an exemption
    /// here is not "this path is trusted", it is "this path invents its own numbers", and
    /// <see cref="EveryExemptWrite_BuildsItsNumberFromSeedPhones"/> holds each one to exactly that.
    /// </summary>
    private static readonly (string PathPrefix, string Reason)[] ExemptPaths =
    {
        ("src/Web/FlowOS.Web/Seeding/",
            "Demo/reference scenarios. Every account here is keyed by SeedPhones.For(email) — a number "
            + "derived from a fixture address, not one a person proved at a door — so there is no real "
            + "holder for a conflict lookup to find. Seeding is hard-disabled on production."),

        ("src/Web/FlowOS.Web/Account/DevAdminSeeder.cs",
            "The local development admin, keyed by SeedPhones.For(email) for the same reason as the "
            + "scenarios above. Never runs on staging or production."),
    };

    /// <summary>
    /// Individual writes that are exempt, addressed by file and by the write's own TEXT plus how many
    /// times it occurs — never by line number, which is not a property of the code it points at
    /// (#5207 reddened main that way). Adding an entry is a deliberate decision that this write needs
    /// no lookup; it is not a place to silence this test.
    /// </summary>
    private static readonly (string File, string Write, int Occurrences, string Reason)[] DeclaredExceptions =
    {
        ("src/Modules/Platform/FlowOS.Modules.Platform.Infrastructure/Identity/AccountPhoneConfirmationService.cs",
            "user.PhoneNumberConfirmed = true;", 1,
            "KNOWN GAP, tracked as FlowOS#5557 — not a clean exemption. This service resolves the account "
            + "BY the number (FindByNameAsync) and flips Confirmed on it, so it can manufacture the very "
            + "confirmed split the doors refuse. Its one caller chain — VerifyPhoneVerificationCodeCommand, "
            + "reached from HandleForgotPasswordPhoneConfirm and HandleCompletePhoneSignupConfirm — asks the "
            + "lookup, but AFTER this write, which is why the callers can refuse the sign-in and still leave "
            + "the split behind. Moving the question into this service is #5557's scope, not #5556's; the "
            + "entry exists so the gap is declared rather than silent."),
    };

    /// <summary>
    /// The rule. A phone-identity write must be preceded, in its own member, by the canonical lookup.
    /// </summary>
    /// <remarks>
    /// Scoped to the enclosing MEMBER, not the file: two doors share AccountEndpoints.cs, and a lookup
    /// in one is no protection for the other — which is exactly how #5552 read as guarded to the author
    /// of its own PR body. Ordered, not merely present: a lookup that runs after the write can refuse
    /// what follows but cannot un-write it.
    /// </remarks>
    [Fact]
    public void EveryPhoneIdentityWrite_AsksTheCanonicalLookupFirst()
    {
        var violations = new List<string>();

        foreach (var (relative, source) in ScannedSources())
        {
            foreach (var write in WritesIn(source))
            {
                if (IsExempt(relative, source, write))
                    continue;

                var member = EnclosingMember(source, write.Index);
                var lookup = member.Body.IndexOf(Lookup, StringComparison.Ordinal);
                var writeInMember = write.Index - member.BodyStart;

                if (lookup >= 0 && lookup < writeInMember)
                    continue;

                var why = lookup < 0
                    ? $"never asks {Lookup}"
                    : $"asks {Lookup} only AFTER the write";

                violations.Add($"{relative}:{LineOf(source, write.Index)} in {member.Name}: "
                    + $"`{write.Text}` — the member {why}.");
            }
        }

        Assert.True(violations.Count == 0,
            $"A door writes a phone identity without first asking {Lookup}. That lookup is the one "
            + "definition of \"somebody already holds this number\", and it is the only one that can see "
            + "a holder whose UserName is an email (pre-#5135) or whose number is stored in a local "
            + "spelling. FindByNameAsync answers a narrower question and a miss there is "
            + "indistinguishable from \"nobody holds this number\" — see AccountPhoneConflictLookup's "
            + "remarks for what that costs. Ask it, or declare the exemption with its reason. Found:\n"
            + string.Join('\n', violations));
    }

    /// <summary>
    /// The instrument shown able to answer NO. Every assertion above is an ABSENCE of findings, which
    /// is what a scanner that reads nothing, splits members wrongly, or matches no write also produces —
    /// so this feeds it a door that IS wrong and requires it to be named.
    /// </summary>
    /// <remarks>
    /// The fixture is the real shape of all three misses: the door asks FindByNameAsync, which cannot
    /// see an email-keyed holder, and writes anyway. The third case pins ORDER specifically, because a
    /// present-but-late lookup is the one failure a "does the member mention it" check would pass.
    /// </remarks>
    [Theory]
    [InlineData(@"
public sealed class Door
{
    public async Task<bool> ConfirmAsync(Guid actorId, string phone)
    {
        var user = await _userManager.FindByNameAsync(phone);
        user.PhoneNumberConfirmed = true;
        return true;
    }
}", "never asks")]
    [InlineData(@"
public sealed class Door
{
    public async Task<bool> SignUpAsync(AccountPhoneKey phone)
    {
        var user = FlowOSUser.CreatePlatformUser(phone);
        await _userManager.CreateAsync(user);
        return true;
    }
}", "never asks")]
    [InlineData(@"
public sealed class Door
{
    public async Task<bool> ConfirmAsync(Guid actorId, AccountPhoneKey phone)
    {
        user.PhoneNumberConfirmed = true;
        var late = await AccountPhoneConflictLookup.FindAsync(_userManager, phone, null, default);
        return late is null;
    }
}", "only AFTER")]
    public void TheScanner_FindsAWriteThatSkipsTheLookup(string door, string expected)
    {
        var writes = WritesIn(door);

        var write = Assert.Single(writes);
        var member = EnclosingMember(door, write.Index);
        var lookup = member.Body.IndexOf(Lookup, StringComparison.Ordinal);

        Assert.Contains("Async(", member.Name, StringComparison.Ordinal);
        Assert.False(lookup >= 0 && lookup < write.Index - member.BodyStart,
            $"the scanner accepted a door that {expected} the lookup");
    }

    /// <summary>
    /// The instrument shown able to answer YES for the right reason — a door whose lookup precedes the
    /// write must pass, and the member must be the one that contains BOTH.
    /// </summary>
    [Fact]
    public void TheScanner_AcceptsADoorThatAsksFirst()
    {
        const string door = @"
public sealed class Door
{
    public async Task<bool> Untouched(AccountPhoneKey phone) => await Task.FromResult(true);

    public async Task<bool> ConfirmAsync(AccountPhoneKey phone)
    {
        var held = await AccountPhoneConflictLookup.FindAsync(_userManager, phone, null, default);
        if (held is { Confirmed: true })
            return false;

        user.PhoneNumberConfirmed = true;
        return true;
    }
}";

        var write = Assert.Single(WritesIn(door));
        var member = EnclosingMember(door, write.Index);
        var lookup = member.Body.IndexOf(Lookup, StringComparison.Ordinal);

        Assert.Contains("ConfirmAsync(", member.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("Untouched", member.Body, StringComparison.Ordinal);
        Assert.True(lookup >= 0 && lookup < write.Index - member.BodyStart);
    }

    /// <summary>
    /// Control on the sweep itself. A scan that read no files, or whose write pattern matched nothing,
    /// would make the rule above pass while proving nothing — the same shape as an empty grep read as
    /// an absence. This pins that the real doors are actually being seen.
    /// </summary>
    [Fact]
    public void TheSweep_ActuallyReachesTheRealDoors()
    {
        var sources = ScannedSources().ToDictionary(s => s.Relative, s => s.Source, StringComparer.Ordinal);

        Assert.True(sources.Count > 100, $"the sweep read only {sources.Count} source files");

        foreach (var door in new[]
                 {
                     "src/Web/FlowOS.Web/Account/AccountEndpoints.cs",
                     "src/Web/FlowOS.Web/Account/ActorPhoneVerification.cs",
                     "src/Web/FlowOS.Web/Telegram/TelegramSignInRegistration.cs",
                     "src/Modules/Platform/FlowOS.Modules.Platform.Infrastructure/Identity/AccountKeyPhoneChangeService.cs",
                 })
        {
            Assert.True(sources.ContainsKey(door), $"the sweep never read {door}");
            Assert.NotEmpty(WritesIn(sources[door]));
        }

        // The factory declaration is skipped as a declaration, not missed as a file.
        Assert.True(sources.ContainsKey(FactoryDeclarationFile));
        Assert.NotEmpty(WritesIn(sources[FactoryDeclarationFile]));
    }

    /// <summary>
    /// What makes the seeding exemption safe is not the folder, it is that every account there is keyed
    /// by a number nobody owns. This holds the exemption to that property, so a seeder that ever keys an
    /// account by a real number is flagged despite living in an exempt tree.
    /// </summary>
    [Fact]
    public void EveryExemptWrite_BuildsItsNumberFromSeedPhones()
    {
        var offenders = new List<string>();

        foreach (var (relative, source) in ScannedSources())
        {
            if (!ExemptPaths.Any(e => relative.StartsWith(e.PathPrefix, StringComparison.Ordinal)))
                continue;

            foreach (var write in WritesIn(source))
            {
                if (write.Text.Contains("SeedPhones.", StringComparison.Ordinal))
                    continue;

                offenders.Add($"{relative}:{LineOf(source, write.Index)}: `{write.Text}`");
            }
        }

        Assert.True(offenders.Count == 0,
            "A write under an exempt seeding path does not derive its number from SeedPhones. The "
            + "exemption rests on the number being invented, not on the folder it sits in — a seeder "
            + "keying an account by a real number is a door, and must ask the lookup like one. Found:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>
    /// The allowlist itself must stay honest. An entry whose write no longer appears, appears a
    /// different number of times, or would not have been flagged anyway, lets this guard pass for the
    /// wrong reason — and a stale exemption reads exactly like a reviewed one.
    /// </summary>
    [Fact]
    public void EveryDeclaredException_StillAppearsExactlyAsDeclared()
    {
        var repoRoot = FindRepoRoot();

        foreach (var (file, write, occurrences, reason) in DeclaredExceptions)
        {
            var fullPath = Path.Combine(repoRoot, file);
            Assert.True(File.Exists(fullPath), $"Declared exception file no longer exists: {file}");

            var found = File.ReadAllLines(fullPath)
                .Count(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal) && l.Trim() == write);

            Assert.True(found == occurrences,
                $"{file} contains {found} occurrence(s) of \"{write}\", not the {occurrences} declared. "
                + "If the write moved or was reworded, re-read whether it still needs no lookup before "
                + "re-declaring it.");

            Assert.True(PhoneIdentityWrite.IsMatch(write),
                $"Declared exception \"{write}\" in {file} is not a write this guard would flag — a "
                + "stale entry that protects nothing.");

            Assert.False(string.IsNullOrWhiteSpace(reason), $"The exemption for {file} carries no reason.");
        }

        foreach (var (prefix, reason) in ExemptPaths)
        {
            var probe = Path.Combine(repoRoot, prefix);
            Assert.True(Directory.Exists(probe) || File.Exists(probe),
                $"Exempt path no longer exists: {prefix}");
            Assert.False(string.IsNullOrWhiteSpace(reason), $"The exemption for {prefix} carries no reason.");
        }
    }

    private static bool IsExempt(string relative, string source, Write write)
    {
        if (relative == FactoryDeclarationFile)
            return true;

        if (ExemptPaths.Any(e => relative.StartsWith(e.PathPrefix, StringComparison.Ordinal)))
            return true;

        return DeclaredExceptions.Any(e =>
            e.File == relative && e.Write == LineTextAt(source, write.Index));
    }

    private readonly record struct Write(int Index, string Text);

    private static List<Write> WritesIn(string source)
    {
        var writes = new List<Write>();

        foreach (Match match in PhoneIdentityWrite.Matches(source))
        {
            // Prose about a write is not one. This guard scans code, not the comments that describe it —
            // and these files carry a great deal of the latter.
            if (InCommentOrString(source, match.Index))
                continue;

            writes.Add(new Write(match.Index, LineTextAt(source, match.Index)));
        }

        return writes;
    }

    private sealed record Member(string Name, int BodyStart, string Body);

    /// The block that owns an index, at MEMBER depth — the type body's immediate child. Anything deeper
    /// (an if, a lambda, a local function) resolves to the member that encloses it, which is the scope a
    /// reader of the door would call "this door".
    private static Member EnclosingMember(string source, int index)
    {
        var owning = BlocksOf(source)
            .Where(b => b.Open < index && index < b.Close)
            .OrderBy(b => b.Depth)
            .ToList();

        if (owning.Count == 0)
            return new Member("<file>", 0, source);

        // Anchored on the enclosing TYPE rather than on a fixed depth, so a block-scoped namespace, a
        // nested type or a file-scoped one all resolve the same way. The member is that type's
        // immediate child; everything deeper belongs to it.
        var type = owning.LastOrDefault(b => TypeDeclaration.IsMatch(HeaderBefore(source, b.Open)));
        var member = type is null
            ? owning[^1]
            : owning.FirstOrDefault(b => b.Depth == type.Depth + 1) ?? type;

        return new Member(HeaderBefore(source, member.Open), member.Open, source[member.Open..member.Close]);
    }

    private static readonly Regex TypeDeclaration =
        new(@"\b(class|record|struct|interface)\s+\w", RegexOptions.Compiled);

    private sealed record Block(int Open, int Close, int Depth);

    /// Brace map, with comments and string literals skipped — a `{` inside a comment or a message
    /// string would otherwise shift every member boundary after it.
    private static List<Block> BlocksOf(string s)
    {
        var blocks = new List<Block>();
        var open = new Stack<int>();

        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];

            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                i = s.IndexOf('\n', i);
                if (i < 0) break;
                continue;
            }

            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                var end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + 1;
                continue;
            }

            if (c == '@' && i + 1 < s.Length && s[i + 1] == '"')
            {
                i = EndOfVerbatimString(s, i + 1);
                continue;
            }

            if (c == '"' || c == '\'')
            {
                i = EndOfQuoted(s, i, c);
                continue;
            }

            if (c == '{')
            {
                open.Push(i);
            }
            else if (c == '}' && open.Count > 0)
            {
                blocks.Add(new Block(open.Pop(), i, open.Count + 1));
            }
        }

        return blocks;
    }

    private static bool InCommentOrString(string s, int index)
    {
        var lineStart = s.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
        var line = s[lineStart..index];

        if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)
            || line.TrimStart().StartsWith("///", StringComparison.Ordinal)
            || line.TrimStart().StartsWith("*", StringComparison.Ordinal))
            return true;

        var comment = line.IndexOf("//", StringComparison.Ordinal);
        if (comment >= 0)
            return true;

        // An odd number of quotes before the match on its own line puts it inside a string literal.
        return line.Count(ch => ch == '"') % 2 == 1;
    }

    private static int EndOfQuoted(string s, int start, char quote)
    {
        for (var i = start + 1; i < s.Length; i++)
        {
            if (s[i] == '\\') { i++; continue; }
            if (s[i] == quote) return i;
            if (s[i] == '\n') return i - 1;
        }

        return s.Length;
    }

    private static int EndOfVerbatimString(string s, int quote)
    {
        for (var i = quote + 1; i < s.Length; i++)
        {
            if (s[i] != '"') continue;
            if (i + 1 < s.Length && s[i + 1] == '"') { i++; continue; }
            return i;
        }

        return s.Length;
    }

    /// The declaration line(s) immediately before a member's body, collapsed to one line for a message.
    private static string HeaderBefore(string s, int open)
    {
        var from = open;
        while (from > 0 && s[from - 1] is not (';' or '{' or '}'))
            from--;

        var header = string.Join(' ', s[from..open]
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("//", StringComparison.Ordinal)));

        return header.Length > 120 ? header[..120] + "…" : header;
    }

    private static string LineTextAt(string s, int index)
    {
        var start = s.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
        var end = s.IndexOf('\n', index);
        return s[start..(end < 0 ? s.Length : end)].Trim();
    }

    private static int LineOf(string s, int index) => s[..index].Count(c => c == '\n') + 1;

    private static IEnumerable<(string Relative, string Source)> ScannedSources()
    {
        var repoRoot = FindRepoRoot();
        var srcRoot = Path.Combine(repoRoot, "src");
        var separator = Path.DirectorySeparatorChar;

        foreach (var path in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
                     .Concat(Directory.EnumerateFiles(srcRoot, "*.razor", SearchOption.AllDirectories))
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            // Migrations and build output declare the COLUMN, or restate generated code — neither is a
            // door, and both dwarf the real sources.
            if (path.Contains($"{separator}Migrations{separator}", StringComparison.Ordinal)
                || path.Contains($"{separator}obj{separator}", StringComparison.Ordinal)
                || path.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
                continue;

            yield return (Path.GetRelativePath(repoRoot, path).Replace('\\', '/'), File.ReadAllText(path));
        }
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

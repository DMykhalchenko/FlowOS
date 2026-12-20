// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.Architecture.Web;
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
/// that. The instrument is shown able to answer "no" by <see cref="TheGuard_NamesADoorThatIsWrong"/>,
/// which drives the real decision — not a re-implementation of it — with doors that ARE wrong.</para>
///
/// <para>Matched on the WRITE — an assignment to <c>PhoneNumberConfirmed</c>, or a call to
/// <c>CreatePlatformUser</c>/<c>CreateTenantUser</c> — never on a handler's name, which drifts the first
/// time a door is renamed. Both factories key the new account by the phone
/// (<c>UserName = phone.Value</c>), so every call to either one creates a phone-keyed account.</para>
///
/// <para>Everything below reads MASKED source, in which comments and string literals have been blanked
/// in place. That is one instrument rather than two: a comment naming the lookup used to satisfy this
/// guard, and <c>TelegramSignInRegistration</c> and <c>AccountEndpoints</c> both carry such a comment
/// ahead of their real call — so deleting the call and leaving the prose would have gone green on the
/// exact defect this exists to catch.</para>
/// </summary>
public sealed class PhoneIdentityWritesAskTheConflictLookupTests
{
    private const string Lookup = "AccountPhoneConflictLookup";

    /// <summary>The write, not the writer.</summary>
    /// <remarks>
    /// Any assignment to <c>PhoneNumberConfirmed</c> except the literal <c>false</c>, rather than only
    /// <c>= true</c>: <c>= confirmed</c> and <c>= code is not null</c> reach the same state by a route a
    /// reviewer would not think to look for. <c>== </c>/<c>!=</c> are comparisons and are not matched.
    /// <c>SetProperty</c> covers the EF bulk-update spelling, which touches no entity instance at all.
    /// </remarks>
    private static readonly Regex PhoneIdentityWrite = new(
        // (?>\s*) is ATOMIC on purpose: a backtracking \s* lets the engine give the whitespace back and
        // satisfy (?!false) against the space itself, so `= false` matched — the negative lookahead read
        // as working while excluding nothing.
        @"\bPhoneNumberConfirmed\s*=(?!=)(?>\s*)(?!false\b)"
        + @"|\bCreate(Platform|Tenant)User\s*\("
        + @"|\bSetProperty\s*\([^)]*\bPhoneNumberConfirmed\b",
        RegexOptions.Compiled);

    /// Where the two factories are DECLARED. A declaration is not a door — it is the shape every door
    /// uses. Narrowed to the signature lines themselves rather than the whole file, so a
    /// <c>PhoneNumberConfirmed</c> write added to the entity later is still guarded; held to that by
    /// <see cref="TheFactoryExemption_CoversTheDeclarationsAndNothingElse"/>.
    private const string FactoryDeclarationFile =
        "src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs";

    private static readonly Regex FactoryDeclaration =
        new(@"^\s*public\s+static\s+FlowOSUser\s+Create(Platform|Tenant)User\s*\(", RegexOptions.Compiled);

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
        // EMPTY, and that is the point. The one entry this list ever held — AccountPhoneConfirmationService
        // — was retired by #5559/#5557, which moved the lookup ahead of the write. #5561: it outlived its
        // reason by two minutes and nobody could see it, because the honesty test below asked only whether
        // the write TEXT still occurred. It did; #5559 added a guard ABOVE the line without touching the
        // line. An exemption that protects nothing reads exactly like a reviewed one, so the test now
        // asks the question that matters — would this still be flagged without the exemption?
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
        var violations = ScannedSources()
            .SelectMany(s => ViolationsIn(s.Relative, s.Source))
            .ToList();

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
    /// The instrument shown able to answer NO — driving the REAL decision, not a copy of it.
    /// </summary>
    /// <remarks>
    /// Every assertion in the rule above is an ABSENCE of findings, which is also what a scanner that
    /// read nothing, matched no write, or exempted too much would produce. These cases go through
    /// <see cref="ViolationsIn"/> itself — exemptions included — so an <c>ExemptPaths</c> entry that grew
    /// to swallow a real door would fail here rather than quietly turning the rule green.
    /// </remarks>
    [Theory]
    // The shape of all three misses: the narrow lookup, which cannot see an email-keyed holder.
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
    // Creation, rather than confirmation, of a phone-keyed account.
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
    // ORDER. The one failure a "does the member mention it" check would pass — and the shape #5557 is.
    [InlineData(@"
public sealed class Door
{
    public async Task<bool> ConfirmAsync(Guid actorId, AccountPhoneKey phone)
    {
        user.PhoneNumberConfirmed = true;
        var late = await AccountPhoneConflictLookup.FindAsync(_userManager, phone, null, default);
        return late is null;
    }
}", "AFTER the write")]
    // PROSE naming the lookup is not asking it. Two real doors carry such a comment ahead of their real
    // call, so a body read raw would go green on a door whose call had been deleted.
    [InlineData(@"
public sealed class Door
{
    public async Task<bool> ConfirmAsync(AccountPhoneKey phone)
    {
        // TODO: ask AccountPhoneConflictLookup here before writing.
        user.PhoneNumberConfirmed = true;
        return true;
    }
}", "never asks")]
    // A NEIGHBOURING member's lookup protects nothing — the #5552 misreading, in miniature.
    [InlineData(@"
public sealed class Door
{
    public async Task<bool> GuardedAsync(AccountPhoneKey phone)
    {
        var held = await AccountPhoneConflictLookup.FindAsync(_userManager, phone, null, default);
        return held is null;
    }

    public async Task<bool> ConfirmAsync(AccountPhoneKey phone)
    {
        user.PhoneNumberConfirmed = true;
        return true;
    }
}", "never asks")]
    // Not only `= true`. The same state, spelled so a reviewer would not look for it.
    [InlineData(@"
public sealed class Door
{
    public async Task<bool> ConfirmAsync(AccountPhoneKey phone, bool proven)
    {
        user.PhoneNumberConfirmed = proven;
        return true;
    }
}", "never asks")]
    // An expression-bodied member has NO block of its own. Resolving it to the class body would let any
    // other door's lookup in the same file satisfy it — the file-scope failure this guard rejects.
    [InlineData(@"
public sealed class Door
{
    public async Task<bool> GuardedAsync(AccountPhoneKey phone)
    {
        var held = await AccountPhoneConflictLookup.FindAsync(_userManager, phone, null, default);
        return held is null;
    }

    private static FlowOSUser NewHolder(AccountPhoneKey phone) => FlowOSUser.CreatePlatformUser(phone);
}", "never asks")]
    public void TheGuard_NamesADoorThatIsWrong(string door, string expected)
    {
        var violations = ViolationsIn("src/Web/FlowOS.Web/Account/UnexemptedDoor.cs", door);

        var violation = Assert.Single(violations);
        Assert.Contains(expected, violation, StringComparison.Ordinal);
    }

    /// <summary>
    /// The instrument shown able to answer YES for the right reason — and only for it.
    /// </summary>
    [Fact]
    public void TheGuard_AcceptsADoorThatAsksFirst()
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

        Assert.Empty(ViolationsIn("src/Web/FlowOS.Web/Account/GuardedDoor.cs", door));

        // A comparison is not a write, so a file that only READS the flag must produce no finding — the
        // control on the write pattern itself.
        Assert.Empty(ViolationsIn("src/Web/FlowOS.Web/Account/Reader.cs", @"
public sealed class Reader
{
    public bool IsProven(FlowOSUser user) => user.PhoneNumberConfirmed == true && user.PhoneNumber is not null;

    public void Clear(FlowOSUser user) => user.PhoneNumberConfirmed = false;
}"));
    }

    /// <summary>
    /// The exemptions shown to be SCOPED — the same wrong door is a finding outside an exempt tree and
    /// silent inside it, so neither answer is coming from somewhere else.
    /// </summary>
    [Fact]
    public void TheExemptions_ApplyOnlyWhereTheyAreDeclared()
    {
        const string seeder = @"
public sealed class Scenario
{
    public void Seed(string email) => _users.Add(FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email));
}";

        Assert.Empty(ViolationsIn("src/Web/FlowOS.Web/Seeding/DemoScenario.cs", seeder));
        Assert.Single(ViolationsIn("src/Web/FlowOS.Web/Account/DemoScenario.cs", seeder));
    }

    /// <summary>
    /// The masker shown to survive the literals that would silently desync every member boundary after
    /// them — a raw string full of braces, and a verbatim string carrying a doubled quote.
    /// </summary>
    /// <remarks>
    /// Latent rather than hypothetical: src/ already carries raw string literals, and read as ordinary
    /// strings they terminate on their own second quote, so every brace inside is counted as a block. A
    /// door file gaining one would shift member resolution for everything below it — flagging prose and
    /// clearing real writes, both without a sound.
    /// </remarks>
    [Fact]
    public void TheMasker_SurvivesRawAndVerbatimLiterals()
    {
        const string door = @"
public sealed class Door
{
    private const string Payload = """"""
        { ""shape"": { ""nested"": true } }
        """""";

    private const string Path = @""C:\""""odd"""" {"";

    public async Task<bool> GuardedAsync(AccountPhoneKey phone)
    {
        var held = await AccountPhoneConflictLookup.FindAsync(_userManager, phone, null, default);
        if (held is not null)
            return false;

        user.PhoneNumberConfirmed = true;
        return true;
    }

    public async Task<bool> UnguardedAsync(AccountPhoneKey phone)
    {
        user.PhoneNumberConfirmed = true;
        return true;
    }
}";

        // Braces inside the literals were not counted, so the two members stayed distinct: the guarded
        // one is silent and the unguarded one is named. A desynced brace map loses that distinction.
        var violation = Assert.Single(ViolationsIn("src/Web/FlowOS.Web/Account/LiteralDoor.cs", door));
        Assert.Contains("UnguardedAsync", violation, StringComparison.Ordinal);
    }

    /// <summary>
    /// An interpolation hole is code, so a quote inside it must not end the string.
    /// </summary>
    /// <remarks>
    /// Found by a reviewer attacking the masker directly rather than through a verdict, and that is the
    /// only way it shows: I could not build a door where it changes the answer, because the quotes in a
    /// hole pair up and the braces between them get blanked in pairs too. So this asserts the unit that
    /// was actually wrong instead of dressing it as a verdict it does not reach — a test written to fail
    /// for a reason the code cannot produce proves nothing about either.
    /// </remarks>
    [Fact]
    public void TheMasker_BlanksAWholeInterpolatedString_IncludingQuotesInsideItsHoles()
    {
        var masked = Masked(@"var m = $""{d[""needle""]} tail"";");

        // Before the fix the string ended at the quote before `needle`, leaving it and everything after
        // it loose in the masked text — read as code, with its braces counted.
        Assert.DoesNotContain("needle", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("tail", masked, StringComparison.Ordinal);

        // Control: the masker did run and did not simply blank the line.
        Assert.Contains("var m =", masked, StringComparison.Ordinal);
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
            Assert.NotEmpty(WritesIn(Masked(sources[door])));
        }
    }

    /// <summary>
    /// The factory exemption covers the two DECLARATIONS and nothing else in that file, so a write added
    /// to the entity later is guarded like any other.
    /// </summary>
    [Fact]
    public void TheFactoryExemption_CoversTheDeclarationsAndNothingElse()
    {
        var source = ScannedSources().Single(s => s.Relative == FactoryDeclarationFile).Source;
        var masked = Masked(source);

        var writes = WritesIn(masked);
        Assert.Equal(2, writes.Count);
        Assert.All(writes, w => Assert.Matches(FactoryDeclaration, LineTextAt(source, w.Index)));
        Assert.Empty(ViolationsIn(FactoryDeclarationFile, source));

        // And a write that is NOT a declaration in that same file is still a finding.
        Assert.Single(ViolationsIn(FactoryDeclarationFile, @"
public sealed class FlowOSUser
{
    public static FlowOSUser CreatePlatformUser(AccountPhoneKey phone) => new() { UserName = phone.Value };

    public void Prove() => PhoneNumberConfirmed = true;
}"));
    }

    /// <summary>
    /// What makes the seeding exemption safe is not the folder, it is that every account there is keyed
    /// by a number nobody owns. This holds the exemption to that property, so a seeder that ever keys an
    /// account by a real number is flagged despite living in an exempt tree.
    /// </summary>
    /// <remarks>
    /// Read over the enclosing STATEMENT rather than the write's own line: every seeding call fits on one
    /// line today, and pinning that would red main the first time a formatter wrapped one.
    /// </remarks>
    [Fact]
    public void EveryExemptWrite_BuildsItsNumberFromSeedPhones()
    {
        var offenders = new List<string>();

        foreach (var (relative, source) in ScannedSources())
        {
            if (!ExemptPaths.Any(e => relative.StartsWith(e.PathPrefix, StringComparison.Ordinal)))
                continue;

            var masked = Masked(source);

            foreach (var write in WritesIn(masked))
            {
                if (StatementAround(masked, write.Index).Contains("SeedPhones.", StringComparison.Ordinal))
                    continue;

                offenders.Add($"{relative}:{LineOf(source, write.Index)}: `{LineTextAt(source, write.Index)}`");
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
                + "re-declaring it; if it was FIXED, delete the entry rather than re-pinning it.");

            Assert.True(PhoneIdentityWrite.IsMatch(write),
                $"Declared exception \"{write}\" in {file} is not a write this guard would flag — a "
                + "stale entry that protects nothing.");

            // #5561 — the question that matters. Everything above proves the entry still POINTS at real
            // code; only this proves it still DOES anything. Without it, a door that has since been fixed
            // keeps its exemption forever and silently: that is not hypothetical, it is what shipped when
            // #5559 landed two minutes before the guard and moved the lookup ahead of this very write,
            // leaving the text — and so the old assertions — perfectly intact.
            var withoutTheExemption = ViolationsIn(file, File.ReadAllText(fullPath), honourDeclaredExceptions: false);

            Assert.True(withoutTheExemption.Any(v => v.Contains(write, StringComparison.Ordinal)),
                $"The exemption for \"{write}\" in {file} no longer exempts anything — without it the "
                + "guard reports nothing there, which means the door was fixed and the entry outlived its "
                + "reason. Delete the entry; do not re-pin it.");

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

    /// <summary>
    /// The one decision, used by the rule and driven by every control above. Nothing re-implements it.
    /// </summary>
    private static List<string> ViolationsIn(string relative, string source, bool honourDeclaredExceptions = true)
    {
        var masked = Masked(source);
        var violations = new List<string>();

        foreach (var write in WritesIn(masked))
        {
            if (IsExempt(relative, source, write, honourDeclaredExceptions))
                continue;

            var member = EnclosingMember(masked, write.Index);
            var lookup = member.Body.IndexOf(Lookup, StringComparison.Ordinal);
            var writeInMember = write.Index - member.BodyStart;

            if (lookup >= 0 && lookup < writeInMember)
                continue;

            var why = lookup < 0
                ? $"never asks {Lookup}"
                : $"asks {Lookup} only AFTER the write";

            violations.Add($"{relative}:{LineOf(source, write.Index)} in {member.Name}: "
                + $"`{LineTextAt(source, write.Index)}` — the member {why}.");
        }

        return violations;
    }

    private static bool IsExempt(string relative, string source, Write write, bool honourDeclaredExceptions)
    {
        if (relative == FactoryDeclarationFile && FactoryDeclaration.IsMatch(LineTextAt(source, write.Index)))
            return true;

        if (ExemptPaths.Any(e => relative.StartsWith(e.PathPrefix, StringComparison.Ordinal)))
            return true;

        return honourDeclaredExceptions && DeclaredExceptions.Any(e =>
            e.File == relative && e.Write == LineTextAt(source, write.Index));
    }

    private readonly record struct Write(int Index);

    private static List<Write> WritesIn(string masked) =>
        PhoneIdentityWrite.Matches(masked).Select(m => new Write(m.Index)).ToList();

    private sealed record Member(string Name, int BodyStart, string Body);

    /// The block that owns an index, at MEMBER depth — the enclosing type's immediate child. Anything
    /// deeper (an if, a lambda, a local function) resolves to the member that encloses it, which is the
    /// scope a reader of the door would call "this door".
    private static Member EnclosingMember(string masked, int index)
    {
        var owning = BlocksOf(masked)
            .Where(b => b.Open < index && index < b.Close)
            .OrderBy(b => b.Depth)
            .ToList();

        // Anchored on the enclosing TYPE rather than on a fixed depth, so a block-scoped namespace, a
        // nested type and a file-scoped one all resolve the same way.
        var type = owning.LastOrDefault(b => TypeDeclaration.IsMatch(HeaderBefore(masked, b.Open)));
        var member = type is null ? null : owning.FirstOrDefault(b => b.Depth == type.Depth + 1);

        if (member is not null)
            return new Member(HeaderBefore(masked, member.Open), member.Open, masked[member.Open..member.Close]);

        // No block of its own — an expression-bodied member or a field initialiser. Its scope is the
        // STATEMENT, never the type body: falling back to the type would let any other door's lookup in
        // the same file satisfy this write, which is precisely the file-scope reading this guard rejects.
        var (start, end) = StatementBounds(masked, index);
        return new Member(HeaderBefore(masked, start) is { Length: > 0 } h ? h : "<expression-bodied member>",
            start, masked[start..end]);
    }

    private static readonly Regex TypeDeclaration = new(
        @"^(?:(?:public|private|protected|internal|sealed|abstract|static|partial|file|readonly|ref|unsafe|new)\s+)*"
        + @"(class|record|struct|interface)\b",
        RegexOptions.Compiled);

    private sealed record Block(int Open, int Close, int Depth);

    private static List<Block> BlocksOf(string masked)
    {
        var blocks = new List<Block>();
        var open = new Stack<int>();

        for (var i = 0; i < masked.Length; i++)
        {
            if (masked[i] == '{')
                open.Push(i);
            else if (masked[i] == '}' && open.Count > 0)
                blocks.Add(new Block(open.Pop(), i, open.Count + 1));
        }

        return blocks;
    }

    /// <summary>
    /// The source with every comment and string literal blanked in place — same length, same line
    /// breaks, so every index and line number still refers to the original.
    /// </summary>
    /// <remarks>
    /// One instrument for all three questions (where the braces are, where the writes are, where the
    /// lookup is), because two heuristics disagreeing is how a guard goes green for the wrong reason.
    /// Raw string literals are handled explicitly: read as ordinary strings they terminate immediately,
    /// and every brace in the rest of the file then shifts by one — silently, in both directions.
    /// </remarks>
    private static string Masked(string source)
    {
        var buffer = source.ToCharArray();

        for (var i = 0; i < source.Length; i++)
        {
            var c = source[i];

            if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
            {
                var end = source.IndexOf('\n', i);
                Blank(buffer, i, end < 0 ? source.Length : end);
                i = end < 0 ? source.Length : end;
                continue;
            }

            if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                var end = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                var stop = end < 0 ? source.Length : end + 2;
                Blank(buffer, i, stop);
                i = stop - 1;
                continue;
            }

            if (c == '\'')
            {
                var end = EndOfCharLiteral(source, i);
                Blank(buffer, i, end);
                i = end - 1;
                continue;
            }

            // A string may be prefixed by any mix of $ and @ ($@"", @$"", $$""" …).
            var j = i;
            while (j < source.Length && (source[j] == '$' || source[j] == '@'))
                j++;

            if (j >= source.Length || source[j] != '"')
                continue;

            var verbatim = source[i..j].Contains('@');
            var end2 = EndOfString(source, j, verbatim, interpolated: source[i..j].Contains('$'));
            Blank(buffer, i, end2);
            i = end2 - 1;
        }

        return new string(buffer);
    }

    /// Blanks [from, to) but keeps newlines, so line numbers survive a multi-line literal.
    private static void Blank(char[] buffer, int from, int to)
    {
        for (var i = from; i < Math.Min(to, buffer.Length); i++)
            if (buffer[i] != '\n')
                buffer[i] = ' ';
    }

    /// Index just past the closing quote.
    private static int EndOfString(string s, int quote, bool verbatim, bool interpolated)
    {
        var fence = 0;
        while (quote + fence < s.Length && s[quote + fence] == '"')
            fence++;

        if (fence == 2)
            return quote + 2;

        var raw = fence >= 3;
        var i = quote + (raw ? fence : 1);

        while (i < s.Length)
        {
            var c = s[i];

            // An interpolation HOLE is CODE, and code carries quotes and braces of its own. Reading it
            // as literal text ended the string at the first nested quote — `$"{d["k"]} { "` then left a
            // stray brace loose in the brace map, which moves every member boundary below it. Found in
            // review of #5560 by attacking the masker directly, which is the only way it shows: the
            // guard stays green and simply scopes the next write to the wrong member.
            if (interpolated && c == '{')
            {
                // `{{` is an escaped brace, not a hole — except in a raw interpolated literal, where the
                // opener is as many braces as there are `$`. Not handled: no such literal exists in src/.
                if (!raw && i + 1 < s.Length && s[i + 1] == '{')
                {
                    i += 2;
                    continue;
                }

                i = EndOfHole(s, i);
                continue;
            }

            if (!verbatim && !raw && c == '\\')
            {
                i += 2;
                continue;
            }

            if (c == '"')
            {
                if (raw)
                {
                    var run = 0;
                    while (i + run < s.Length && s[i + run] == '"')
                        run++;

                    if (run >= fence)
                        return i + run;

                    i += run;
                    continue;
                }

                if (verbatim && i + 1 < s.Length && s[i + 1] == '"')
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            if (!verbatim && !raw && c == '\n')
                return i;

            i++;
        }

        return s.Length;
    }

    /// Index just past the `}` closing the interpolation hole opened at <paramref name="open"/>.
    private static int EndOfHole(string s, int open)
    {
        var depth = 0;

        for (var i = open; i < s.Length;)
        {
            if (s[i] == '\'')
            {
                i = EndOfCharLiteral(s, i);
                continue;
            }

            var j = i;
            while (j < s.Length && (s[j] == '$' || s[j] == '@'))
                j++;

            if (j < s.Length && s[j] == '"')
            {
                i = EndOfString(s, j, s[i..j].Contains('@'), s[i..j].Contains('$'));
                continue;
            }

            if (s[i] == '{')
                depth++;
            else if (s[i] == '}' && --depth == 0)
                return i + 1;

            i++;
        }

        return s.Length;
    }

    private static int EndOfCharLiteral(string s, int quote)
    {
        for (var i = quote + 1; i < s.Length; i++)
        {
            if (s[i] == '\\') { i++; continue; }
            if (s[i] == '\'') return i + 1;
            if (s[i] == '\n') return i;
        }

        return s.Length;
    }

    private static (int Start, int End) StatementBounds(string masked, int index)
    {
        var start = index;
        while (start > 0 && masked[start - 1] is not (';' or '{' or '}'))
            start--;

        var end = masked.IndexOf(';', index);
        return (start, end < 0 ? masked.Length : end);
    }

    private static string StatementAround(string masked, int index)
    {
        var (start, end) = StatementBounds(masked, index);
        return masked[start..end];
    }

    /// The declaration immediately before a block, collapsed to one line for a message.
    private static string HeaderBefore(string masked, int open)
    {
        var from = open;
        while (from > 0 && masked[from - 1] is not (';' or '{' or '}'))
            from--;

        var header = string.Join(' ', masked[from..open]
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0));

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

        foreach (var path in WebSources.Enumerate(srcRoot, "*.cs", SearchOption.AllDirectories)
                     .Concat(WebSources.Enumerate(srcRoot, "*.razor", SearchOption.AllDirectories))
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            // Migrations and build output declare the COLUMN, or restate generated code — neither is a
            // door, and both dwarf the real sources.
            if (path.Contains($"{separator}Migrations{separator}", StringComparison.Ordinal)
                || path.Contains($"{separator}obj{separator}", StringComparison.Ordinal)
                || path.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
                continue;

            yield return (WebSources.Relative(repoRoot, path).Replace('\\', '/'), File.ReadAllText(path));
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

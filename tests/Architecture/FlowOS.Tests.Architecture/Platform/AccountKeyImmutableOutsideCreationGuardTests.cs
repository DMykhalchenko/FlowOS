using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// FlowOS#5138. DEC-116 made <c>FlowOSUser.UserName</c> (the phone number) the account's identifier,
/// and the task's whole invariant is that a RESERVE authenticator — email/password, Google, Meta — can
/// sign a person back into an existing account but can never become a second path to change the key.
///
/// Until #5408/DEC-126, no phone-change path existed in code at all, so the invariant held the simplest
/// possible way: NOTHING outside account creation ever assigned <c>UserName</c>. #5408/DEC-126 added the
/// one deliberate exception — <c>AccountKeyPhoneChangeService.ChangeAsync</c>, declared below — which
/// proves the NEW number by SMS OTP (DEC-117) rather than the Telegram-rebind mechanism DEC-101/DEC-116
/// originally anticipated, gated by re-authentication so a reserve authenticator still cannot move the
/// key on its own. This is now the ONLY exception; every other line outside account creation must still
/// be declared here deliberately, with a reason, the same way this one was.
///
/// This remains a source-level guard rather than a runtime one for every OTHER call site: there is no
/// runtime behaviour to exercise for an absence, and the "refusal" it locks in for the general case is
/// the ABSENCE of a capability, not a check that runs and rejects an attempt. It exists so that any
/// FUTURE change adding a second phone-change path is forced to widen this allowlist deliberately,
/// rather than an incidental new `UserName = ...` assignment slipping in unnoticed the way a
/// reserve-auth bypass of the account key would.
/// </summary>
public sealed class AccountKeyImmutableOutsideCreationGuardTests
{
    private static readonly Regex Assignment = new(
        @"(?<!Normalized)\bUserName\s*=[^=]|\bSetUserNameAsync\s*\(",
        RegexOptions.Compiled);

    // Every assignment of FlowOSUser.UserName that is allowed to exist, addressed by the FILE and the
    // assignment's own TEXT plus how many times it may occur — never by line number. Adding an entry
    // here is a deliberate decision that a new caller may set the account's key; it is not a place to
    // silence this test.
    //
    // #5207 — this list pinned (file, line) until an unrelated merge grew AccountEndpoints.cs by 41
    // lines and reddened main: the assignment had not moved in any meaningful sense, only its line
    // number had, and the guard reported it as an undeclared new caller. A line number is not a
    // property of the code it points at. The count is what preserves the friction the line number was
    // accidentally providing: a third `UserName = phone.Value` in FlowOSUser.cs still fails until
    // someone raises the number on purpose.
    private static readonly (string File, string Assignment, int Occurrences)[] DeclaredExceptions =
    {
        // FlowOSUser.CreatePlatformUser / CreateTenantUser — the key is set once, at birth, from an
        // AccountPhoneKey the caller already validated. Account creation is the one moment a key may be
        // assigned because there is no prior value to protect yet. Twice: one factory per user kind, and
        // the two object initialisers are textually identical.
        ("src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs",
            "UserName = phone.Value,", 2),

        // FlowOSUser.CreateReviewAccount — DEC-401/#10222. A birth, like the two above, and the ONE birth that has no phone: the key is the
        // reviewer's EMAIL, set once, at creation, by the platform admin's host command (never an HTTP route). It is reviewed against the question
        // DEC-126 asks («does a reserve authenticator gain the power to change the key?»): it does not — nothing here changes an existing key,
        // and the account is born unmarked-but-refused (MarkAsReviewAccount needs a password), so a phone-less ordinary account cannot be saved.
        // The exemption is time-limited (30 days) and its phone gate is held by the claim, not by this assignment.
        ("src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs",
            "return new() { Id = Guid.NewGuid(), Email = trimmed, UserName = trimmed };", 1),

        // FlowOSUser.CreateEmailKeyedUser / CreateTelegramKeyedUser — DEC-432/#12166. Births, like the ones above, of an account WITHOUT a phone:
        // keyed by the address Google or Facebook proved, or by the Telegram id Telegram vouched for. Reviewed against DEC-126's question: neither
        // changes an existing key, so no reserve authenticator gains the power to move one; the key is set once, here, at creation.
        ("src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs",
            "return new() { Id = Guid.NewGuid(), Email = email, EmailConfirmed = true, UserName = email, Attribution = attribution, SignedUpWith = signedUpWith };", 1),
        ("src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs",
            "return new() { Id = Guid.NewGuid(), UserName = TelegramKey(telegramUserId), Attribution = attribution };", 1),

        // FlowOSUser.DisableAndFreeKeys — #7005/DEC-137 §4a. The key is RELEASED, never re-pointed: the retired side
        // of a merge or of an empty-duplicate release swaps its number for a per-row tombstone so the
        // number can be taken by change-phone. It gives a key up; it cannot assign anyone a new one.
        ("src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs",
            "UserName = $\"released-{Id:N}\";", 1),

        // FlowOSUser.EraseForStandArchive — FlowOS#11048 layer 3. The same shape as DisableAndFreeKeys above and reviewed against the same question DEC-126 asks: the key is RELEASED into a per-row
        // tombstone (`old-<generation>-<id>`), never re-pointed at a number, so a reserve authenticator gains nothing. It runs only from the stand reset, on an account of a stand domain, and is
        // absent in Production (the door and the reset both refuse it there).
        ("src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs",
            "UserName = $\"old-{generation}-{Id:N}\";", 1),

        // AccountPhoneClaimAdoption.AdoptAsync — DEC-365/#7378. The second deliberate path that moves UserName after birth, reviewed against the same question
        // DEC-126 asks («does a reserve authenticator gain the power to change the key?»): it does not, because the write needs TWO proofs, neither sufficient
        // alone — receipt of the number by an SMS code at a door (DEC-117's reserve channel), AND the owner of the account's EMAIL answering «Так, це я» to a
        // single-use, 24-hour letter (PhoneClaimService). An SMS code alone adopting the account was REJECTED by the owner; so was a silent migration. The key
        // can only move to a number the account already carries in its profile, and only after the canonical conflict lookup found nobody else keying or
        // confirming it.
        ("src/Modules/Platform/FlowOS.Modules.Platform.Infrastructure/Identity/AccountPhoneClaimAdoption.cs",
            "user.UserName = phone.Value;", 1),

        // AccountKeyPhoneChangeService.ChangeAsync — #5408/DEC-126. The one deliberate path that may
        // move UserName after account creation: proving a NEW number by SMS OTP (DEC-117's reserve
        // channel) for the CURRENTLY AUTHENTICATED account, gated by CurrentPassword
        // re-authentication (reviewed against DEC-101/DEC-116: this is not a reserve-authenticator
        // bypass, because the write requires re-proving both the password AND receipt of the new
        // number — neither alone is treated as sufficient). Independent of PlatformTelegramBinding
        // (DEC-126 ruling 2): this path never touches the Telegram binding, and Telegram's own
        // revoke-on-rebind (DEC-101) is unaffected.
        ("src/Modules/Platform/FlowOS.Modules.Platform.Infrastructure/Identity/AccountKeyPhoneChangeService.cs",
            "var result = await _userManager.SetUserNameAsync(user, newPhone.Value).ConfigureAwait(false);", 1),
    };

    [Fact]
    public void NothingOutsideAccountCreation_AssignsTheAccountKey()
    {
        var repoRoot = FindRepoRoot();
        var srcRoot = Path.Combine(repoRoot, "src");
        var violations = new List<string>();

        foreach (var path in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            // Migrations declare the UserName COLUMN, not an assignment to the aggregate's property.
            if (path.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var relative = Path.GetRelativePath(repoRoot, path).Replace('\\', '/');
            var lines = File.ReadAllLines(path);

            for (var i = 0; i < lines.Length; i++)
            {
                // A whole-line comment describing an assignment elsewhere is not itself one — this
                // guard scans code, not prose about code.
                if (lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
                    continue;

                if (!Assignment.IsMatch(lines[i]))
                    continue;

                var text = lines[i].Trim();
                var declared = DeclaredExceptions.Any(e => e.File == relative && e.Assignment == text);
                if (!declared)
                    violations.Add($"{relative}:{i + 1}: {text}");
            }
        }

        Assert.True(violations.Count == 0,
            "A new caller assigns FlowOSUser.UserName (the account's phone-number key) outside the " +
            "declared account-creation call sites. If this is a deliberate new phone-change path, it " +
            "must be reviewed against DEC-101/DEC-116 (does a reserve authenticator gain the power to " +
            "change the key?) and added to DeclaredExceptions with that reasoning — not silenced. " +
            "Found:\n" + string.Join('\n', violations));
    }

    // The allowlist itself must stay honest: an entry whose assignment no longer appears in that file, or
    // appears a different number of times, would let this test pass for the wrong reason — the same
    // failure mode the old line-pinned form had, minus the false alarm on unrelated edits.
    [Fact]
    public void EveryDeclaredException_StillAppearsExactlyAsDeclared()
    {
        var repoRoot = FindRepoRoot();

        foreach (var (file, assignment, occurrences) in DeclaredExceptions)
        {
            var fullPath = Path.Combine(repoRoot, file);
            Assert.True(File.Exists(fullPath), $"Declared exception file no longer exists: {file}");

            var found = File.ReadAllLines(fullPath)
                .Count(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal) && l.Trim() == assignment);

            Assert.True(found == occurrences,
                $"{file} contains {found} occurrence(s) of \"{assignment}\", not the {occurrences} declared. " +
                "If a creation site was added or removed, change the count deliberately; if the assignment was " +
                "reworded, re-read whether it is still an account-creation site before re-declaring it.");

            Assert.True(Assignment.IsMatch(assignment),
                $"Declared exception \"{assignment}\" in {file} is not an assignment this guard would flag — " +
                "a stale entry that protects nothing.");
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

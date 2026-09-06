using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// FlowOS#5138. DEC-116 made <c>FlowOSUser.UserName</c> (the phone number) the account's identifier,
/// and the task's whole invariant is that a RESERVE authenticator — email/password, Google, Meta — can
/// sign a person back into an existing account but can never become a second path to change the key.
/// Changing the number is supposed to require proving a new Telegram binding (DEC-101's revoke-on-
/// rebind); no such path exists in code yet, so today the invariant holds a simpler way: NOTHING outside
/// account creation ever assigns <c>UserName</c> at all.
///
/// This is a source-level guard rather than a runtime one because there is no runtime behaviour to
/// exercise — the "refusal" this locks in is the ABSENCE of a capability, not a check that runs and
/// rejects an attempt. The guard exists so that whichever future change adds a phone-change path (the
/// DEC-101/DEC-116 rebind mechanism) is forced to widen this allowlist deliberately, with a reason,
/// rather than an incidental new `UserName = ...` assignment slipping in unnoticed the way a reserve-auth
/// bypass of the account key would.
/// </summary>
public sealed class AccountKeyImmutableOutsideCreationGuardTests
{
    private static readonly Regex Assignment = new(
        @"(?<!Normalized)\bUserName\s*=[^=]|\bSetUserNameAsync\s*\(",
        RegexOptions.Compiled);

    // Every file, and the exact line, allowed to assign FlowOSUser.UserName. Adding a name here is a
    // deliberate decision that a new caller may set the account's key — not a place to silence this test.
    private static readonly HashSet<(string File, int Line)> DeclaredExceptions = new()
    {
        // FlowOSUser.CreatePlatformUser / CreateTenantUser — the key is set once, at birth, from an
        // AccountPhoneKey the caller already validated. Account creation is the one moment a key may be
        // assigned because there is no prior value to protect yet.
        ("src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs", 102),
        ("src/Modules/Platform/FlowOS.Modules.Platform.Domain/Identity/FlowOSUser.cs", 113),

        // HandleChangeEmail's rollback: UpdateAsync failed after UserName was provisionally set to the
        // new email pre-#5135 shape, so this line restores the PREVIOUS value — it never introduces a
        // new one, and it is dead code on the post-#5135 phone-keyed path (email no longer touches
        // UserName going forward). Kept here rather than removed because removing dead rollback code is
        // its own change, not this one's.
        ("src/Web/FlowOS.Web/Account/AccountEndpoints.cs", 730),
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

                var lineNumber = i + 1;
                if (!DeclaredExceptions.Contains((relative, lineNumber)))
                    violations.Add($"{relative}:{lineNumber}: {lines[i].Trim()}");
            }
        }

        Assert.True(violations.Count == 0,
            "A new caller assigns FlowOSUser.UserName (the account's phone-number key) outside the " +
            "declared account-creation call sites. If this is a deliberate new phone-change path, it " +
            "must be reviewed against DEC-101/DEC-116 (does a reserve authenticator gain the power to " +
            "change the key?) and added to DeclaredExceptions with that reasoning — not silenced. " +
            "Found:\n" + string.Join('\n', violations));
    }

    // The allowlist itself must stay honest: an entry naming a line that no longer says what it claims
    // (moved, deleted, or the assignment removed) would let this test pass for the wrong reason.
    [Fact]
    public void EveryDeclaredException_StillAssignsUserNameOnThatExactLine()
    {
        var repoRoot = FindRepoRoot();

        foreach (var (file, line) in DeclaredExceptions)
        {
            var fullPath = Path.Combine(repoRoot, file);
            Assert.True(File.Exists(fullPath), $"Declared exception file no longer exists: {file}");

            var lines = File.ReadAllLines(fullPath);
            Assert.True(line >= 1 && line <= lines.Length,
                $"{file}:{line} is out of range ({lines.Length} lines) — the exception has drifted.");

            Assert.True(Assignment.IsMatch(lines[line - 1]),
                $"{file}:{line} no longer assigns UserName — remove this stale exception: {lines[line - 1].Trim()}");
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

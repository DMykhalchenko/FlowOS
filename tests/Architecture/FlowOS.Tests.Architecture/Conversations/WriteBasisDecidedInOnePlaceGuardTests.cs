using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Conversations;

/// <summary>
/// A2 (#7449), A0 note 4.2 — <c>Conversation.Send</c> takes a <c>WriteBasis</c> the caller decided from the two kernel
/// contracts. The aggregate cannot ask, and cannot tell a decided basis from a made-up one, so the guarantee that «a refusal
/// is never stored» holds only while exactly one place produces a basis: <c>WriteBasisPolicy</c>. A caller that wrote
/// <c>WriteBasis.Platform</c> because «the teacher is surely allowed» would send a message past the right to write.
///
/// So no file under <c>src/</c> other than the policy may name <c>WriteBasis.Platform</c> or <c>WriteBasis.Tenant</c>. The
/// guard also proves it can say no: it asserts the policy file itself IS found and names both values — a scan that matches
/// nothing anywhere would pass over a policy that had been renamed, and pass forever.
/// </summary>
public sealed class WriteBasisDecidedInOnePlaceGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly Regex Decided = new(@"\bWriteBasis\s*\.\s*(Platform|Tenant|Collaboration|RespondedToRequest)\b", RegexOptions.Compiled);

    private static readonly string PolicyFile = Path.Combine(
        "src", "Modules", "Conversations", "FlowOS.Modules.Conversations.Application", "WriteBasisPolicy.cs");

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    [Fact]
    public void ThePolicyFile_IsFound_AndNamesBothDecidedValues()
    {
        var path = Path.Combine(RepoRoot, PolicyFile);

        Assert.True(File.Exists(path), $"The policy moved or was renamed: {PolicyFile}. This guard must follow it, or it passes over nothing.");
        var hits = Decided.Matches(File.ReadAllText(path)).Select(m => m.Groups[1].Value).Distinct().Order().ToList();
        Assert.Equal(new[] { "Collaboration", "Platform", "RespondedToRequest", "Tenant" }, hits);
    }

    [Fact]
    public void NothingElse_NamesAPlatformOrTenantBasis()
    {
        var policy = Path.GetFullPath(Path.Combine(RepoRoot, PolicyFile));

        var offenders = SourceFiles()
            .Where(f => !string.Equals(Path.GetFullPath(f), policy, StringComparison.Ordinal))
            .Where(f => Decided.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A write basis is decided in ONE place — WriteBasisPolicy — and these files name WriteBasis.Platform, WriteBasis.Tenant or WriteBasis.Collaboration "
            + "themselves, which lets a send past the right to write (A0 note 4.2). Ask the policy instead:\n  "
            + string.Join("\n  ", offenders));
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

        throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}

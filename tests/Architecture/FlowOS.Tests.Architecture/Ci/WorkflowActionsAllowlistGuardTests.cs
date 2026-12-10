// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Ci;

/// <summary>
/// FlowOS#12542 item 8(h). Once the repository is public, a pull request from a fork runs the workflow files
/// of its own branch, so the actions a workflow may call are an attack surface. The repository's Actions
/// setting allows only the actions in `.github/actions-allowlist.txt`; this guard keeps the workflows and that
/// list in step: every `uses:` names a listed action pinned to a full 40-character commit SHA, and every
/// listed action is used — a stale line would keep an action allowed that nothing needs.
/// </summary>
public sealed class WorkflowActionsAllowlistGuardTests
{
    // `uses: owner/repo[/path]@ref` in a step, optionally after `- `, with a trailing comment allowed.
    private static readonly Regex UsesLine = new(
        @"^\s*(?:-\s*)?uses:\s*(?<target>[^\s#]+)", RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex PinnedRemoteAction = new(
        "^(?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+)(?:/[^@]+)?@[0-9a-f]{40}$", RegexOptions.Compiled);

    [Fact]
    public void EveryWorkflowActionIsAllowlistedAndShaPinned_AndEveryAllowlistedActionIsUsed()
    {
        var root = FindRepoRoot();
        var allowed = ReadAllowlist(root);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var offenders = new List<string>();

        foreach (var (file, target) in Uses(root))
        {
            var match = PinnedRemoteAction.Match(target);
            if (!match.Success)
            {
                offenders.Add($"{file}: `{target}` is not `owner/repo@<40-hex sha>`");
                continue;
            }

            var action = $"{match.Groups["owner"].Value}/{match.Groups["repo"].Value}";
            used.Add(action);
            if (!allowed.Contains(action))
                offenders.Add($"{file}: `{action}` is not in .github/actions-allowlist.txt");
        }

        Assert.NotEmpty(used);
        offenders.AddRange(allowed.Where(a => !used.Contains(a))
            .Select(a => $".github/actions-allowlist.txt: `{a}` is listed but no workflow uses it"));

        Assert.True(offenders.Count == 0,
            "The workflows and the Actions allowlist disagree. A new action needs a line in .github/actions-allowlist.txt "
            + "AND the same `owner/repo@*` pattern in the repository's Actions setting (the file's header says where):"
            + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void TheGuardCanSayNo()
    {
        Assert.Matches(PinnedRemoteAction, "actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1");
        Assert.DoesNotMatch(PinnedRemoteAction, "actions/checkout@v4");
        Assert.DoesNotMatch(PinnedRemoteAction, "actions/checkout@3d3c42e");
        Assert.DoesNotMatch(PinnedRemoteAction, "docker://alpine:3");
        Assert.DoesNotMatch(PinnedRemoteAction, "./.github/actions/local");
        Assert.Equal("actions/cache@55cc8345863c7cc4c66a329aec7e433d2d1c52a9",
            UsesLine.Match("      - uses: actions/cache@55cc8345863c7cc4c66a329aec7e433d2d1c52a9  # v6.1.0").Groups["target"].Value);
    }

    private static IEnumerable<(string File, string Target)> Uses(string root)
    {
        var github = Path.Combine(root, ".github");
        var files = Directory.EnumerateFiles(Path.Combine(github, "workflows"), "*.y*ml")
            .Concat(Directory.Exists(Path.Combine(github, "actions"))
                ? Directory.EnumerateFiles(Path.Combine(github, "actions"), "action.y*ml", SearchOption.AllDirectories)
                : []);

        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            var code = string.Join('\n', File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith('#')));
            foreach (Match m in UsesLine.Matches(code))
                yield return (relative, m.Groups["target"].Value.Trim('"', '\''));
        }
    }

    private static HashSet<string> ReadAllowlist(string root)
        => File.ReadAllLines(Path.Combine(root, ".github", "actions-allowlist.txt"))
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}

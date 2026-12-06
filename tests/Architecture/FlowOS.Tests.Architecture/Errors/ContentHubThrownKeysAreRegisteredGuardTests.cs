// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Tests.Architecture.Errors;

// #12278 — the content.* keys ContentHub throws as string literals had no DomainErrorCodes constant, so DomainErrorLocalizer
// answered "Error: content.blocks_required" to an editor; DomainErrorLocalizerTests walks the constants and could not see a literal
// that never became one. This guard walks the other end, as the Notifications one does (#8687): every dot-keyed
// InvalidOperationException a ContentHub source file throws must equal a DomainErrorCodes constant.
public sealed class ContentHubThrownKeysAreRegisteredGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private const string ModuleRelativeRoot = "src/Modules/ContentHub";

    // `new InvalidOperationException("some.key"` — the first argument may sit on the next line. Lowercase
    // dot-namespaced keys only: a prose message (a missing connection string) is not a domain error key.
    private static readonly Regex DotKeyedThrow = new(
        @"new\s+InvalidOperationException\(\s*""(?<key>[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+)""",
        RegexOptions.CultureInvariant);

    [Fact]
    public void EveryDotKeyedInvalidOperationExceptionInContentHubIsARegisteredDomainErrorCode()
    {
        var registered = RegisteredCodes();
        var thrown = ThrownKeys();

        var unregistered = thrown
            .Where(t => !registered.Contains(t.Key))
            .OrderBy(t => t.Key, StringComparer.Ordinal)
            .ThenBy(t => t.File, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            unregistered.Count == 0,
            $"[ERR-CONT-001] {unregistered.Select(u => u.Key).Distinct().Count()} ContentHub error key(s) are thrown "
            + "but have no DomainErrorCodes constant, so DomainErrorLocalizer answers \"Error: <code>\" (#8687):\n  "
            + string.Join("\n  ", unregistered.Select(u => $"{u.Key}  ({u.File})"))
            + "\nRemediation: add a constant to DomainErrorCodes, a uk and an en text to DomainErrorLocalizer, "
            + "and a field to DomainErrorFields.");
    }

    [Fact]
    public void TheScanFindsTheKeysTheModuleThrows()
    {
        var keys = ThrownKeys().Select(t => t.Key).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("content.blocks_required", keys);
        Assert.Contains("content.slug_taken", keys);
        Assert.Contains("content.block.url_too_long", keys);
        Assert.DoesNotContain(keys, key => key.Contains(' '));
    }

    private static List<(string Key, string File)> ThrownKeys()
    {
        var root = Path.Combine(RepoRoot, ModuleRelativeRoot);
        var found = new List<(string, string)>();

        foreach (var path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var normalized = path.Replace('\\', '/');
            if (normalized.Contains("/bin/") || normalized.Contains("/obj/")) continue;

            var relative = Path.GetRelativePath(RepoRoot, path).Replace('\\', '/');
            foreach (Match match in DotKeyedThrow.Matches(File.ReadAllText(path)))
                found.Add((match.Groups["key"].Value, relative));
        }

        return found;
    }

    private static HashSet<string> RegisteredCodes()
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        Collect(typeof(DomainErrorCodes));
        return codes;

        void Collect(Type type)
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy))
            {
                if (field is { IsLiteral: true, FieldType.FullName: "System.String" })
                    codes.Add((string)field.GetRawConstantValue()!);
            }

            foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.Static))
                Collect(nested);
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}

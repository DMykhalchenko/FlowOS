// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Tests.Architecture.Errors;

// #8687 (AUD-NOTI-008) — fourteen keys thrown by the Notifications module as string literals had no entry
// under BuildingBlocks, so DomainErrorLocalizer answered "Error: <code>" for them and HttpStatusFor fell to
// 422. DomainErrorLocalizerTests walks the DomainErrorCodes constants, so a literal that never became a
// constant is invisible to it. This guard walks the other end: every dot-keyed InvalidOperationException a
// Notifications source file throws must equal a DomainErrorCodes constant. The Domain layer cannot reference
// BuildingBlocks.Application, which is why the module throws literals — the registry is what pins them.
public sealed class NotificationsThrownKeysAreRegisteredGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private const string ModuleRelativeRoot = "src/Modules/Notifications";

    // `new InvalidOperationException("some.key"` — the first argument may sit on the next line. Lowercase
    // dot-namespaced keys only: a prose message (a missing connection string) is not a domain error key.
    private static readonly Regex DotKeyedThrow = new(
        @"new\s+InvalidOperationException\(\s*""(?<key>[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+)""",
        RegexOptions.CultureInvariant);

    [Fact]
    public void EveryDotKeyedInvalidOperationExceptionInNotificationsIsARegisteredDomainErrorCode()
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
            $"[ERR-NOTI-001] {unregistered.Select(u => u.Key).Distinct().Count()} Notifications error key(s) are thrown "
            + "but have no DomainErrorCodes constant, so DomainErrorLocalizer answers \"Error: <code>\" (#8687):\n  "
            + string.Join("\n  ", unregistered.Select(u => $"{u.Key}  ({u.File})"))
            + "\nRemediation: add a constant to DomainErrorCodes, a uk and an en text to DomainErrorLocalizer, "
            + "and a field to DomainErrorFields.");
    }

    [Fact]
    public void TheScanFindsTheKeysTheModuleThrows()
    {
        var keys = ThrownKeys().Select(t => t.Key).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("notification.duplicate_request", keys);
        Assert.Contains("push_subscription.field_too_long", keys);
        Assert.Contains("action_item.recipient_required", keys);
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

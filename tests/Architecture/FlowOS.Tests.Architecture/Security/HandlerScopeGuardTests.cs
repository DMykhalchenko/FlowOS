// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Tests.Architecture.Platform;

namespace FlowOS.Tests.Architecture.Security;

// Pentest A (#9891, OWASP A01): «every command/query handler checks the tenant and the role».
//
// A handler cannot check a tenant it is never told. So the guard asks the question that can be answered from the types: does the request
// (or an argument of Handle) carry the scope it is meant to be checked against — a TenantId, a PlatformActorId, or a member named for
// a person/owner/recipient/subject? A handler that carries none of them is either legitimately scope-free (a platform operator
// action, an inbound webhook, a public read, a scheduled job, an account merge) or addressed only by an id whose owner is read from the
// loaded aggregate; both are NAMED in HandlerScopeAllowlist.txt with a reason key, and the list may only shrink.
//
// The role half is held where the role is read: the Razor pages by RazorRoleAuthorizationGuardTests, the endpoints by
// AnonymousAccountDoorsCarryARateLimitTests and the endpoint authorization rules; the cross-tenant refusal of the critical flows is the
// integration tests of this task's second layer.
public sealed class HandlerScopeGuardTests
{
    private const string AllowlistFile = "HandlerScopeAllowlist.txt";

    private static readonly Regex ScopeMemberName = new(
        "(ActorId|SubjectId|Subject|RecipientId|OwnerId|Owner|PractitionerId|StudentId|ClientId|TenantId|StudioId|InstructorId|Actor|Recipient|Payee|Payer)$",
        RegexOptions.Compiled);

    // A handler of these shapes is scope-free by its nature, not by an omission: the caller is the platform, a job or a provider.
    private static readonly Regex ScopeFreeByNature = new(
        "ForOperator|OnMerge|^(Expire|Lapse|Purge|Reconcile|Sweep)|Callback|ByValue|BySlug|IsSlugAvailable|^Search|^GetPublic|PersonalLink|InvitationPreview",
        RegexOptions.Compiled);

    internal static readonly IReadOnlyDictionary<string, string> Reasons = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["platform-scope"] = "platform-scoped (DEC-011): no tenant exists for the caller; the role or the actor is gated where it enters — the operator console, the privacy and feedback flows",
        ["person-addressed"] = "addressed to a person (PlatformActorId aggregate): the caller supplies the person it acts as, the page or endpoint binds it to the signed-in actor",
        ["public-read"] = "a public read: what is published is meant for anyone, and the query returns only the published projection",
        ["bearer-token"] = "a third-party app call: the token is the whole identity, and the handler reads the studio from the installation it belongs to (ADR-0028)",
        ["inbound-webhook"] = "an inbound provider call: authenticated by the provider's signature at the endpoint, not by a signed-in user",
        ["id-addressed"] = "addressed by an id whose tenant is read from the loaded aggregate, not from the request — the audit of these is the open part of OWASP A01 (docs/security/owasp-review-m4.md)",
    };

    private static List<(string Handler, string Module)> HandlersWithoutScope()
    {
        var found = new List<(string, string)>();
        var total = 0;
        foreach (var asm in ScopeMemberScan.FlowOsAssemblies.Where(a => (a.GetName().Name ?? string.Empty).Contains(".Application", StringComparison.Ordinal)))
        {
            Type[] types;
            try
            {
                types = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = [.. e.Types.OfType<Type>()];
            }

            foreach (var type in types.Where(t => t is { IsClass: true, IsAbstract: false } && t.Name.EndsWith("Handler", StringComparison.Ordinal)))
            {
                var handle = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(m => m.Name is "Handle" or "HandleAsync" or "ExecuteAsync" && m.GetParameters().Length > 0);
                if (handle is null)
                {
                    continue;
                }

                total++;
                var parameters = handle.GetParameters().Select(p => p.ParameterType).ToArray();
                var scoped = parameters.Any(CarriesScope) || ScopeFreeByNature.IsMatch(type.Name);
                if (!scoped)
                {
                    found.Add((type.Name, (asm.GetName().Name ?? string.Empty).Replace("FlowOS.Modules.", string.Empty, StringComparison.Ordinal).Replace(".Application", string.Empty, StringComparison.Ordinal)));
                }
            }
        }

        Assert.True(total > 600, $"found only {total} handlers — the scan is not scanning, and 'no handler lacks a scope' would pass over an empty set");
        return found;
    }

    private static bool CarriesScope(Type parameter) =>
        parameter == typeof(TenantId)
        || parameter == typeof(PlatformActorId)
        || Nullable.GetUnderlyingType(parameter) == typeof(TenantId)
        || ScopeMemberScan.MembersOfType<TenantId>(parameter).Count > 0
        || ScopeMemberScan.MembersOfType<PlatformActorId>(parameter).Count > 0
        || parameter.GetProperties().Any(p => ScopeMemberName.IsMatch(p.Name));

    [Fact]
    public void TheScan_RecognisesAScopedHandler_AndAnUnscopedOne()
    {
        var unscoped = HandlersWithoutScope().Select(h => h.Handler).ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain("CreateBookingHandler", unscoped);
        Assert.Contains("MergeAccountsHandler", unscoped);
    }

    [Fact]
    public void NoHandlerLosesItsScope_AndNoScopedOneStaysOnTheAllowlist()
    {
        var allowlist = ReadAllowlist();
        var unscoped = HandlersWithoutScope().Select(h => h.Handler).ToHashSet(StringComparer.Ordinal);

        var added = unscoped.Except(allowlist.Keys).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var stale = allowlist.Keys.Where(k => !unscoped.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

        Assert.True(
            added.Count == 0,
            "These handlers take no tenant, actor, owner or subject, so nothing in their request says whose data they touch (OWASP A01): "
            + string.Join(", ", added)
            + $". Give the request its scope, or — if the handler is scope-free by nature — add it to {AllowlistFile} with a reason key ({string.Join(" | ", Reasons.Keys)}).");

        Assert.True(
            stale.Count == 0,
            $"These are listed in {AllowlistFile} but carry a scope now or no longer exist: " + string.Join(", ", stale) + ". Remove them — the list may only shrink.");
    }

    [Fact]
    public void EveryAllowlistedHandler_NamesAKnownReason()
    {
        var unknown = ReadAllowlist().Where(e => !Reasons.ContainsKey(e.Value)).Select(e => $"{e.Key} → '{e.Value}'").ToList();

        Assert.True(unknown.Count == 0, "Unknown reason key: " + string.Join("; ", unknown) + $". Known: {string.Join(", ", Reasons.Keys)}.");
    }

    private static Dictionary<string, string> ReadAllowlist()
    {
        var path = Path.Combine(AppContext.BaseDirectory, AllowlistFile);
        if (!File.Exists(path))
        {
            path = Path.Combine(FindRepoRoot(), "tests/Architecture/FlowOS.Tests.Architecture", AllowlistFile);
        }

        return File.ReadAllLines(path)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t', 2))
            .ToDictionary(p => p[0], p => p.Length > 1 ? p[1] : string.Empty, StringComparer.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}

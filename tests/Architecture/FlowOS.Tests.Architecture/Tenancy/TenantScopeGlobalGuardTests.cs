// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.Architecture.Web;
namespace FlowOS.Tests.Architecture.Tenancy;

// #4629 — TenantScope.Global lets a caller step outside per-tenant isolation deliberately
// (TenantScopeGuard.RequireGlobal asserts it explicitly rather than merely allowing it by
// omission). That is exactly the shape a cross-tenant defect hides behind if it is left to look
// ordinary: nothing else in the codebase distinguishes "this query spans every tenant on purpose"
// from "this query forgot to scope". So every caller of TenantScope.Global is named here, and a
// new one added to the allowlist without discussion is the finding this guard exists to catch.
//
// Today's entrants are PersonalDataProjectionBackfillJob, the one-time export-backfill job
// (#4629): it MUST see every actor across every tenant to backfill a complete personal-data
// projection, confines the scope to its own call (entered and disposed in one `using`), and is
// reachable from nowhere but the Web composition root's startup path — not from any request; and
// CrmClientPhoneNormalization (#5795), the same shape for crm.clients.phone — every existing row
// across every tenant, same confinement, same startup-only reach; and ClientOriginBackfillJob (#8286 step 2b), the one-time fill of crm.clients.origin from the
// bookings and purchases of every tenant, the same confinement and reach, with a mark that stops the second start. And ClientAccountPhoneBackfillJob (#11044), the one-time fill of a blank crm.clients.phone
// from the confirmed phone of the linked account, for every tenant, the same confinement, reach and mark.
public sealed class TenantScopeGlobalGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // File-relative to RepoRoot. Adding a name here without a matching design review is the
    // violation — see the class remarks.
    private static readonly HashSet<string> AllowedCallers = new(StringComparer.Ordinal)
    {
        "src/Web/FlowOS.Web/Privacy/PersonalDataProjectionBackfillJob.cs",
        "src/Web/FlowOS.Web/CRM/CrmClientPhoneNormalization.cs",
        "src/Web/FlowOS.Web/CRM/ClientOriginBackfillJob.cs",
        "src/Web/FlowOS.Web/CRM/ClientAccountPhoneBackfillJob.cs",
    };

    [Fact]
    public void OnlyTheAllowlistedJobEntersTenantScopeGlobal()
    {
        var srcRoot = Path.Combine(RepoRoot, "src");
        var offenders = new List<string>();

        foreach (var file in WebSources.Enumerate(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            if (!text.Contains("TenantScope.Global", StringComparison.Ordinal))
            {
                continue;
            }

            var relative = WebSources.Relative(RepoRoot, file).Replace('\\', '/');

            // TenantScope.cs itself defines the member; that is not a call.
            if (relative.EndsWith("Tenancy/TenantScope.cs", StringComparison.Ordinal))
            {
                continue;
            }

            if (!AllowedCallers.Contains(relative))
            {
                offenders.Add(relative);
            }
        }

        Assert.True(
            offenders.Count == 0,
            "TenantScope.Global (cross-tenant access) used outside the allowlist, and not recorded as an "
            + $"explicit exception: {string.Join(", ", offenders)}. If this is deliberate, add it to "
            + "TenantScopeGlobalGuardTests.AllowedCallers with a reason.");
    }

    [Fact]
    public void EveryAllowlistedCallerStillExists()
    {
        foreach (var relative in AllowedCallers)
        {
            var path = Path.Combine(RepoRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(path), $"Allowlisted caller no longer exists: {relative}");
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

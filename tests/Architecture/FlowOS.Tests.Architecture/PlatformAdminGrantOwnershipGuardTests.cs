// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.Architecture.Web;
namespace FlowOS.Tests.Architecture;

// #5721 — the escalation this guards against was not a code defect: `PlatformAdminSeeder` was and
// remains the ONLY thing in the product that grants `FlowOSRoles.PlatformAdmin` (its own tests already
// cover its contract exhaustively). What actually happened is that a scoped, announced, one-off staging
// DB write — made 2026-09-08 to unblock a manual QA row — granted the role directly to the demo-stand
// host account (`stand.host@demo.flowos.ua`, `docs/process/manual-qa-checklist.md`) and nothing ever
// revoked it. That account's password is documented verbatim in `.claude/skills/verify/SKILL.md`, a
// tracked file headed for public release (#1080), so the grant sat as a live platform-admin escalation
// behind nothing but Cloudflare Access until this issue removed it by hand on staging.
//
// A manual database mutation cannot be guarded by a unit test — there is no code path to assert against.
// What CAN be guarded, and is the actual adjacent risk, is a seed SCENARIO acquiring the same shape in
// code: `ISeedScenario` implementations run in every environment the seeder is wired into (including
// staging's `reference` profile), so a future scenario that grants `PlatformAdmin` to a demo/seed account
// would reintroduce this exact class of exposure — a scripted, silent path to the same escalation, not a
// one-off. This guard fails the build if that ever happens.
public sealed class PlatformAdminGrantOwnershipGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private const string SeedingDirectory = "src/Web/FlowOS.Web/Seeding";

    [Fact]
    public void NoSeedScenarioFile_MentionsPlatformAdmin()
    {
        var seedingDir = Path.Combine(RepoRoot, SeedingDirectory);
        Assert.True(Directory.Exists(seedingDir), $"expected seeding directory at {seedingDir}");

        var offenders = WebSources.Enumerate(seedingDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("PlatformAdmin", StringComparison.Ordinal))
            .Select(f => WebSources.Relative(RepoRoot, f))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A seed scenario under " + SeedingDirectory + " references PlatformAdmin. Granting the "
            + "PlatformAdmin role belongs to PlatformAdminSeeder alone (Platform:Admins configuration, "
            + "which is auditable and controlled per environment) — a demo/reference seed scenario "
            + "granting it directly would run on staging too and reproduce the #5721 escalation as a "
            + "scripted default instead of a one-off manual mistake:\n  " + string.Join("\n  ", offenders));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}

using System.Xml.Linq;

namespace FlowOS.Tests.Architecture;

// flowos-ops#1554. This repository declares one package source and has for a long time, which is why
// `docs/process/build-warning-audit.md` once concluded that NU1507 "does not reproduce". It
// reproduced, and the reasoning failed in a way worth guarding rather than remembering.
//
// A build node must register the GitHub Packages feed to install the CLI — credentials can only be
// stored on a registered source — so the machine ends up with two sources and no
// `packageSourceMapping`. NU1507 then fires, and the CI restore step promotes it to an error on every
// csproj. On DESKTOP-1B0B89L, 2026-09-01, four consecutive runs died at `restore`, taking FlowOS#4850
// and FlowOS#4852 with them, while the node reported itself healthy in every way the tooling can see.
//
// THE LOCATION IS THE HALF THAT WAS WRONG HERE, and it is invisible: the config lived at
// `.nuget/NuGet.Config`, but NuGet's config walk visits each DIRECTORY from the project upward and a
// `.nuget` subfolder is not on that path. Measured with an isolated HOME carrying a two-source user
// config: shield under `.nuget/`, both sources visible; shield at the root, one. `dev.ps1` named the
// file on the command line, so every local build behaved exactly as documented — and CI, which runs a
// bare `dotnet restore`, was never covered at all. A shield that is only read by the one caller that
// names it is indistinguishable from a working one until something else restores.
public class NuGetSourceShieldTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static XElement PackageSources()
    {
        var path = Path.Combine(RepoRoot, "NuGet.Config");

        Assert.True(
            File.Exists(path),
            "NuGet.Config must sit at the REPOSITORY ROOT. NuGet's config walk does not descend into " +
            ".nuget/, so a shield placed there is read only by callers that name it explicitly — not " +
            "by the CI restore step, which is the one that fails (flowos-ops#1554).");

        var sources = XDocument.Load(path).Root?.Element("packageSources");
        Assert.NotNull(sources);
        return sources!;
    }

    [Fact]
    public void TheRootConfigClearsInheritedSources()
    {
        Assert.NotNull(PackageSources().Element("clear"));
    }

    // One source removes the failure class instead of patching an instance: NU1507 asks which source a
    // package should come from, which has no meaning with a single source. The existing decision not to
    // add a blanket `* -> nuget.org` mapping stands — it would be inert here. This fails on the ADDITION
    // of a second source instead, which is the moment the mapping starts to matter.
    [Fact]
    public void ExactlyOneSourceSurvives_OrAMappingMustAccompanyTheSecond()
    {
        var added = PackageSources().Elements("add").ToList();

        if (added.Count > 1)
        {
            var mapping = XDocument.Load(Path.Combine(RepoRoot, "NuGet.Config"))
                .Root?.Element("packageSourceMapping");

            Assert.True(
                mapping is not null,
                $"{added.Count} package sources are declared with no packageSourceMapping — this is the " +
                "NU1507 shape that took the Windows build node down (flowos-ops#1554). Add the mapping, " +
                "or keep a single source.");
            return;
        }

        Assert.Single(added);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}

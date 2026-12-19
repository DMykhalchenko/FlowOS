// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// net11 epic 1, row 1.6 (#11830, ADR-0033): the UI is moving to the Razor class library FlowOS.Web.UI, and the host finds a page declared there through the Router's AdditionalAssemblies. Until a page lives
// in the library nothing in a running host shows whether that wiring holds, so it is held here: the host references the library, the Router is handed its assembly, and the library points at neither the
// host nor a module's Infrastructure (row 1.8 widens this to the full boundary list).
public sealed class UiClassLibraryWiringTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([RepoRoot, .. path]));

    [Fact]
    public void TheHost_ReferencesTheUiClassLibrary()
    {
        var csproj = Read("src", "Web", "FlowOS.Web", "FlowOS.Web.csproj");

        Assert.Matches(@"ProjectReference Include=""\.\.[\\/]FlowOS\.Web\.UI[\\/]FlowOS\.Web\.UI\.csproj""", csproj);
    }

    [Fact]
    public void TheRouter_IsHandedTheUiAssembly_SoAPageDeclaredThereIsRoutable()
    {
        var routes = Read("src", "Web", "FlowOS.Web", "Components", "Routes.razor");

        Assert.Contains("AdditionalAssemblies=\"s_additionalAssemblies\"", routes, StringComparison.Ordinal);
        Assert.Contains("[FlowOS.Web.UI.UiAssembly.Assembly]", routes, StringComparison.Ordinal);
    }

    [Fact]
    public void TheEndpoint_IsMappedWithTheUiAssembly_SoADirectUrlOfALibraryPageIsNot404()
    {
        var program = Read("src", "Web", "FlowOS.Web", "Program.cs");

        Assert.Contains(".AddAdditionalAssemblies(FlowOS.Web.UI.UiAssembly.Assembly)", program, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSharedStylesheets_LiveInTheUiClassLibrary_AndAreServedAtTheirOldUrl()
    {
        foreach (var file in new[] { "app.css", "radzen-theme.css", "poster-print.css" })
        {
            Assert.True(File.Exists(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", file)), file + " is in the library");
            Assert.False(File.Exists(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "wwwroot", "css", file)), file + " is no longer in the host");
        }

        Assert.Contains("<StaticWebAssetBasePath>/</StaticWebAssetBasePath>", Read("src", "Web", "FlowOS.Web.UI", "FlowOS.Web.UI.csproj"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheUiClassLibrary_ReferencesNeitherTheHostNorAnyInfrastructure()
    {
        var csproj = Read("src", "Web", "FlowOS.Web.UI", "FlowOS.Web.UI.csproj");

        var references = Regex.Matches(csproj, @"ProjectReference Include=""([^""]+)""").Select(m => m.Groups[1].Value).ToArray();

        Assert.DoesNotContain(references, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, r => r.EndsWith("FlowOS.Web.csproj", StringComparison.OrdinalIgnoreCase));
    }

    // ADR-0033 point 1: Contracts carries the clients' interfaces and data, so it reaches neither the infrastructure nor ASP.NET Core nor either side of the boundary it describes.
    [Fact]
    public void TheContractsAssembly_ReferencesNoInfrastructureNoFrameworkAndNeitherHostNorUi()
    {
        var csproj = Read("src", "Web", "FlowOS.Web.Contracts", "FlowOS.Web.Contracts.csproj");

        var references = Regex.Matches(csproj, @"ProjectReference Include=""([^""]+)""").Select(m => m.Groups[1].Value).ToArray();

        Assert.NotEmpty(references);
        Assert.DoesNotContain(references, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, r => r.EndsWith("FlowOS.Web.csproj", StringComparison.OrdinalIgnoreCase) || r.EndsWith("FlowOS.Web.UI.csproj", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("FrameworkReference", csproj);
    }

    [Fact]
    public void TheUiClassLibraryAndTheHost_BothReferenceTheContractsAssembly()
    {
        Assert.Contains(@"FlowOS.Web.Contracts\FlowOS.Web.Contracts.csproj", Read("src", "Web", "FlowOS.Web.UI", "FlowOS.Web.UI.csproj"));
        Assert.Contains(@"FlowOS.Web.Contracts\FlowOS.Web.Contracts.csproj", Read("src", "Web", "FlowOS.Web", "FlowOS.Web.csproj"));
    }

    // ADR-0033 point 4: Contracts reaches Platform.Domain through Platform.Application, so the identity model must not drag the ASP.NET Core framework into a project built for the shell.
    [Fact]
    public void PlatformDomain_TakesNoAspNetCoreFrameworkReference()
    {
        var csproj = Read("src", "Modules", "Platform", "FlowOS.Modules.Platform.Domain", "FlowOS.Modules.Platform.Domain.csproj");

        Assert.DoesNotContain("Microsoft.AspNetCore.App", csproj);
        Assert.Contains("Microsoft.Extensions.Identity.Stores", csproj);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}

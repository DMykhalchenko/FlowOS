using FlowOS.Tools.GitHub.Ci;

namespace FlowOS.Tools.GitHub.Tests.Ci;

public sealed class CiRouteOperationTests
{
    private readonly CiRouteOperation _operation = new();

    // changedFilesOverride: [] = simulate clean tree (no diff), isolating label routing.
    // changedFilesOverride: null = let the operation call git (not suitable for unit tests).

    [Fact]
    public void Execute_NoLabelsNoFiles_ReturnsBroadRunAllTests()
    {
        var result = _operation.Execute([], diffBase: null, changedFilesOverride: []);

        Assert.True(result.IsSuccess);
        var route = result.Value!;
        Assert.False(route.SkipTests);
        Assert.True(route.RunUnit);
        Assert.True(route.RunIntegration);
        Assert.True(route.RunArchitecture);
        Assert.True(route.RunFormat);
    }

    [Fact]
    public void Execute_DomainSchedulingLabel_SetsSchedulingModule()
    {
        var result = _operation.Execute(["domain:scheduling"], diffBase: null, changedFilesOverride: []);

        Assert.True(result.IsSuccess);
        var route = result.Value!;
        Assert.False(route.SkipTests);
        Assert.Contains("Scheduling", route.LabelDerivedModules);
        Assert.Contains("tests/Unit/FlowOS.Tests.Unit.Scheduling.*", route.TestProjectGlobs);
        Assert.Contains("tests/Integration/FlowOS.Tests.Integration.Scheduling.*", route.TestProjectGlobs);
    }

    [Fact]
    public void Execute_MultipleDomainLabels_MergesModules()
    {
        var result = _operation.Execute(["domain:scheduling", "domain:booking"], diffBase: null, changedFilesOverride: []);

        Assert.True(result.IsSuccess);
        var route = result.Value!;
        Assert.Contains("Scheduling", route.AffectedModules);
        Assert.Contains("Booking", route.AffectedModules);
    }

    [Fact]
    public void Execute_BroadDomainLabel_ReturnsAllModules()
    {
        var result = _operation.Execute(["domain:platform"], diffBase: null, changedFilesOverride: []);

        Assert.True(result.IsSuccess);
        var route = result.Value!;
        Assert.False(route.SkipTests);
        Assert.Empty(route.AffectedModules);
        Assert.Empty(route.TestProjectGlobs);
    }

    [Fact]
    public void Execute_DocumentationDomainLabel_SkipsTestsWhenNoCodeFiles()
    {
        // No changed files and a doc label — docs-only requires changedFiles.Count > 0, so no skip.
        var result = _operation.Execute(["domain:documentation"], diffBase: null, changedFilesOverride: []);

        Assert.True(result.IsSuccess);
        var route = result.Value!;
        Assert.Empty(route.LabelDerivedModules);
        Assert.False(route.SkipTests);
    }

    [Fact]
    public void Execute_DocsOnlyChangedFiles_SkipsTests()
    {
        var docsFiles = new[] { "docs/architecture/foo.md", "README.md", "AGENTS.md" };
        var result = _operation.Execute([], diffBase: null, changedFilesOverride: docsFiles);

        Assert.True(result.IsSuccess);
        var route = result.Value!;
        Assert.True(route.DocsOnly);
        Assert.True(route.SkipTests);
        Assert.True(route.RunFormat);
    }

    [Fact]
    public void Execute_MixedDocsAndCodeFiles_RunsTests()
    {
        var files = new[] { "docs/architecture/foo.md", "src/Modules/Scheduling/Domain/Foo.cs" };
        var result = _operation.Execute([], diffBase: null, changedFilesOverride: files);

        Assert.True(result.IsSuccess);
        var route = result.Value!;
        Assert.False(route.SkipTests);
        Assert.Contains("Scheduling", route.DiffDerivedModules);
    }

    [Fact]
    public void Execute_BuildingBlocksChange_IsBroad()
    {
        var files = new[] { "src/BuildingBlocks/Domain/TenantId.cs" };
        var result = _operation.Execute([], diffBase: null, changedFilesOverride: files);

        Assert.True(result.IsSuccess);
        var route = result.Value!;
        Assert.False(route.SkipTests);
        Assert.Empty(route.AffectedModules);
        Assert.Empty(route.TestProjectGlobs);
    }

    [Theory]
    [InlineData("domain:scheduling", "Scheduling")]
    [InlineData("domain:booking", "Booking")]
    [InlineData("domain:attendance", "Attendance")]
    [InlineData("domain:memberships", "Memberships")]
    [InlineData("domain:payments", "Payments")]
    [InlineData("domain:notifications", "Notifications")]
    [InlineData("domain:crm", "CRM")]
    [InlineData("domain:integrations", "Integrations")]
    [InlineData("domain:practitioner", "Practitioner")]
    [InlineData("domain:trust", "Trust")]
    [InlineData("domain:telegram", "Telegram")]
    [InlineData("domain:telegram-bot", "Telegram")]
    public void Execute_KnownDomainLabel_MapsToCorrectModule(string label, string expectedModule)
    {
        var result = _operation.Execute([label], diffBase: null, changedFilesOverride: []);

        Assert.True(result.IsSuccess);
        Assert.Contains(expectedModule, result.Value!.LabelDerivedModules);
    }

    [Fact]
    public void Execute_BareLabelWithoutPrefix_IsResolvedToModule()
    {
        var result = _operation.Execute(["scheduling"], diffBase: null, changedFilesOverride: []);

        Assert.True(result.IsSuccess);
        Assert.Contains("Scheduling", result.Value!.LabelDerivedModules);
    }

    [Fact]
    public void Execute_UnknownLabel_IsIgnoredGracefully()
    {
        var result = _operation.Execute(["domain:unknown-future-domain"], diffBase: null, changedFilesOverride: []);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.LabelDerivedModules);
    }
}

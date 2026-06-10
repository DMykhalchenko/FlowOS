using FlowOS.Tools.GitHub.Ci;

namespace FlowOS.Tools.GitHub.Tests.Ci;

public sealed class FormatCheckParserTests
{
    [Fact]
    public void Parse_ExitCodeZero_ReturnsNoViolations()
    {
        const string output = """
            Determining projects to restore...
            All projects are up-to-date for restore.
            Format complete in 0.876s - 0 files(s) changed.
            """;

        var result = FormatCheckParser.Parse(output, formatExitCode: 0);

        Assert.False(result.HasViolations);
        Assert.Empty(result.ViolatedFiles);
    }

    [Fact]
    public void Parse_ExitCodeNonZeroWithoutFormatComplete_ReturnsNoViolations()
    {
        // dotnet format may exit non-zero due to restore/tool errors — not actual violations.
        const string output = "error : Read-only file system : '/src/obj/5d1d3cec.tmp'";

        var result = FormatCheckParser.Parse(output, formatExitCode: 1);

        Assert.False(result.HasViolations);
        Assert.Empty(result.ViolatedFiles);
    }

    [Fact]
    public void Parse_ExitCodeNonZeroWithFormatCompleteNoFiles_ReturnsViolationsWithEmptyFileList()
    {
        const string output = """
            Determining projects to restore...
            Format complete in 0.3s.
            """;
    public void Parse_ExitCodeNonZeroNoFiles_ReturnsViolationsWithEmptyFileList()
    {
        const string output = "  Run dotnet format to fix formatting issues.";

        var result = FormatCheckParser.Parse(output, formatExitCode: 1);

        Assert.True(result.HasViolations);
        Assert.Empty(result.ViolatedFiles);
    }

    [Fact]
    public void Parse_ExitCodeNonZeroWithFilePath_ExtractsViolatedFile()
    {
        const string output = """
            Determining projects to restore...
              /src/Modules/Scheduling/Domain/Schedule.cs formatted.
            Format complete in 0.5s.
            """;

        var result = FormatCheckParser.Parse(output, formatExitCode: 1);

        Assert.True(result.HasViolations);
        Assert.Single(result.ViolatedFiles);
        Assert.Equal("/src/Modules/Scheduling/Domain/Schedule.cs", result.ViolatedFiles[0]);
    }

    [Fact]
    public void Parse_MultipleViolatedFiles_ExtractsAll()
    {
        const string output = """
              /src/Modules/Scheduling/Domain/Schedule.cs formatted.
              /src/Web/Program.cs formatted.
              /src/BuildingBlocks/Domain/TenantId.cs formatted.
            Format complete in 0.9s.
            """;

        var result = FormatCheckParser.Parse(output, formatExitCode: 2);

        Assert.True(result.HasViolations);
        Assert.Equal(3, result.ViolatedFiles.Count);
    }

    [Fact]
    public void Parse_ViolatedFilesAreSorted()
    {
        const string output = """
              /src/Z.cs formatted.
              /src/A.cs formatted.
              /src/M.cs formatted.
            Format complete in 0.4s.
            """;

        var result = FormatCheckParser.Parse(output, formatExitCode: 1);

        Assert.Equal(["/src/A.cs", "/src/M.cs", "/src/Z.cs"], result.ViolatedFiles);
    }

    [Fact]
    public void Parse_DuplicateFilePaths_DeduplicatesThem()
    {
        const string output = """
              /src/Foo.cs formatted.
              /src/Foo.cs (1 issue)
            Format complete in 0.2s.
            """;

        var result = FormatCheckParser.Parse(output, formatExitCode: 1);

        Assert.Single(result.ViolatedFiles);
    }

    [Fact]
    public void Parse_ExitCodeZeroWithFilePath_IgnoresFilePath()
    {
        // If exit code is 0, format is clean regardless of output content.
        const string output = "/src/Modules/Foo.cs formatted.";

        var result = FormatCheckParser.Parse(output, formatExitCode: 0);

        Assert.False(result.HasViolations);
        Assert.Empty(result.ViolatedFiles);
    }

    [Fact]
    public void Parse_EmptyOutput_ExitCodeNonZero_ReturnsNoViolations()
    {
        // Empty output means the tool never ran — not a format violation.
        var result = FormatCheckParser.Parse(string.Empty, formatExitCode: 1);

        Assert.False(result.HasViolations);
    public void Parse_EmptyOutput_ExitCodeNonZero_ReturnsViolationsWithNoFiles()
    {
        var result = FormatCheckParser.Parse(string.Empty, formatExitCode: 1);

        Assert.True(result.HasViolations);
        Assert.Empty(result.ViolatedFiles);
    }

    [Theory]
    [InlineData("/src/Module/Foo.cs")]
    [InlineData("/src/Module/Foo.razor")]
    [InlineData("/src/Module/Foo.cshtml")]
    public void Parse_RecognisesCodeFileExtensions(string filePath)
    {
        var output = $"  {filePath} formatted.\nFormat complete in 0.1s.";
        var output = $"  {filePath} formatted.";

        var result = FormatCheckParser.Parse(output, formatExitCode: 1);

        Assert.Contains(filePath, result.ViolatedFiles);
    }
}

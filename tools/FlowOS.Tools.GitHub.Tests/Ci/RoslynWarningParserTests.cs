using FlowOS.Tools.GitHub.Ci;

namespace FlowOS.Tools.GitHub.Tests.Ci;

public sealed class RoslynWarningParserTests
{
    [Fact]
    public void Parse_EmptyOutput_ReturnsZeroWarnings()
    {
        var result = RoslynWarningParser.Parse(string.Empty);

        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.TopCodes);
    }

    [Fact]
    public void Parse_OutputWithNoWarnings_ReturnsZeroWarnings()
    {
        const string output = """
            Build started...
            Restore complete (0.3s)
            Build succeeded.
              0 Warning(s)
              0 Error(s)
            """;

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.TopCodes);
    }

    [Fact]
    public void Parse_SingleCSharpWarning_CountsCorrectly()
    {
        const string output = """
            /src/Modules/Scheduling/Domain/Schedule.cs(45,9): warning CS0168: The variable 'e' is declared but never used [/src/proj.csproj]
            Build succeeded.
              1 Warning(s)
            """;

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.TopCodes);
        Assert.Equal("CS0168", result.TopCodes[0].Code);
        Assert.Equal(1, result.TopCodes[0].Count);
    }

    [Fact]
    public void Parse_MultipleDistinctCodes_ReturnsTopCodesSortedByCount()
    {
        var output = string.Join(Environment.NewLine,
            "/src/A.cs(1,1): warning CA1031: Do not catch general exception types [proj.csproj]",
            "/src/B.cs(2,1): warning CA1031: Do not catch general exception types [proj.csproj]",
            "/src/C.cs(3,1): warning CS0618: 'Foo' is obsolete [proj.csproj]");

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(2, result.TopCodes.Count);
        Assert.Equal("CA1031", result.TopCodes[0].Code);
        Assert.Equal(2, result.TopCodes[0].Count);
        Assert.Equal("CS0618", result.TopCodes[1].Code);
        Assert.Equal(1, result.TopCodes[1].Count);
    }

    [Fact]
    public void Parse_IdeWarning_IsRecognized()
    {
        const string output = "/src/Foo.cs(5,3): warning IDE0059: Unnecessary assignment of a value [proj.csproj]";

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal("IDE0059", result.TopCodes[0].Code);
    }

    [Fact]
    public void Parse_MsbuildInfrastructureWarnings_AreExcluded()
    {
        // MSB*, NETSDK*, NU* codes are build-tooling noise — not code quality signals.
        const string output = """
            warning MSB3277: Found conflicts between different versions of "Microsoft.EntityFrameworkCore" [/src/FlowOS.sln]
            warning NU1701: Package 'Foo' targets 'net6.0' instead of 'net10.0' [/src/proj.csproj]
            """;

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.TopCodes);
    public void Parse_NuGetWarning_IsRecognized()
    {
        const string output = "  warning NU1701: Package 'Foo' targets 'net6.0' instead of the project target framework [proj.csproj]";

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal("NU1701", result.TopCodes[0].Code);
    }

    [Fact]
    public void Parse_ErrorLines_AreNotCountedAsWarnings()
    {
        const string output = """
            /src/Foo.cs(1,1): error CS1234: Some error [proj.csproj]
            /src/Bar.cs(2,1): warning CS0618: Obsolete [proj.csproj]
            """;

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal("CS0618", result.TopCodes[0].Code);
    }

    [Fact]
    public void Parse_SummaryWarningLine_IsNotDoubleCounted()
    {
        // "3 Warning(s)" on its own line should not match the warning code pattern.
        const string output = """
            /src/A.cs(1,1): warning CA1031: message [p.csproj]
            Build succeeded.
              3 Warning(s)
            """;

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public void Parse_TopCodesRespectMaxLimit()
    {
        var lines = Enumerable.Range(1, 15)
            .Select(i => $"/src/F{i}.cs(1,1): warning CA{1000 + i}: msg [p.csproj]");
        var output = string.Join(Environment.NewLine, lines);

        var result = RoslynWarningParser.Parse(output, maxTopCodes: 5);

        Assert.Equal(15, result.TotalCount);
        Assert.Equal(5, result.TopCodes.Count);
    }

    [Theory]
    [InlineData("CS0168")]
    [InlineData("CA1031")]
    [InlineData("IDE0059")]
    [InlineData("SA1200")]
    [InlineData("MSB3245")]
    [InlineData("NETSDK1138")]
    public void Parse_RecognisesCommonWarningCodeFormats(string code)
    {
        var output = $"/src/Foo.cs(1,1): warning {code}: message [proj.csproj]";

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal(code, result.TopCodes[0].Code);
    }

    [Theory]
    [InlineData("MSB3245")]
    [InlineData("NU1701")]
    public void Parse_InfrastructureWarningCodes_AreExcluded(string code)
    {
        var output = $"/src/Foo.cs(1,1): warning {code}: message [proj.csproj]";

        var result = RoslynWarningParser.Parse(output);

        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.TopCodes);
    }
}

using FlowOS.Tools.GitHub.Services;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Services;

public sealed class RelationBodyMirrorParserTests
{
    [Fact]
    public void Parse_ShortForm_ReturnsSingleRelation()
    {
        var body = "Parent relation: #42";
        var results = RelationBodyMirrorParser.Parse(body, "owner", "repo");
        var r = Assert.Single(results);
        Assert.Equal(42, r.ParentNumber);
        Assert.Equal("owner", r.Owner);
        Assert.Equal("repo", r.Repo);
    }

    [Fact]
    public void Parse_UrlForm_ReturnsSingleRelation()
    {
        var body = "Parent relation: https://github.com/myorg/myrepo/issues/99";
        var results = RelationBodyMirrorParser.Parse(body, "default", "default");
        var r = Assert.Single(results);
        Assert.Equal(99, r.ParentNumber);
        Assert.Equal("myorg", r.Owner);
        Assert.Equal("myrepo", r.Repo);
    }

    [Fact]
    public void Parse_CaseInsensitiveKey_IsRecognized()
    {
        var body = "parent relation: #7";
        var results = RelationBodyMirrorParser.Parse(body, "o", "r");
        Assert.Single(results);
    }

    [Fact]
    public void Parse_BodyWithOtherContent_ExtractsOnlyParentRelationLines()
    {
        var body = "## Summary\nSome text.\nParent relation: #5\nOther stuff.";
        var results = RelationBodyMirrorParser.Parse(body, "o", "r");
        var r = Assert.Single(results);
        Assert.Equal(5, r.ParentNumber);
    }

    [Fact]
    public void Parse_NoParentRelationLine_ReturnsEmpty()
    {
        var body = "No relation here.";
        var results = RelationBodyMirrorParser.Parse(body, "o", "r");
        Assert.Empty(results);
    }

    [Fact]
    public void Parse_EmptyBody_ReturnsEmpty()
    {
        Assert.Empty(RelationBodyMirrorParser.Parse(string.Empty, "o", "r"));
        Assert.Empty(RelationBodyMirrorParser.Parse("   ", "o", "r"));
    }

    [Fact]
    public void Parse_MultipleRelationLines_ReturnsAll()
    {
        var body = "Parent relation: #1\nParent relation: #2";
        var results = RelationBodyMirrorParser.Parse(body, "o", "r");
        Assert.Equal(2, results.Count);
    }

    [Fact]
    public void Parse_UrlForm_LowercasesOwnerAndRepo()
    {
        var body = "Parent relation: https://github.com/MyOrg/MyRepo/issues/10";
        var results = RelationBodyMirrorParser.Parse(body, "default", "default");
        var r = Assert.Single(results);
        Assert.Equal("myorg", r.Owner);
        Assert.Equal("myrepo", r.Repo);
    }
}

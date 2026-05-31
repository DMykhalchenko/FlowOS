using FlowOS.Tools.GitHub.GraphQL;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.GraphQL;

public sealed class GraphQlQueriesTests
{
    // Bug: closingIssuesReferences does not exist on Issue type — it is a PullRequest field.
    // Selecting it on an Issue causes a GraphQL schema error for every issue fetch.
    [Fact]
    public void IssueByNumber_DoesNotContain_ClosingIssuesReferences()
    {
        Assert.DoesNotContain("closingIssuesReferences", GraphQlQueries.IssueByNumber, StringComparison.OrdinalIgnoreCase);
    }

    // closingIssuesReferences is valid on PullRequest and must be preserved there.
    [Fact]
    public void PullRequestByNumber_Contains_ClosingIssuesReferences()
    {
        Assert.Contains("closingIssuesReferences", GraphQlQueries.PullRequestByNumber, StringComparison.OrdinalIgnoreCase);
    }

    // Bug: ProjectV2FieldConfiguration is a union — fields cannot be selected directly on it.
    // fieldValues nodes contain ProjectV2ItemField* types whose `field` property is the union.
    // Must use inline fragments: ... on ProjectV2Field { name } etc.
    [Fact]
    public void IssueByNumber_ProjectItemFieldValue_UsesInlineFragmentForFieldName()
    {
        Assert.Contains("... on ProjectV2Field { name }", GraphQlQueries.IssueByNumber, StringComparison.Ordinal);
        Assert.Contains("... on ProjectV2IterationField { name }", GraphQlQueries.IssueByNumber, StringComparison.Ordinal);
        Assert.Contains("... on ProjectV2SingleSelectField { name }", GraphQlQueries.IssueByNumber, StringComparison.Ordinal);
    }

    // Bug: fields on ProjectV2Item.project returns ProjectV2FieldConfiguration union.
    // Cannot select id/name/dataType directly — must use inline fragments per type.
    [Fact]
    public void ProjectItemDetails_UsesInlineFragmentsForFieldNodes()
    {
        Assert.Contains("... on ProjectV2Field { id name dataType }", GraphQlQueries.ProjectItemDetails, StringComparison.Ordinal);
        Assert.Contains("... on ProjectV2IterationField { id name dataType }", GraphQlQueries.ProjectItemDetails, StringComparison.Ordinal);
        Assert.Contains("... on ProjectV2SingleSelectField { id name dataType", GraphQlQueries.ProjectItemDetails, StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectItemDetails_SingleSelectField_IncludesOptions()
    {
        Assert.Contains("options { id name }", GraphQlQueries.ProjectItemDetails, StringComparison.Ordinal);
    }

    [Fact]
    public void IssueByNumber_IsNotEmpty()
    {
        Assert.False(string.IsNullOrWhiteSpace(GraphQlQueries.IssueByNumber));
    }

    [Fact]
    public void PullRequestByNumber_IsNotEmpty()
    {
        Assert.False(string.IsNullOrWhiteSpace(GraphQlQueries.PullRequestByNumber));
    }

    [Fact]
    public void ProjectItemDetails_IsNotEmpty()
    {
        Assert.False(string.IsNullOrWhiteSpace(GraphQlQueries.ProjectItemDetails));
    }
}

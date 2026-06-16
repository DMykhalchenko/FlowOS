namespace FlowOS.Tools.GitHub.GraphQL;

public static class GraphQlMutations
{
    public static string CreateIssue => @"mutation CreateIssue($repositoryId: ID!, $title: String!, $body: String!, $labelIds: [ID!], $milestoneId: ID) {
  createIssue(input: {repositoryId: $repositoryId, title: $title, body: $body, labelIds: $labelIds, milestoneId: $milestoneId}) { issue { id number title body } }
}";

    public static string UpdateIssueBody => @"mutation UpdateIssueBody($issueId: ID!, $body: String!) {
  updateIssue(input: {id: $issueId, body: $body}) { issue { id body } }
}";

    public static string AddSubIssue => @"mutation AddSubIssue($issueId: ID!, $subIssueId: ID!) {
  addSubIssue(input: {issueId: $issueId, subIssueId: $subIssueId}) { issue { number } subIssue { number } }
}";

    public static string AddLabelsToIssue => @"mutation AddLabelsToIssue($issueId: ID!, $labelIds: [ID!]!) {
  addLabelsToLabelable(input: {labelableId: $issueId, labelIds: $labelIds}) { clientMutationId }
}";

    public static string SetIssueMilestone => @"mutation SetIssueMilestone($issueId: ID!, $milestoneId: ID) {
  updateIssue(input: {id: $issueId, milestoneId: $milestoneId}) { issue { id milestone { title } } }
}";

    public static string SetPullRequestMilestone => @"mutation SetPullRequestMilestone($prId: ID!, $milestoneId: ID) {
  updatePullRequest(input: {pullRequestId: $prId, milestoneId: $milestoneId}) { pullRequest { id milestone { title } } }
}";

    public static string AddProjectItem => @"mutation AddProjectItem($projectId: ID!, $contentId: ID!) {
  addProjectV2ItemById(input: {projectId: $projectId, contentId: $contentId}) { item { id } }
}";

    public static string UpdateProjectFieldValue => @"mutation UpdateProjectFieldValue($projectId: ID!, $itemId: ID!, $fieldId: ID!, $value: ProjectV2FieldValue!) {
  updateProjectV2ItemFieldValue(input: {projectId: $projectId, itemId: $itemId, fieldId: $fieldId, value: $value}) { projectV2Item { id } }
}";

    public static string CreateLabel => @"mutation CreateLabel($repositoryId: ID!, $name: String!, $color: String!, $description: String) {
  createLabel(input: {repositoryId: $repositoryId, name: $name, color: $color, description: $description}) { label { id } }
}";

    public static string UpdateLabel => @"mutation UpdateLabel($labelId: ID!, $color: String!, $description: String) {
  updateLabel(input: {id: $labelId, color: $color, description: $description}) { label { id } }
}";
}

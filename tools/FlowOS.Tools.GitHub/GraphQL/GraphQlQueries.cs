namespace FlowOS.Tools.GitHub.GraphQL;

public static class GraphQlQueries
{
    public static string RepositoryId => @"query RepositoryId($owner: String!, $name: String!) { repository(owner: $owner, name: $name) { id } }";

    public static string IssueByNumber => @"query IssueByNumber($owner: String!, $name: String!, $number: Int!) {
  repository(owner: $owner, name: $name) {
    issue(number: $number) {
      id
      number
      title
      body
      state
      createdAt
      updatedAt
      author { login }
      milestone { title state description dueOn id }
      labels(first: 50) { nodes { name color description } }
      assignees(first: 20) { nodes { login } }
      projectItems(first: 20) {
        nodes { id project { title } fieldValues(first: 50) { nodes {
          ... on ProjectV2ItemFieldTextValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } text }
          ... on ProjectV2ItemFieldSingleSelectValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } name }
          ... on ProjectV2ItemFieldIterationValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } title }
          ... on ProjectV2ItemFieldDateValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } date }
          ... on ProjectV2ItemFieldNumberValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } number }
        } } }
      }
    }
  }
}";

  public static string AuthCheck => @"query AuthCheck { viewer { login } }";

    public static string PullRequestByNumber => @"query PullRequestByNumber($owner: String!, $name: String!, $number: Int!) {
  repository(owner: $owner, name: $name) {
    pullRequest(number: $number) {
      id
      number
      title
      body
      state
      createdAt
      updatedAt
      author { login }
      milestone { title }
      labels(first: 50) { nodes { name color description } }
      projectItems(first: 20) {
        nodes { id project { title } fieldValues(first: 50) { nodes { ... on ProjectV2ItemFieldTextValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } text } ... on ProjectV2ItemFieldSingleSelectValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } name } ... on ProjectV2ItemFieldIterationValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } title } ... on ProjectV2ItemFieldDateValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } date } ... on ProjectV2ItemFieldNumberValue { field { ... on ProjectV2Field { name } ... on ProjectV2IterationField { name } ... on ProjectV2SingleSelectField { name } } number } } } }
      }
      closingIssuesReferences(first: 20) { nodes { number title } }
      commits(last: 1) { nodes { commit { message } } }
    }
  }
}";

    public static string ProjectV2ByTitle => @"query ProjectV2ByTitle($owner: String!) {
  user(login: $owner) { projectsV2(first: 50) { nodes { id title } } }
  organization(login: $owner) { projectsV2(first: 50) { nodes { id title } } }
}";

    public static string ProjectFields => @"query ProjectFields($projectId: ID!) {
  node(id: $projectId) {
    ... on ProjectV2 {
      fields(first: 50) { nodes { id name dataType } }
    }
  }
}";

    public static string Labels => @"query Labels($owner: String!, $name: String!, $first: Int!) {
  repository(owner: $owner, name: $name) { labels(first: $first) { nodes { id name color description } } }
}";

    public static string Milestones => @"query Milestones($owner: String!, $name: String!, $first: Int!) {
  repository(owner: $owner, name: $name) { milestones(first: $first, orderBy: { field: DUE_DATE, direction: ASC }) { nodes { id title description state dueOn } } }
}";

    public static string ProjectItemsWithFieldValues => @"query ProjectItemsWithFieldValues($projectId: ID!, $after: String) {
  node(id: $projectId) {
    ... on ProjectV2 {
      items(first: 100, after: $after) {
        pageInfo { hasNextPage endCursor }
        nodes {
          id
          content {
            ... on Issue {
              __typename
              number
              title
              state
              body
              labels(first: 20) { nodes { name } }
              milestone { title }
            }
            ... on PullRequest {
              __typename
              number
              title
              state
              body
              labels(first: 20) { nodes { name } }
              milestone { title }
            }
          }
          fieldValues(first: 30) {
            nodes {
              ... on ProjectV2ItemFieldTextValue {
                field {
                  ... on ProjectV2Field { name }
                  ... on ProjectV2IterationField { name }
                  ... on ProjectV2SingleSelectField { name }
                }
                text
              }
              ... on ProjectV2ItemFieldSingleSelectValue {
                field {
                  ... on ProjectV2Field { name }
                  ... on ProjectV2IterationField { name }
                  ... on ProjectV2SingleSelectField { name }
                }
                name
              }
              ... on ProjectV2ItemFieldIterationValue {
                field {
                  ... on ProjectV2Field { name }
                  ... on ProjectV2IterationField { name }
                  ... on ProjectV2SingleSelectField { name }
                }
                title
              }
              ... on ProjectV2ItemFieldDateValue {
                field {
                  ... on ProjectV2Field { name }
                  ... on ProjectV2IterationField { name }
                  ... on ProjectV2SingleSelectField { name }
                }
                date
              }
              ... on ProjectV2ItemFieldNumberValue {
                field {
                  ... on ProjectV2Field { name }
                  ... on ProjectV2IterationField { name }
                  ... on ProjectV2SingleSelectField { name }
                }
                number
              }
            }
          }
        }
      }
    }
  }
}";

    public static string ProjectItemDetails => @"query ProjectItemDetails($itemId: ID!) {
  node(id: $itemId) {
    ... on ProjectV2Item {
      id
      project {
        id
        fields(first: 50) {
          nodes {
            ... on ProjectV2Field { id name dataType }
            ... on ProjectV2IterationField { id name dataType }
            ... on ProjectV2SingleSelectField { id name dataType options { id name } }
          }
        }
      }
    }
  }
}";

    /// <summary>
    /// Fetches all field definitions with single-select options from a project in one query.
    /// Used by the apply operation to resolve field IDs and option IDs once before mutations.
    /// </summary>
    public static string ProjectFieldsWithOptions => @"query ProjectFieldsWithOptions($projectId: ID!) {
  node(id: $projectId) {
    ... on ProjectV2 {
      fields(first: 50) {
        nodes {
          ... on ProjectV2Field { id name dataType }
          ... on ProjectV2IterationField { id name dataType }
          ... on ProjectV2SingleSelectField { id name dataType options { id name } }
        }
      }
    }
  }
}";
}

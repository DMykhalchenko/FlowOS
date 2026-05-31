namespace FlowOS.Tools.GitHub.GraphQL;

public sealed record GraphQlRequest(string OperationName, string Query, object? Variables);

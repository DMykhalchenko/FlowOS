namespace FlowOS.Tools.GitHub.GraphQL;

public sealed record GraphQlLocation(int Line, int Column);

public sealed record GraphQlError(string Message, IReadOnlyList<GraphQlLocation> Locations);

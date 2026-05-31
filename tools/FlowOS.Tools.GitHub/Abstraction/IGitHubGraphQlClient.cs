using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Common;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubGraphQlClient
{
    Task<Result<GraphQlResponse>> QueryAsync(string operationName, string query, object? variables, CancellationToken cancellationToken);
    Task<Result<GraphQlResponse>> MutateAsync(string operationName, string mutation, object? variables, CancellationToken cancellationToken);
}

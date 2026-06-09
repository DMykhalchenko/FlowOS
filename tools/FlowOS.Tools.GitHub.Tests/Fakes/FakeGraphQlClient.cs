using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.GraphQL;

namespace FlowOS.Tools.GitHub.Tests.Fakes;

internal sealed class FakeGraphQlClient : IGitHubGraphQlClient
{
    private readonly Dictionary<string, Func<object?, GraphQlResponse>> _queryHandlers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<object?, GraphQlResponse>> _mutationHandlers = new(StringComparer.OrdinalIgnoreCase);

    public List<(string OperationName, object? Variables)> QueryCalls { get; } = new();
    public List<(string OperationName, object? Variables)> MutationCalls { get; } = new();

    public void SetupQuery(string operationName, Func<object?, GraphQlResponse> handler)
        => _queryHandlers[operationName] = handler;

    public void SetupQuery(string operationName, string jsonData)
        => _queryHandlers[operationName] = _ => BuildResponse(jsonData);

    public void SetupMutation(string operationName, Func<object?, GraphQlResponse> handler)
        => _mutationHandlers[operationName] = handler;

    public void SetupMutation(string operationName, string jsonData)
        => _mutationHandlers[operationName] = _ => BuildResponse(jsonData);

    public Task<Result<GraphQlResponse>> QueryAsync(string operationName, string query, object? variables, CancellationToken cancellationToken)
    {
        QueryCalls.Add((operationName, variables));
        if (_queryHandlers.TryGetValue(operationName, out var handler))
        {
            return Task.FromResult(Result<GraphQlResponse>.Success(handler(variables)));
        }
        return Task.FromResult(Result<GraphQlResponse>.Failure($"No query handler registered for operation '{operationName}'."));
    }

    public Task<Result<GraphQlResponse>> MutateAsync(string operationName, string mutation, object? variables, CancellationToken cancellationToken)
    {
        MutationCalls.Add((operationName, variables));
        if (_mutationHandlers.TryGetValue(operationName, out var handler))
        {
            return Task.FromResult(Result<GraphQlResponse>.Success(handler(variables)));
        }
        return Task.FromResult(Result<GraphQlResponse>.Failure($"No mutation handler registered for operation '{operationName}'."));
    }

    public static GraphQlResponse BuildResponsePublic(string jsonData) => BuildResponse(jsonData);

    private static GraphQlResponse BuildResponse(string jsonData)
    {
        using var doc = JsonDocument.Parse(jsonData);
        return new GraphQlResponse(doc.RootElement.Clone(), Array.Empty<GraphQlError>(), null);
    }

    public static GraphQlResponse ErrorResponse(string message)
        => new(default, new[] { new GraphQlError(message, Array.Empty<GraphQlLocation>()) }, null);
}

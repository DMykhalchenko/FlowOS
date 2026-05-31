using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;

namespace FlowOS.Tools.GitHub.GraphQL;

public sealed class GitHubGraphQlClient : IGitHubGraphQlClient
{
    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _serializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public GitHubGraphQlClient(HttpClient httpClient, string token)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri("https://api.github.com/graphql");
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("FlowOS-GitHub-Tool/1.0");
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public Task<Result<GraphQlResponse>> QueryAsync(string operationName, string query, object? variables, CancellationToken cancellationToken)
        => SendAsync(operationName, query, variables, cancellationToken);

    public Task<Result<GraphQlResponse>> MutateAsync(string operationName, string mutation, object? variables, CancellationToken cancellationToken)
        => SendAsync(operationName, mutation, variables, cancellationToken);

    private async Task<Result<GraphQlResponse>> SendAsync(string operationName, string queryOrMutation, object? variables, CancellationToken cancellationToken)
    {
        var request = new GraphQlRequest(operationName, queryOrMutation, variables);
        var content = new StringContent(JsonSerializer.Serialize(request, _serializerOptions), Encoding.UTF8, "application/json");

        using var response = await _httpClient.PostAsync(string.Empty, content, cancellationToken).ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return Result<GraphQlResponse>.Failure($"GitHub GraphQL request failed with status code {response.StatusCode}");
        }

        try
        {
            using var document = JsonDocument.Parse(responseBody);
            var root = document.RootElement;
            var data = root.TryGetProperty("data", out var dataElement) ? dataElement.Clone() : default;
            var errors = root.TryGetProperty("errors", out var errorElement)
                ? DeserializeErrors(errorElement)
                : Array.Empty<GraphQlError>();
            var rateLimit = root.TryGetProperty("extensions", out var extensions) && extensions.TryGetProperty("rateLimit", out var rateLimitElement)
                ? DeserializeRateLimit(rateLimitElement)
                : null;

            return Result<GraphQlResponse>.Success(new GraphQlResponse(data, errors, rateLimit));
        }
        catch (JsonException ex)
        {
            return Result<GraphQlResponse>.Failure($"Failed to deserialize GitHub GraphQL response: {ex.Message}");
        }
    }

    private static IReadOnlyList<GraphQlError> DeserializeErrors(JsonElement errorsElement)
    {
        var errors = new List<GraphQlError>();
        foreach (var item in errorsElement.EnumerateArray())
        {
            var message = item.GetProperty("message").GetString() ?? string.Empty;
            var locations = item.TryGetProperty("locations", out var locationElement)
                ? locationElement.EnumerateArray().Select(location => new GraphQlLocation(location.GetProperty("line").GetInt32(), location.GetProperty("column").GetInt32())).ToArray()
                : Array.Empty<GraphQlLocation>();
            errors.Add(new GraphQlError(message, locations));
        }

        return errors;
    }

    private static GraphQlRateLimit DeserializeRateLimit(JsonElement rateLimitElement)
    {
        int? limit = rateLimitElement.TryGetProperty("limit", out var limitElement) && limitElement.ValueKind == JsonValueKind.Number ? limitElement.GetInt32() : null;
        int? cost = rateLimitElement.TryGetProperty("cost", out var costElement) && costElement.ValueKind == JsonValueKind.Number ? costElement.GetInt32() : null;
        int? remaining = rateLimitElement.TryGetProperty("remaining", out var remainingElement) && remainingElement.ValueKind == JsonValueKind.Number ? remainingElement.GetInt32() : null;
        int? resetAt = rateLimitElement.TryGetProperty("resetAt", out var resetAtElement) && resetAtElement.ValueKind == JsonValueKind.String ? null : null;
        return new GraphQlRateLimit(limit, cost, remaining, resetAt);
    }
}

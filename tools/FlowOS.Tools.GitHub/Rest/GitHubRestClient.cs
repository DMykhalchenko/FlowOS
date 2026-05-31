using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Rest;

internal sealed class GitHubRestClient : IGitHubRestClient
{
    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _serializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public GitHubRestClient(HttpClient httpClient, string token)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri("https://api.github.com/");
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("FlowOS-GitHub-Tool/1.0");
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public async Task<Result<GitHubNodeId>> ResolveIssueNodeIdAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync($"repos/{repository.Owner}/{repository.Name}/issues/{issueNumber}", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return Result<GitHubNodeId>.Failure($"REST issue lookup failed: {response.StatusCode}");
        }

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("node_id", out var nodeIdElement))
        {
            return Result<GitHubNodeId>.Failure("REST issue payload did not contain node_id.");
        }

        return Result<GitHubNodeId>.Success(new GitHubNodeId(nodeIdElement.GetString() ?? string.Empty));
    }

    public async Task<Result<string>> ReadIssueBodyAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync($"repos/{repository.Owner}/{repository.Name}/issues/{issueNumber}", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return Result<string>.Failure($"REST issue lookup failed: {response.StatusCode}");
        }

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("body", out var bodyElement))
        {
            return Result<string>.Failure("REST issue payload did not contain body.");
        }

        return Result<string>.Success(bodyElement.GetString() ?? string.Empty);
    }

    public async Task<Result> UpdateIssueBodyAsync(GitHubRepositoryRef repository, int issueNumber, string body, bool dryRun, CancellationToken cancellationToken)
    {
        if (dryRun)
        {
            return Result.Success();
        }

        var payload = JsonSerializer.Serialize(new { body }, _serializerOptions);
        using var content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
        var response = await _httpClient.PatchAsync($"repos/{repository.Owner}/{repository.Name}/issues/{issueNumber}", content, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return Result.Failure($"REST issue update failed: {response.StatusCode}");
        }

        return Result.Success();
    }

    public async Task<Result<GitHubLabelInfo>> EnsureLabelMetadataAsync(GitHubRepositoryRef repository, GitHubLabelInfo label, CancellationToken cancellationToken)
    {
        var requestBody = JsonSerializer.Serialize(new { name = label.Name, color = label.Color, description = label.Description }, _serializerOptions);
        using var content = new StringContent(requestBody, System.Text.Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync($"repos/{repository.Owner}/{repository.Name}/labels", content, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            return Result<GitHubLabelInfo>.Success(label);
        }

        if (response.StatusCode == System.Net.HttpStatusCode.UnprocessableEntity)
        {
            var updateResponse = await _httpClient.PatchAsync($"repos/{repository.Owner}/{repository.Name}/labels/{Uri.EscapeDataString(label.Name)}", content, cancellationToken).ConfigureAwait(false);
            if (updateResponse.IsSuccessStatusCode)
            {
                return Result<GitHubLabelInfo>.Success(label);
            }
        }

        return Result<GitHubLabelInfo>.Failure($"REST label metadata update failed: {response.StatusCode}");
    }

    public async Task<Result<bool>> CheckRepositoryReadAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync($"repos/{repository.Owner}/{repository.Name}", cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode
            ? Result<bool>.Success(true)
            : Result<bool>.Failure($"REST repository access check failed: {response.StatusCode}");
    }

    public async Task<Result<IReadOnlyList<GitHubRestMilestoneInfo>>> ListMilestonesRestAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync($"repos/{repository.Owner}/{repository.Name}/milestones?per_page=100&state=all", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return Result<IReadOnlyList<GitHubRestMilestoneInfo>>.Failure($"REST milestones list failed: {response.StatusCode}");
        }

        var payload = await response.Content.ReadFromJsonAsync<JsonElement[]>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (payload is null)
        {
            return Result<IReadOnlyList<GitHubRestMilestoneInfo>>.Success(Array.Empty<GitHubRestMilestoneInfo>());
        }

        var milestones = payload.Select(m => new GitHubRestMilestoneInfo(
            m.GetProperty("number").GetInt32(),
            m.GetProperty("title").GetString() ?? string.Empty,
            m.TryGetProperty("description", out var desc) && desc.ValueKind == JsonValueKind.String ? desc.GetString() : null,
            m.GetProperty("state").GetString() ?? string.Empty,
            m.TryGetProperty("due_on", out var dueOn) && dueOn.ValueKind == JsonValueKind.String ? dueOn.GetDateTimeOffset() : null
        )).ToArray();

        return Result<IReadOnlyList<GitHubRestMilestoneInfo>>.Success(milestones);
    }

    public async Task<Result<GitHubRestMilestoneInfo>> CreateMilestoneAsync(GitHubRepositoryRef repository, string title, string? description, string? dueOn, CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object?> { ["title"] = title };
        if (!string.IsNullOrWhiteSpace(description)) body["description"] = description;
        if (!string.IsNullOrWhiteSpace(dueOn)) body["due_on"] = dueOn;

        var requestBody = JsonSerializer.Serialize(body, _serializerOptions);
        using var content = new StringContent(requestBody, System.Text.Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync($"repos/{repository.Owner}/{repository.Name}/milestones", content, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return Result<GitHubRestMilestoneInfo>.Failure($"REST milestone create failed: {response.StatusCode}");
        }

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken).ConfigureAwait(false);
        return Result<GitHubRestMilestoneInfo>.Success(new GitHubRestMilestoneInfo(
            payload.GetProperty("number").GetInt32(),
            payload.GetProperty("title").GetString() ?? title,
            description,
            "open",
            null
        ));
    }

    public async Task<Result<GitHubRestMilestoneInfo>> UpdateMilestoneAsync(GitHubRepositoryRef repository, int milestoneNumber, string? description, string? dueOn, string? state, CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object?>();
        if (description is not null) body["description"] = description;
        if (!string.IsNullOrWhiteSpace(dueOn)) body["due_on"] = dueOn;
        if (!string.IsNullOrWhiteSpace(state)) body["state"] = state;

        var requestBody = JsonSerializer.Serialize(body, _serializerOptions);
        using var content = new StringContent(requestBody, System.Text.Encoding.UTF8, "application/json");

        var response = await _httpClient.PatchAsync($"repos/{repository.Owner}/{repository.Name}/milestones/{milestoneNumber}", content, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return Result<GitHubRestMilestoneInfo>.Failure($"REST milestone update failed: {response.StatusCode}");
        }

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken).ConfigureAwait(false);
        return Result<GitHubRestMilestoneInfo>.Success(new GitHubRestMilestoneInfo(
            milestoneNumber,
            payload.GetProperty("title").GetString() ?? string.Empty,
            description,
            state ?? "open",
            null
        ));
    }
}

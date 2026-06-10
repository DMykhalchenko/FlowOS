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

    public async Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef repository, string label, CancellationToken cancellationToken)
    {
        var url = $"repos/{repository.Owner}/{repository.Name}/issues?labels={Uri.EscapeDataString(label)}&state=open&per_page=100";
        var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Result<IReadOnlyList<GitHubIssueDetails>>.Failure($"REST issues list failed: {response.StatusCode}");

        var payload = await response.Content.ReadFromJsonAsync<JsonElement[]>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (payload is null)
            return Result<IReadOnlyList<GitHubIssueDetails>>.Success(Array.Empty<GitHubIssueDetails>());

        var issues = payload
            .Where(e => !e.TryGetProperty("pull_request", out _))
            .Select(e =>
            {
                var number = e.GetProperty("number").GetInt32();
                var nodeId = e.TryGetProperty("node_id", out var nid) ? nid.GetString() ?? string.Empty : string.Empty;
                var title = e.TryGetProperty("title", out var t) ? t.GetString() ?? string.Empty : string.Empty;
                var body = e.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? string.Empty : string.Empty;
                var state = e.TryGetProperty("state", out var s) ? s.GetString() ?? string.Empty : string.Empty;
                var labels = e.TryGetProperty("labels", out var lbls) && lbls.ValueKind == JsonValueKind.Array
                    ? lbls.EnumerateArray().Select(l => new GitHubLabelInfo(
                        l.TryGetProperty("node_id", out var lnid) ? lnid.GetString() ?? string.Empty : string.Empty,
                        l.TryGetProperty("name", out var ln) ? ln.GetString() ?? string.Empty : string.Empty,
                        l.TryGetProperty("color", out var lc) ? lc.GetString() ?? string.Empty : string.Empty,
                        l.TryGetProperty("description", out var ld) && ld.ValueKind == JsonValueKind.String ? ld.GetString() : null)).ToArray()
                    : Array.Empty<GitHubLabelInfo>();
                GitHubMilestoneInfo? milestone = null;
                if (e.TryGetProperty("milestone", out var ms) && ms.ValueKind == JsonValueKind.Object)
                    milestone = new GitHubMilestoneInfo(ms.TryGetProperty("title", out var mst) ? mst.GetString() ?? string.Empty : string.Empty, null, "open", null);
                var createdAt = e.TryGetProperty("created_at", out var ca) ? ca.GetDateTimeOffset() : DateTimeOffset.MinValue;
                var updatedAt = e.TryGetProperty("updated_at", out var ua) ? ua.GetDateTimeOffset() : DateTimeOffset.MinValue;
                return new GitHubIssueDetails(number, new GitHubNodeId(nodeId), title, body, state, labels, milestone, Array.Empty<string>(), repository, createdAt, updatedAt, null, Array.Empty<GitHubProjectItemInfo>());
            })
            .ToArray();

        return Result<IReadOnlyList<GitHubIssueDetails>>.Success(issues);
    }

    public async Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef repository, int issueNumber, string labelName, CancellationToken cancellationToken)
    {
        var response = await _httpClient.DeleteAsync($"repos/{repository.Owner}/{repository.Name}/issues/{issueNumber}/labels/{Uri.EscapeDataString(labelName)}", cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.NotFound
            ? Result.Success()
            : Result.Failure($"REST remove label failed: {response.StatusCode}");
    }

    public async Task<Result<long>> PostCommentAsync(GitHubRepositoryRef repository, int issueNumber, string body, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(new { body }, _serializerOptions);
        using var content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"repos/{repository.Owner}/{repository.Name}/issues/{issueNumber}/comments", content, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Result<long>.Failure($"REST post comment failed: {response.StatusCode}");

        var data = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken).ConfigureAwait(false);
        return Result<long>.Success(data.GetProperty("id").GetInt64());
    }

    public async Task<Result> UpdateCommentAsync(GitHubRepositoryRef repository, long commentId, string body, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(new { body }, _serializerOptions);
        using var content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
        var response = await _httpClient.PatchAsync($"repos/{repository.Owner}/{repository.Name}/issues/comments/{commentId}", content, cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode ? Result.Success() : Result.Failure($"REST update comment failed: {response.StatusCode}");
    }

    public async Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef repository, int issueNumber, string marker, CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync($"repos/{repository.Owner}/{repository.Name}/issues/{issueNumber}/comments?per_page=100", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Result<long?>.Failure($"REST list comments failed: {response.StatusCode}");

        var data = await response.Content.ReadFromJsonAsync<JsonElement[]>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (data is null) return Result<long?>.Success(null);

        foreach (var comment in data)
        {
            var body = comment.TryGetProperty("body", out var b) ? b.GetString() : null;
            if (body is not null && body.Contains(marker, StringComparison.Ordinal))
                return Result<long?>.Success(comment.GetProperty("id").GetInt64());
        }

        return Result<long?>.Success(null);
    }

    public async Task<Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef repository, string title, string head, string @base, string body, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(new { title, head, @base, body }, _serializerOptions);
        using var content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"repos/{repository.Owner}/{repository.Name}/pulls", content, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Result<(int, string)>.Failure($"REST create PR failed: {response.StatusCode}");

        var data = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken).ConfigureAwait(false);
        var number = data.GetProperty("number").GetInt32();
        var url = data.GetProperty("html_url").GetString() ?? string.Empty;
        return Result<(int, string)>.Success((number, url));
    }

    public async Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync($"repos/{repository.Owner}/{repository.Name}/issues/{issueNumber}/comments?per_page=100", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Result<IReadOnlyList<GitHubIssueComment>>.Failure($"REST list comments failed: {response.StatusCode}");

        var data = await response.Content.ReadFromJsonAsync<JsonElement[]>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (data is null)
            return Result<IReadOnlyList<GitHubIssueComment>>.Success(Array.Empty<GitHubIssueComment>());

        var comments = data.Select(c => new GitHubIssueComment(
            c.GetProperty("id").GetInt64(),
            c.TryGetProperty("user", out var u) ? u.TryGetProperty("login", out var l) ? l.GetString() ?? string.Empty : string.Empty : string.Empty,
            c.TryGetProperty("body", out var b) ? b.GetString() ?? string.Empty : string.Empty,
            c.TryGetProperty("created_at", out var ca) && DateTimeOffset.TryParse(ca.GetString(), out var dt) ? dt : DateTimeOffset.MinValue
        )).ToList();

        return Result<IReadOnlyList<GitHubIssueComment>>.Success(comments);
    }

    public async Task<Result<IReadOnlyList<IssueLifecycleInfo>>> ListIssueLifecycleSinceAsync(
        GitHubRepositoryRef repository, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var sinceStr = since.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var url = $"repos/{repository.Owner}/{repository.Name}/issues?since={sinceStr}&state=all&per_page=100";
        var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Result<IReadOnlyList<IssueLifecycleInfo>>.Failure($"REST list issues failed: {response.StatusCode}");

        var data = await response.Content.ReadFromJsonAsync<JsonElement[]>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (data is null)
            return Result<IReadOnlyList<IssueLifecycleInfo>>.Success([]);

        var issues = new List<IssueLifecycleInfo>();
        foreach (var item in data)
        {
            // GitHub issues API returns both issues and PRs; skip PRs.
            if (item.TryGetProperty("pull_request", out _))
                continue;

            if (!item.TryGetProperty("number", out var numEl) || !item.TryGetProperty("updated_at", out var updEl))
                continue;

            if (!DateTimeOffset.TryParse(updEl.GetString(), out var updatedAt))
                continue;

            var title = item.TryGetProperty("title", out var titleEl) ? titleEl.GetString() ?? string.Empty : string.Empty;
            var isOpen = !(item.TryGetProperty("state", out var stateEl) && stateEl.GetString() == "closed");

            var createdAt = item.TryGetProperty("created_at", out var crEl) && DateTimeOffset.TryParse(crEl.GetString(), out var c)
                ? c : updatedAt;

            DateTimeOffset? closedAt = item.TryGetProperty("closed_at", out var clEl)
                && clEl.ValueKind != JsonValueKind.Null
                && DateTimeOffset.TryParse(clEl.GetString(), out var cl)
                ? cl : null;

            issues.Add(new IssueLifecycleInfo(numEl.GetInt32(), title, isOpen, createdAt, closedAt, updatedAt));
        }

        return Result<IReadOnlyList<IssueLifecycleInfo>>.Success(issues);
    }

    public async Task<Result<IReadOnlyList<(int Number, DateTimeOffset MergedAt)>>> ListMergedPullRequestsSinceAsync(
        GitHubRepositoryRef repository, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var url = $"repos/{repository.Owner}/{repository.Name}/pulls?state=closed&sort=updated&direction=desc&per_page=100";
        var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Result<IReadOnlyList<(int, DateTimeOffset)>>.Failure($"REST list PRs failed: {response.StatusCode}");

        var data = await response.Content.ReadFromJsonAsync<JsonElement[]>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (data is null)
            return Result<IReadOnlyList<(int, DateTimeOffset)>>.Success([]);

        var prs = new List<(int Number, DateTimeOffset MergedAt)>();
        foreach (var item in data)
        {
            if (!item.TryGetProperty("number", out var numEl))
                continue;

            if (!item.TryGetProperty("merged_at", out var mergedEl) || mergedEl.ValueKind == JsonValueKind.Null)
                continue;

            if (!DateTimeOffset.TryParse(mergedEl.GetString(), out var mergedAt))
                continue;

            if (mergedAt < since)
                break; // Results are sorted by updated desc; once older than cursor, stop.

            prs.Add((numEl.GetInt32(), mergedAt));
        }

        return Result<IReadOnlyList<(int, DateTimeOffset)>>.Success(prs);
    }

    public async Task<Result<IReadOnlyList<OpenPullRequestInfo>>> ListOpenPullRequestsAsync(
        GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var url = $"repos/{repository.Owner}/{repository.Name}/pulls?state=open&per_page=100";
        var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Result<IReadOnlyList<OpenPullRequestInfo>>.Failure($"REST list open PRs failed: {response.StatusCode}");

        var data = await response.Content.ReadFromJsonAsync<JsonElement[]>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (data is null)
            return Result<IReadOnlyList<OpenPullRequestInfo>>.Success([]);

        var prs = new List<OpenPullRequestInfo>();
        foreach (var item in data)
        {
            if (!item.TryGetProperty("number", out var numEl))
                continue;

            var sha = item.TryGetProperty("head", out var headEl)
                && headEl.TryGetProperty("sha", out var shaEl)
                ? shaEl.GetString() ?? string.Empty
                : string.Empty;

            if (sha.Length == 0)
                continue;

            var isDraft = item.TryGetProperty("draft", out var draftEl) && draftEl.ValueKind == JsonValueKind.True;

            prs.Add(new OpenPullRequestInfo(numEl.GetInt32(), sha, isDraft));
        }

        return Result<IReadOnlyList<OpenPullRequestInfo>>.Success(prs);
    }

    public async Task<Result<IReadOnlyList<MergedBranchInfo>>> ListMergedBranchesAsync(
        GitHubRepositoryRef repository, int? olderThanDays, CancellationToken cancellationToken)
    {
        // Fetch closed PRs (up to 100 per page) and collect those that are merged and have a head branch.
        // We paginate until we exhaust results or hit the age cutoff.
        var cutoff = olderThanDays.HasValue
            ? DateTimeOffset.UtcNow.AddDays(-olderThanDays.Value)
            : DateTimeOffset.MinValue;

        var results = new List<MergedBranchInfo>();
        var page = 1;

        while (true)
        {
            var url = $"repos/{repository.Owner}/{repository.Name}/pulls?state=closed&sort=updated&direction=desc&per_page=100&page={page}";
            var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return Result<IReadOnlyList<MergedBranchInfo>>.Failure($"REST list PRs failed: {response.StatusCode}");

            var data = await response.Content.ReadFromJsonAsync<JsonElement[]>(cancellationToken: cancellationToken).ConfigureAwait(false);
            if (data is null || data.Length == 0)
                break;

            var reachedCutoff = false;
            foreach (var item in data)
            {
                if (!item.TryGetProperty("merged_at", out var mergedEl) || mergedEl.ValueKind == JsonValueKind.Null)
                    continue;
                if (!DateTimeOffset.TryParse(mergedEl.GetString(), out var mergedAt))
                    continue;
                if (mergedAt < cutoff)
                {
                    reachedCutoff = true;
                    break;
                }

                if (!item.TryGetProperty("number", out var numEl))
                    continue;
                if (!item.TryGetProperty("title", out var titleEl))
                    continue;
                if (!item.TryGetProperty("head", out var headEl) || !headEl.TryGetProperty("ref", out var refEl))
                    continue;

                var branchName = refEl.GetString();
                if (string.IsNullOrWhiteSpace(branchName) || branchName is "main" or "master")
                    continue;

                results.Add(new MergedBranchInfo(
                    branchName,
                    numEl.GetInt32(),
                    titleEl.GetString() ?? string.Empty,
                    mergedAt));
            }

            if (reachedCutoff || data.Length < 100)
                break;

            page++;
        }

        // Verify each branch still exists remotely (head ref might already be deleted by GitHub auto-delete).
        var existing = new List<MergedBranchInfo>();
        foreach (var branch in results)
        {
            var checkResponse = await _httpClient.GetAsync(
                $"repos/{repository.Owner}/{repository.Name}/branches/{Uri.EscapeDataString(branch.BranchName)}",
                cancellationToken).ConfigureAwait(false);
            if (checkResponse.IsSuccessStatusCode)
                existing.Add(branch);
        }

        return Result<IReadOnlyList<MergedBranchInfo>>.Success(existing);
    }

    public async Task<Result> DeleteBranchAsync(GitHubRepositoryRef repository, string branchName, CancellationToken cancellationToken)
    {
        var response = await _httpClient.DeleteAsync(
            $"repos/{repository.Owner}/{repository.Name}/git/refs/heads/{Uri.EscapeDataString(branchName)}",
            cancellationToken).ConfigureAwait(false);

        return response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.UnprocessableEntity
            ? Result.Success()
            : Result.Failure($"DELETE branch '{branchName}' failed: {response.StatusCode}");
    }

    public async Task<Result<string>> GetPullRequestHeadShaAsync(GitHubRepositoryRef repository, int prNumber, CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync($"repos/{repository.Owner}/{repository.Name}/pulls/{prNumber}", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Result<string>.Failure($"REST PR lookup failed: {response.StatusCode}");

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!payload.TryGetProperty("head", out var head) || !head.TryGetProperty("sha", out var sha))
            return Result<string>.Failure("PR payload missing head.sha");

        return Result<string>.Success(sha.GetString() ?? string.Empty);
    }

    public async Task<Result> PostCommitStatusAsync(GitHubRepositoryRef repository, string sha, string state, string context, string? description, CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, string?> { ["state"] = state, ["context"] = context };
        if (description is not null) body["description"] = description;

        var requestBody = JsonSerializer.Serialize(body, _serializerOptions);
        using var content = new StringContent(requestBody, System.Text.Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"repos/{repository.Owner}/{repository.Name}/statuses/{sha}", content, cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode
            ? Result.Success()
            : Result.Failure($"REST post commit status failed: {response.StatusCode}");
    }
}

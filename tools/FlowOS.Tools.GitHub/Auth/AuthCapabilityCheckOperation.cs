using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Auth;

public sealed class AuthCapabilityCheckOperation
{
    private readonly IGitHubGraphQlClient _graphQlClient;
    private readonly IGitHubRestClient _restClient;

    public AuthCapabilityCheckOperation(IGitHubGraphQlClient graphQlClient, IGitHubRestClient restClient)
    {
        _graphQlClient = graphQlClient;
        _restClient = restClient;
    }

    public async Task<AuthCapabilityReport> CheckAsync(
        bool tokenPresent,
        GitHubRepositoryRef? repository,
        string? projectTitle,
        CancellationToken cancellationToken)
    {
        var capabilities = new List<CapabilityResult>();

        capabilities.Add(new CapabilityResult(
            "TokenPresent",
            tokenPresent ? CapabilityStatus.Available : CapabilityStatus.Unavailable,
            tokenPresent ? null : "No token found in --token, GITHUB_TOKEN, GH_TOKEN, FLOWOS_GITHUB_TOKEN, or GITHUB_PAT."
        ));

        var graphQlResult = await CheckGraphQlAsync(cancellationToken).ConfigureAwait(false);
        capabilities.Add(graphQlResult);

        var restResult = repository is not null
            ? await CheckRestAsync(repository, cancellationToken).ConfigureAwait(false)
            : new CapabilityResult("RestApi", CapabilityStatus.Unknown, "No repository configured — REST check skipped.");
        capabilities.Add(restResult);

        if (repository is not null)
        {
            capabilities.Add(await CheckRepositoryReadGraphQlAsync(repository, cancellationToken).ConfigureAwait(false));
            capabilities.Add(await CheckLabelsReadAsync(repository, cancellationToken).ConfigureAwait(false));
            capabilities.Add(await CheckMilestonesReadAsync(repository, cancellationToken).ConfigureAwait(false));
            capabilities.Add(new CapabilityResult("IssuesRead", graphQlResult.Status, graphQlResult.Status != CapabilityStatus.Available ? "Inferred from GraphQL availability." : null));
            capabilities.Add(new CapabilityResult("IssuesWrite", CapabilityStatus.Unknown, "Cannot verify write access without mutation."));
        }
        else
        {
            capabilities.Add(new CapabilityResult("RepositoryRead", CapabilityStatus.Unknown, "No repository configured."));
            capabilities.Add(new CapabilityResult("LabelsRead", CapabilityStatus.Unknown, "No repository configured."));
            capabilities.Add(new CapabilityResult("MilestonesRead", CapabilityStatus.Unknown, "No repository configured."));
            capabilities.Add(new CapabilityResult("IssuesRead", CapabilityStatus.Unknown, "No repository configured."));
            capabilities.Add(new CapabilityResult("IssuesWrite", CapabilityStatus.Unknown, "Cannot verify write access without mutation."));
        }

        capabilities.Add(await CheckProjectV2Async(repository, projectTitle, cancellationToken).ConfigureAwait(false));
        capabilities.Add(new CapabilityResult("ProjectV2FieldUpdate", CapabilityStatus.Unknown, "Cannot verify field update capability without mutation."));

        var repoLabel = repository?.FullName ?? "(no repository configured)";
        var baselineOk = tokenPresent
            && graphQlResult.Status == CapabilityStatus.Available
            && restResult.Status != CapabilityStatus.Unavailable
            && (repository is null || capabilities.First(c => c.Name == "RepositoryRead").Status != CapabilityStatus.Unavailable);

        return new AuthCapabilityReport(
            DateTimeOffset.UtcNow,
            repoLabel,
            tokenPresent,
            capabilities,
            baselineOk
        );
    }

    private async Task<CapabilityResult> CheckGraphQlAsync(CancellationToken cancellationToken)
    {
        var result = await _graphQlClient.QueryAsync("AuthCheck", GraphQlQueries.AuthCheck, null, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return new CapabilityResult("GraphQlApi", CapabilityStatus.Unavailable, string.Join("; ", result.Errors));
        }

        if (result.Value!.HasErrors)
        {
            return new CapabilityResult("GraphQlApi", CapabilityStatus.Unavailable, string.Join("; ", result.Value.Errors.Select(e => e.Message)));
        }

        return new CapabilityResult("GraphQlApi", CapabilityStatus.Available);
    }

    private async Task<CapabilityResult> CheckRestAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var result = await _restClient.CheckRepositoryReadAsync(repository, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess
            ? new CapabilityResult("RestApi", CapabilityStatus.Available)
            : new CapabilityResult("RestApi", CapabilityStatus.Unavailable, string.Join("; ", result.Errors));
    }

    private async Task<CapabilityResult> CheckRepositoryReadGraphQlAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var result = await _graphQlClient.QueryAsync(
            "RepositoryId",
            GraphQlQueries.RepositoryId,
            new { owner = repository.Owner, name = repository.Name },
            cancellationToken).ConfigureAwait(false);

        if (result.IsFailure)
        {
            return new CapabilityResult("RepositoryRead", CapabilityStatus.Unavailable, string.Join("; ", result.Errors));
        }

        if (result.Value!.HasErrors)
        {
            return new CapabilityResult("RepositoryRead", CapabilityStatus.Unavailable, string.Join("; ", result.Value.Errors.Select(e => e.Message)));
        }

        return new CapabilityResult("RepositoryRead", CapabilityStatus.Available);
    }

    private async Task<CapabilityResult> CheckLabelsReadAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var result = await _graphQlClient.QueryAsync(
            "Labels",
            GraphQlQueries.Labels,
            new { owner = repository.Owner, name = repository.Name, first = 1 },
            cancellationToken).ConfigureAwait(false);

        if (result.IsFailure)
        {
            return new CapabilityResult("LabelsRead", CapabilityStatus.Unavailable, string.Join("; ", result.Errors));
        }

        if (result.Value!.HasErrors)
        {
            return new CapabilityResult("LabelsRead", CapabilityStatus.Unavailable, string.Join("; ", result.Value.Errors.Select(e => e.Message)));
        }

        return new CapabilityResult("LabelsRead", CapabilityStatus.Available);
    }

    private async Task<CapabilityResult> CheckMilestonesReadAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var result = await _graphQlClient.QueryAsync(
            "Milestones",
            GraphQlQueries.Milestones,
            new { owner = repository.Owner, name = repository.Name, first = 1 },
            cancellationToken).ConfigureAwait(false);

        if (result.IsFailure)
        {
            return new CapabilityResult("MilestonesRead", CapabilityStatus.Unavailable, string.Join("; ", result.Errors));
        }

        if (result.Value!.HasErrors)
        {
            return new CapabilityResult("MilestonesRead", CapabilityStatus.Unavailable, string.Join("; ", result.Value.Errors.Select(e => e.Message)));
        }

        return new CapabilityResult("MilestonesRead", CapabilityStatus.Available);
    }

    private async Task<CapabilityResult> CheckProjectV2Async(GitHubRepositoryRef? repository, string? projectTitle, CancellationToken cancellationToken)
    {
        if (repository is null || string.IsNullOrWhiteSpace(projectTitle))
        {
            return new CapabilityResult("ProjectV2Read", CapabilityStatus.Unknown, "No repository or project title configured — Project v2 check skipped.");
        }

        var result = await _graphQlClient.QueryAsync(
            "ProjectV2ByTitle",
            GraphQlQueries.ProjectV2ByTitle,
            new { owner = repository.Owner, projectTitle },
            cancellationToken).ConfigureAwait(false);

        if (result.IsFailure)
        {
            return new CapabilityResult("ProjectV2Read", CapabilityStatus.Unavailable, string.Join("; ", result.Errors));
        }

        if (result.Value!.HasErrors)
        {
            return new CapabilityResult("ProjectV2Read", CapabilityStatus.Unknown, "Project v2 query returned errors — may lack org-level access. " + string.Join("; ", result.Value.Errors.Select(e => e.Message)));
        }

        return new CapabilityResult("ProjectV2Read", CapabilityStatus.Available);
    }
}

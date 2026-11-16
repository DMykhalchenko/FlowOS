// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Privacy;

/// <summary>
/// The operator's end of the privacy queue (#3860) — deliberately separate from
/// <see cref="IPrivacyRequestClient"/>, which serves a person their OWN requests.
/// </summary>
/// <remarks>
/// Splitting them keeps the disclosure boundary visible in the type system: every read here names other
/// people (the subject's email is the point), so the surfaces that may call it are exactly the surfaces
/// behind <c>AuthorizationPolicies.PlatformAdmin</c>. Mixing the two on one client would put a
/// queue-wide read one autocomplete away from the settings tab.
/// </remarks>
public interface IPrivacyRequestAdminClient
{
    Task<IReadOnlyList<PrivacyRequestQueueItem>> GetQueueAsync(CancellationToken cancellationToken);

    /// <summary>The machine half of the export requests (#5986) — state and metadata, never content.</summary>
    Task<IReadOnlyList<DataExportPackageOperatorItem>> GetExportPackagesAsync(CancellationToken cancellationToken);

    Task<PrivacyRequestResult> ResolveAsync(
        Guid requestId, bool completed, string resolvedBy, string? note, string? artifactReference,
        OperatorContext @operator, CancellationToken cancellationToken);

    /// <summary>DEC-303 (#7556): one step of an account-deletion request, with its audit entry. The execution is the last step.</summary>
    Task<PrivacyRequestResult> AdvanceStepAsync(
        Guid requestId, PrivacyRequestStepKind step, string operatorName, int notified, int total, string? note,
        OperatorContext @operator, CancellationToken cancellationToken);

    /// <summary>In how many spaces the account is a client — the «M» of «простори повідомлено N з M».</summary>
    Task<int> CountSpacesOfAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

// Each operation resolves its handler from a fresh DI child scope rather than constructor-injecting it,
// so an overlapping read never shares (and races on) the one circuit-scoped DbContext (#2453, ADR-0014).
public sealed class PrivacyRequestAdminClient : IPrivacyRequestAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PrivacyRequestAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<PrivacyRequestQueueItem>> GetQueueAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPrivacyRequestQueueQueryHandler>();
        return await handler
            .HandleAsync(new GetPrivacyRequestQueueQuery(DateTimeOffset.UtcNow), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DataExportPackageOperatorItem>> GetExportPackagesAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetDataExportPackagesForOperatorQueryHandler>();
        return await handler
            .HandleAsync(new GetDataExportPackagesForOperatorQuery(DateTimeOffset.UtcNow), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<PrivacyRequestResult> ResolveAsync(
        Guid requestId, bool completed, string resolvedBy, string? note, string? artifactReference,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ResolvePrivacyRequestHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new ResolvePrivacyRequestCommand(
                        new PrivacyRequestId(requestId), completed, resolvedBy, note, artifactReference, @operator),
                    cancellationToken)
                .ConfigureAwait(false);
            return PrivacyRequestResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            // The aggregate's dot-namespaced keys (privacy.rejection_reason_required,
            // privacy.request_already_resolved, privacy.request_not_found) reach the page as codes it
            // localizes — never as a raw exception message.
            return PrivacyRequestResult.Fail(ex.Message);
        }
    }

    public async Task<PrivacyRequestResult> AdvanceStepAsync(
        Guid requestId, PrivacyRequestStepKind step, string operatorName, int notified, int total, string? note,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AdvancePrivacyRequestStepHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new AdvancePrivacyRequestStepCommand(new PrivacyRequestId(requestId), step, @operator, operatorName, notified, total, note),
                    cancellationToken)
                .ConfigureAwait(false);
            return PrivacyRequestResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PrivacyRequestResult.Fail(ex.Message);
        }
    }

    public async Task<int> CountSpacesOfAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var clients = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.CRM.Application.Queries.IClientRepository>();
        var linked = await clients.GetByLinkedActorAcrossTenantsAsync(new PlatformActorId(accountId), cancellationToken).ConfigureAwait(false);
        return linked.Select(c => c.TenantId).Distinct().Count();
    }
}

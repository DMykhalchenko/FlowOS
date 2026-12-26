// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Privacy;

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

    public async Task<PrivacyRequestResult> RemindSpacesAsync(
        Guid requestId, string operatorName, string? note, OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RemindPrivacySpacesHandler>();
        try
        {
            await handler
                .HandleAsync(new RemindPrivacySpacesCommand(new PrivacyRequestId(requestId), @operator, operatorName, note), cancellationToken)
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

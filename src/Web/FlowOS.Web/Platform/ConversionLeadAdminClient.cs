// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>
/// The operator's end of the conversion lead queue (#4076).
/// </summary>
public interface IConversionLeadAdminClient
{
    Task<IReadOnlyList<ConversionLeadQueueItem>> GetByStatusAsync(
        ConversionLeadStatus status, CancellationToken cancellationToken);

    Task<ConversionLeadResult> ResolveAsync(
        Guid leadId, bool answered, string resolvedBy, OperatorContext @operator, CancellationToken cancellationToken);
}

public sealed record ConversionLeadResult(bool Success, string? ErrorCode)
{
    public static ConversionLeadResult Ok() => new(true, null);
    public static ConversionLeadResult Fail(string errorCode) => new(false, errorCode);
}

// Each operation resolves its handler from a fresh DI child scope rather than constructor-injecting it,
// so an overlapping read never shares (and races on) the one circuit-scoped DbContext (#2453, ADR-0014).
public sealed class ConversionLeadAdminClient : IConversionLeadAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ConversionLeadAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<ConversionLeadQueueItem>> GetByStatusAsync(
        ConversionLeadStatus status, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetConversionLeadsByStatusQueryHandler>();
        return await handler
            .HandleAsync(new GetConversionLeadsByStatusQuery(status), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ConversionLeadResult> ResolveAsync(
        Guid leadId, bool answered, string resolvedBy, OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ResolveConversionLeadHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new ResolveConversionLeadCommand(new ConversionLeadId(leadId), answered, resolvedBy, @operator),
                    cancellationToken)
                .ConfigureAwait(false);
            return ConversionLeadResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            // The aggregate's dot-namespaced keys (conversion.resolver_required,
            // conversion.lead_already_resolved, conversion.lead_not_found) reach the page as codes it
            // localizes — never as a raw exception message.
            return ConversionLeadResult.Fail(ex.Message);
        }
    }
}

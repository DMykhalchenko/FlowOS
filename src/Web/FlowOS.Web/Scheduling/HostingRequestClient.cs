// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// A studio a teacher may send a request to host her class: its name for the «за запитом» row of the organiser sheet, and its id for the request.
public sealed record RequestableStudio(Guid TenantId, string Name, string? LogoRef);

public interface IHostingRequestClient
{
    // #7431 S6a — the studios this person may ask: an ACTIVE collaboration AND a roster entry linked to her in that studio (DEC-254). Eligibility is the CALLER's duty — the send command
    // does not check it — so the wizard asks here before it offers a studio. A caller that is the studio's own host must not offer its own studio as a request; this read does not know the caller's tenant and does not filter it.
    Task<IReadOnlyList<RequestableStudio>> GetRequestableStudiosAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

// Resolves its collaborators from a fresh DI child scope per call, so overlapping reads of a page and its children never share the circuit's DbContext (ADR-0014, #2453).
public sealed class HostingRequestClient : IHostingRequestClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<HostingRequestClient> _logger;

    public HostingRequestClient(IServiceScopeFactory scopeFactory, ILogger<HostingRequestClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<RequestableStudio>> GetRequestableStudiosAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var collaborations = await scope.ServiceProvider.GetRequiredService<ICollaborationClient>()
            .GetActiveCollaborationsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (collaborations.Count == 0)
            return [];

        var linked = await scope.ServiceProvider.GetRequiredService<IStudioInstructorRepository>()
            .GetByLinkedActorIdsAsync([actorId], cancellationToken).ConfigureAwait(false);
        var studiosWithARosterEntry = linked.Select(i => i.TenantId.Value).ToHashSet();

        var eligible = collaborations
            .Where(c => studiosWithARosterEntry.Contains(c.TenantId))
            .GroupBy(c => c.TenantId)
            .Select(g => g.First())
            .ToList();

        // A row with no name cannot be offered; say so, or an eligible studio missing from the sheet leaves no trace to find.
        foreach (var unnamed in eligible.Where(c => string.IsNullOrWhiteSpace(c.TenantName)))
            _logger.LogWarning("Studio {TenantId} is eligible for a hosting request from {ActorId} but has no name; it is not offered.", unnamed.TenantId, actorId.Value);

        return [.. eligible
            .Where(c => !string.IsNullOrWhiteSpace(c.TenantName))
            .Select(c => new RequestableStudio(c.TenantId, c.TenantName!, c.TenantLogoRef))
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// A studio a teacher may send a request to host her class: its name for the «за запитом» row of the organiser sheet, and its id for the request.
public sealed record RequestableStudio(Guid TenantId, string Name, string? LogoRef);

public interface IHostingRequestClient
{
    // #7431 S6a — the studios this person may ask: an ACTIVE collaboration AND a roster entry linked to her in that studio (DEC-254). Eligibility is the CALLER's duty — the send command
    // does not check it — so the wizard asks here before it offers a studio. Her own studio, if she has one, is never in the list (it is not a request).
    Task<IReadOnlyList<RequestableStudio>> GetRequestableStudiosAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

// Resolves its collaborators from a fresh DI child scope per call, so overlapping reads of a page and its children never share the circuit's DbContext (ADR-0014, #2453).
public sealed class HostingRequestClient : IHostingRequestClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public HostingRequestClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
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

        return [.. collaborations
            .Where(c => studiosWithARosterEntry.Contains(c.TenantId))
            .GroupBy(c => c.TenantId)
            .Select(g => g.First())
            .Where(c => !string.IsNullOrWhiteSpace(c.TenantName))
            .Select(c => new RequestableStudio(c.TenantId, c.TenantName!, c.TenantLogoRef))
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}

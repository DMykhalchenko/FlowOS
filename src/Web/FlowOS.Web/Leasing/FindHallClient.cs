// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

/// <summary>#7361 — the Web seam of «Знайти зал». A page asks this; it never holds the handlers.</summary>
public interface IFindHallClient
{
    Task<IReadOnlyList<FoundHall>> FindAsync(FindFreeHallsQuery query, CancellationToken cancellationToken);
}

/// <summary>One DI scope per call: in Blazor Server the circuit shares one DbContext, and a search runs next to whatever else the page loads
/// (AGENTS.md → Architecture Rules, ADR-0014), so the handler and its repositories are resolved from a child scope, never injected.</summary>
public sealed class FindHallClient : IFindHallClient
{
    private readonly IServiceScopeFactory _scopes;

    public FindHallClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<IReadOnlyList<FoundHall>> FindAsync(FindFreeHallsQuery query, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<FindFreeHallsHandler>().HandleAsync(query, cancellationToken).ConfigureAwait(false);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Geo;

// #10923 (owner 19.11) — the first source of the phone catalogue's city order: the city in the signed-in person's own profile. Only an order, never a filter.
public interface IViewerProfileCityClient
{
    // The city of the signed-in person's practitioner profile, else of their student profile; null for a guest or a person who set none.
    Task<string?> GetOwnCityAsync(CancellationToken cancellationToken);

    // The same city of a person the caller already knows: a request of the app has no circuit to ask (#13923).
    Task<string?> GetCityAsync(PlatformActorId person, CancellationToken cancellationToken);
}

// ADR-0014: every operation resolves its handlers from a fresh DI child scope; only the viewer's identity comes from the circuit.
// `IServiceProvider` here IS the circuit's scope: the viewer's own provider is asked for at the moment of the question, not held (the scope-isolation guard refuses a held Scoped dependency).
public sealed class ViewerProfileCityClient(IServiceProvider circuit, IServiceScopeFactory scopeFactory) : IViewerProfileCityClient
{
    public async Task<string?> GetOwnCityAsync(CancellationToken cancellationToken)
    {
        var user = (await circuit.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync().ConfigureAwait(false)).User;
        if (user.Identity?.IsAuthenticated != true
            || !Guid.TryParse(user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value, out var id))
            return null;

        return await GetCityAsync(new PlatformActorId(id), cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> GetCityAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var practitioner = await scope.ServiceProvider.GetRequiredService<GetOwnPractitionerProfileHandler>()
            .HandleAsync(new GetOwnPractitionerProfileQuery(person), cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(practitioner?.Location))
            return practitioner.Location;

        var student = await scope.ServiceProvider.GetRequiredService<GetStudentProfileHandler>()
            .HandleAsync(new GetStudentProfileQuery(person), cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(student?.Location) ? null : student.Location;
    }
}

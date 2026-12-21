// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// A fresh DI child scope per call (ADR-0014): the sheet checks the address while other components on the
// circuit read their own data.
public sealed class TeacherActivationClient : ITeacherActivationClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TeacherActivationClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<TeacherSlugCheck> CheckSlugAsync(PlatformActorId actorId, string slug, string city, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CheckTeacherSlugHandler>();
        return await handler.HandleAsync(new CheckTeacherSlugQuery(actorId, slug, city), cancellationToken).ConfigureAwait(false);
    }
}

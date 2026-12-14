// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Consent;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Account;

namespace FlowOS.Web.DeveloperPlatform;

// Resolved per operation from a fresh scope (ADR-0014).
public sealed class ConsentClient(IServiceScopeFactory scopes)
{
    // The name for the header's avatar; null when the account has none.
    public async Task<string?> NameAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var identity = await scope.ServiceProvider.GetRequiredService<IAccountIdentityReader>()
            .ReadAsync(new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false);
        return identity?.DisplayName;
    }

    public async Task<ConsentView?> GetAsync(ConsentLink link, Guid actorId, CancellationToken cancellationToken)
    {
        if (link.ToRequest() is not { } request)
            return null;

        await using var scope = scopes.CreateAsyncScope();
        var question = await scope.ServiceProvider.GetRequiredService<DescribeConsentHandler>()
            .HandleAsync(request, new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false);
        if (question is null)
            return null;

        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var spaces = new List<ConsentViewSpace>();
        foreach (var space in question.Spaces)
        {
            var tenant = await tenants.FindAsync(space.TenantId, cancellationToken).ConfigureAwait(false);
            if (tenant is not null)
                spaces.Add(new ConsentViewSpace(space.TenantId.Value, tenant.Name, space.Added));
        }

        return new ConsentView(
            question.AppName, question.DeveloperName, new Uri(request.RedirectUri).Host, question.Scopes,
            [.. spaces.OrderBy(s => s.Name, StringComparer.CurrentCulture)]);
    }
}

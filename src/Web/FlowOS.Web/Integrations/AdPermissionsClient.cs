// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Web.Integrations;

// Not behind the release flag: a permission given while it was on can still be seen and taken back. Each operation has its own child scope (ADR-0014).
public sealed class AdPermissionsClient(IServiceScopeFactory scopeFactory, TimeProvider time) : IAdPermissionsClient
{
    public async Task<IReadOnlyList<AdPermissionRow>> ListAsync(Guid visitorKey, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var kept = await services.GetRequiredService<IAdClickPermissionRepository>()
            .ListCurrentAsync(visitorKey, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);

        var rows = new List<AdPermissionRow>(kept.Count);
        foreach (var permission in kept)
        {
            var (recipient, name) = await RecipientOfAsync(services, permission, cancellationToken).ConfigureAwait(false);
            // No space or teacher any more: their connection went with them, so nothing can be sent and there is nobody to name.
            if (name is not null)
                rows.Add(new AdPermissionRow(AdsRecipientKey.Of(recipient), name, permission.ExpiresAt));
        }

        return rows;
    }

    public async Task WithdrawAsync(Guid visitorKey, string recipientKey, CancellationToken cancellationToken)
    {
        if (AdsRecipientKey.Parse(recipientKey) is not { } recipient)
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RefuseAdClickHandler>()
            .HandleAsync(new RefuseAdClickCommand(recipient, visitorKey), cancellationToken).ConfigureAwait(false);
    }

    public async Task WithdrawAllAsync(Guid visitorKey, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var refuse = services.GetRequiredService<RefuseAdClickHandler>();
        foreach (var permission in await services.GetRequiredService<IAdClickPermissionRepository>()
            .ListCurrentAsync(visitorKey, time.GetUtcNow(), cancellationToken).ConfigureAwait(false))
        {
            AdsRecipient recipient = permission switch
            {
                SpaceAdClickPermission space => new AdsRecipient.Space(space.TenantId),
                TeacherAdClickPermission teacher => new AdsRecipient.Teacher(teacher.ActorId),
                _ => throw new InvalidOperationException($"No recipient for {permission.GetType().Name}"),
            };
            await refuse.HandleAsync(new RefuseAdClickCommand(recipient, visitorKey), cancellationToken).ConfigureAwait(false);
        }
    }

    // The name stands even when the page of the space or the teacher is closed by now: the visitor allowed it under that name.
    private static async Task<(AdsRecipient Recipient, string? Name)> RecipientOfAsync(IServiceProvider services, AdClickPermission permission, CancellationToken cancellationToken)
    {
        switch (permission)
        {
            case SpaceAdClickPermission space:
                var tenant = await services.GetRequiredService<ITenantRepository>().FindAsync(space.TenantId, cancellationToken).ConfigureAwait(false);
                return (new AdsRecipient.Space(space.TenantId), tenant?.Name);
            case TeacherAdClickPermission teacher:
                var profile = await services.GetRequiredService<IPractitionerProfileRepository>().FindByActorAsync(teacher.ActorId, cancellationToken).ConfigureAwait(false);
                return (new AdsRecipient.Teacher(teacher.ActorId), profile?.DisplayName);
            default:
                throw new ArgumentOutOfRangeException(nameof(permission));
        }
    }
}

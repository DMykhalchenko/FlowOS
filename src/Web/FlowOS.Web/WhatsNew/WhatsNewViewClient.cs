// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.WhatsNew;

// Resolves UserManager from a fresh DI child scope per operation (ADR-0014): the circuit's DbContext is shared by every component on screen.
public sealed class WhatsNewViewClient(IServiceScopeFactory scopeFactory, IChangelogSource changelog, TimeProvider clock) : IWhatsNewViewClient
{
    public async Task<int> CountNewAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user is null)
            return 0;

        if (user.WhatsNewViewedAt is not { } viewedAt)
        {
            user.MarkWhatsNewViewed(clock.GetUtcNow());
            await users.UpdateAsync(user).ConfigureAwait(false);
            return 0;
        }

        return WhatsNewCount.Since(changelog.Load().Releases, viewedAt);
    }

    public async Task MarkViewedAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user is null)
            return;

        user.MarkWhatsNewViewed(clock.GetUtcNow());
        await users.UpdateAsync(user).ConfigureAwait(false);
    }

    public async Task<DateTimeOffset?> LastViewedAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        return user?.WhatsNewViewedAt;
    }
}

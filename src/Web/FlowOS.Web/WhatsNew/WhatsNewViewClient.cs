// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.WhatsNew;

public interface IWhatsNewViewClient
{
    // How many changelog entries came out since this person last opened «Що нового». The first read for an account with no baseline takes
    // it (there is no registration date to count from) and answers zero, so nobody is told the whole history is new.
    Task<int> CountNewAsync(Guid userId, CancellationToken cancellationToken);

    Task MarkViewedAsync(Guid userId, CancellationToken cancellationToken);

    // When this person last opened «Що нового», or null when they never have; the page reads it before it marks the visit, to dot the releases that are new.
    Task<DateTimeOffset?> LastViewedAsync(Guid userId, CancellationToken cancellationToken);
}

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

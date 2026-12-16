// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Apps;

public sealed class AddAppVersionHandler(IDeveloperAccountRepository developers, IAppRegistrationRepository apps, TimeProvider clock)
{
    public async Task<int> HandleAsync(PlatformActorId actorId, AppRegistrationId appId, IReadOnlyCollection<AppScope> scopes, CancellationToken cancellationToken)
    {
        var (developer, app) = await OwnedApps.RequireAsync(developers, apps, actorId, appId, cancellationToken).ConfigureAwait(false);
        // The same rule the domain enforces for self-service (owner ruling 2026-12-14); everything else goes to review.
        var number = AppReviewRule.NeedsReview(app.Visibility, scopes)
            ? app.SubmitForReview(developer, scopes, clock.GetUtcNow())
            : app.PublishSelfService(developer, scopes, clock.GetUtcNow());
        await apps.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return number;
    }
}

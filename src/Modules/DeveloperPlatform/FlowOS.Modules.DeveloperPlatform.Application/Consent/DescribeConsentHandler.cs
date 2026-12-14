// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Consent;

public sealed class DescribeConsentHandler(
    IAppRegistrationRepository apps, IDeveloperAccountRepository developers,
    ITenantAppInstallationRepository installations, ISpaceAuthority spaces)
{
    // A scope is offered only once its words are on the approved board: Shop.Read and Leasing.Read have none yet.
    private static readonly AppScope[] Described =
    [
        AppScope.SchedulingRead, AppScope.BookingRead, AppScope.MembershipRead, AppScope.AttendanceRead,
        AppScope.ClientReadBasic, AppScope.ClientReadFull,
    ];

    // Null: the request is wrong or stale, and nothing may be allowed.
    public async Task<ConsentQuestion?> HandleAsync(ConsentRequest request, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var app = await apps.FindAsync(new AppRegistrationId(request.ClientId), cancellationToken).ConfigureAwait(false);
        if (app is null || app.HeldAt is not null
            || !string.Equals(app.RedirectUri, request.RedirectUri, StringComparison.Ordinal)
            || request.CodeChallenge.Length != AuthorizationCode.ChallengeLength)
            return null;

        var developer = await developers.FindAsync(app.DeveloperId, cancellationToken).ConfigureAwait(false);
        var version = app.Versions.Where(v => v.Status == AppVersionStatus.Published).MaxBy(v => v.Number);
        if (developer is null || developer.IsSuspended || version is null
            || version.Scopes.Any(s => !Described.Contains(s))
            || request.Asked.Any(s => !version.Scopes.Contains(s)))
            return null;

        var offered = new List<ConsentSpace>();
        foreach (var space in await spaces.GetSpacesOfAsync(actor, cancellationToken).ConfigureAwait(false))
        {
            // Owner ruling 2026-12-14: a private app is installed only by a studio its developer manages.
            if (app.Visibility == AppVisibility.Private
                && !await spaces.IsOwnerOrAdminAsync(developer.ActorId, space, cancellationToken).ConfigureAwait(false))
                continue;

            var installed = await installations.FindLiveAsync(space, app.Id, cancellationToken).ConfigureAwait(false);
            offered.Add(new ConsentSpace(space, installed is null ? [] : [.. version.Scopes.Except(installed.Scopes).Order()]));
        }

        return new ConsentQuestion(app.Name, developer.DisplayName, version.Number, [.. version.Scopes.Order()], offered);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Access;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Application.Consent;

// The consent is the install (ADR-0028 §3): it covers what the published version declares, which is what the page listed.
public sealed class AllowConsentHandler(
    DescribeConsentHandler describe, IAppRegistrationRepository apps, IDeveloperAccountRepository developers,
    ITenantAppInstallationRepository installations, IApiAccessStore access, TimeProvider clock)
{
    // The code to hand back to the app; null when nothing was allowed.
    public async Task<string?> HandleAsync(
        ConsentRequest request, PlatformActorId actor, TenantId tenantId, CancellationToken cancellationToken)
    {
        var question = await describe.HandleAsync(request, actor, cancellationToken).ConfigureAwait(false);
        if (question is null || question.Spaces.All(s => s.TenantId != tenantId))
            return null;

        var app = (await apps.FindAsync(new AppRegistrationId(request.ClientId), cancellationToken).ConfigureAwait(false))!;
        var developer = (await developers.FindAsync(app.DeveloperId, cancellationToken).ConfigureAwait(false))!;
        var now = clock.GetUtcNow();
        // True for a private app too: describe offers its developer's spaces only.
        var developerManagesStudio = app.Visibility == AppVisibility.Private;

        var installation = await installations.FindLiveAsync(tenantId, app.Id, cancellationToken).ConfigureAwait(false);
        if (installation is null)
        {
            installation = TenantAppInstallation.Install(
                tenantId, app, developer, developerManagesStudio, question.VersionNumber, question.Scopes, actor, now);
            installations.Add(installation);
        }
        else if (installation.VersionNumber < question.VersionNumber)
        {
            installation.GrantScopeConsent(
                app, developer, developerManagesStudio, question.VersionNumber, question.Scopes, actor, now);
        }

        var (code, value) = AuthorizationCode.Issue(installation, app, request.RedirectUri, request.CodeChallenge, now);
        access.Add(code);

        return await access.TrySaveAsync(cancellationToken).ConfigureAwait(false) ? value : null;
    }
}

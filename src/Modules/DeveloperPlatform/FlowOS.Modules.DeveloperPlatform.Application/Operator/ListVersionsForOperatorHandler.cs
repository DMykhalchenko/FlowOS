// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

public sealed class ListVersionsForOperatorHandler(IDeveloperAccountRepository developers, IAppRegistrationRepository apps)
{
    public async Task<IReadOnlyList<VersionForOperator>> HandleAsync(CancellationToken cancellationToken)
    {
        var rows = new List<VersionForOperator>();
        foreach (var app in await apps.GetAwaitingReviewAsync(cancellationToken).ConfigureAwait(false))
        {
            var developer = await developers.RequireAsync(app.DeveloperId, cancellationToken).ConfigureAwait(false);
            var waiting = app.Versions.Single(v => v.Status == AppVersionStatus.PendingReview);

            // «New» is measured against what studios could last install; the first version has nothing to compare with.
            var last = app.Versions
                .Where(v => v.Number < waiting.Number && v.Status is AppVersionStatus.Published or AppVersionStatus.Deprecated)
                .OrderByDescending(v => v.Number)
                .FirstOrDefault();

            rows.Add(new VersionForOperator(
                app.Id, app.Name, app.Visibility, waiting.Number, waiting.SubmittedAt, waiting.Scopes,
                last is null ? [] : [.. waiting.Scopes.Except(last.Scopes)],
                app.WebhookUrl, app.RedirectUri,
                developer.DisplayName, developer.VerifiedAt, developer.SuspendedAt, developer.SuspensionKind));
        }

        return [.. rows.OrderByDescending(r => r.SubmittedAt)];
    }
}

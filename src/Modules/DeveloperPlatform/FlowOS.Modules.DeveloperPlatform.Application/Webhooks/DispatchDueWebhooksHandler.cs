// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;

namespace FlowOS.Modules.DeveloperPlatform.Application.Webhooks;

public sealed class DispatchDueWebhooksHandler(
    IWebhookDeliveryRepository deliveries,
    ITenantAppInstallationRepository installations,
    IAppRegistrationRepository apps,
    IDeveloperAccountRepository developers,
    IWebhookSender sender,
    TimeProvider time)
{
    // shortcut: one queue, sent one at a time, so a hanging endpoint delays the others (10 s each); a per-app share of the
    // tick before the first third-party install. Finished rows are kept: a retention period comes with the same step.
    public const int Batch = 50;

    public async Task HandleAsync(CancellationToken cancellationToken)
    {
        // Without a signing key nothing leaves: the deliveries wait.
        if (!sender.IsConfigured)
            return;

        var due = await deliveries.GetDueAsync(time.GetUtcNow(), Batch, cancellationToken).ConfigureAwait(false);
        foreach (var delivery in due)
        {
            await DispatchAsync(delivery, cancellationToken).ConfigureAwait(false);
            // One row per commit: a crash repeats at most one request.
            await deliveries.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Authorisation is read again here, not taken from the enqueue (blueprint §4).
    private async Task DispatchAsync(WebhookDelivery delivery, CancellationToken cancellationToken)
    {
        var installation = await installations.FindAsync(delivery.InstallationId, cancellationToken).ConfigureAwait(false);
        var app = installation is { IsLive: true } && installation.Scopes.Contains(delivery.Scope)
            ? await apps.FindAsync(installation.AppId, cancellationToken).ConfigureAwait(false)
            : null;
        var developer = app is null ? null : await developers.FindAsync(app.DeveloperId, cancellationToken).ConfigureAwait(false);
        if (app?.WebhookUrl is not { } url || developer is null || developer.IsSuspended)
        {
            delivery.Cancel(time.GetUtcNow());
            return;
        }

        var error = await sender
            .SendAsync(new WebhookRequest(url, delivery.TenantId, app.Id, delivery.Body), cancellationToken)
            .ConfigureAwait(false);
        if (error is null)
            delivery.RecordSuccess(time.GetUtcNow());
        else
            delivery.RecordFailure(error, time.GetUtcNow());
    }
}

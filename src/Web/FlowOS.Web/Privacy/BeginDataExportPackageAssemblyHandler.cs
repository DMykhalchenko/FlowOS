// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #4619 — the automated data-export path's first hop: a request arrived, so assemble the dossier, store
/// it, mint the delivery link and send the person the message carrying it.
/// </summary>
/// <remarks>
/// <para><b>Why the notification is sent HERE rather than by a consumer of <c>DataExportPackageBuilt</c>.</b>
/// The Task describes a separate package-built notification handler, and that shape cannot work: the
/// delivery token is minted inside <c>Build</c>, returned once to this caller, and afterwards only ever
/// COMPARED against — the event does not carry it and <c>GetDataExportPackageByIdQuery</c> deliberately
/// refuses to expose it, because a read surface that returned the token would be a second way to reach the
/// dossier. So the one place that can address the link is the one that was handed it.</para>
///
/// <para><b>A failure here fails the package and stops.</b> Not rethrown: the outbox retries a throwing
/// handler, and re-entering the automated path around a failed package would put an automated send and the
/// operator's own manual one in flight at once. <c>Fail</c> leaves <c>PrivacyRequest</c> untouched, so the
/// request stays in the admin queue with a reason naming what went wrong — the owner ruling on #4539.</para>
///
/// <para><b>Delivery is NOT recorded here.</b> Requesting a notification only enqueues it; the ruling is
/// that the transport must have accepted it. <see cref="DataExportDeliveryTracker"/> is what closes that
/// loop, off the Notifications module's own <c>NotificationSent</c>.</para>
/// </remarks>
public sealed class BeginDataExportPackageAssemblyHandler : IOutboxEventHandler
{
    // Email carries the link because the archive expires and the person may not be looking at FlowOS;
    // in-app because that is where they asked for it. Only the email leg reports a transport verdict —
    // an in-app row is marked Sent inside Create() and raises no NotificationSent — which is why the
    // tracker keys on that one and this handler sends both.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    private readonly DataExportPackageAssembler _assembler;
    private readonly IPrivacyExportStore _store;
    private readonly IDataExportPackageRepository _packages;
    private readonly BuildDataExportPackageHandler _build;
    private readonly FailDataExportPackageHandler _fail;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<BeginDataExportPackageAssemblyHandler> _logger;

    public BeginDataExportPackageAssemblyHandler(
        DataExportPackageAssembler assembler,
        IPrivacyExportStore store,
        IDataExportPackageRepository packages,
        BuildDataExportPackageHandler build,
        FailDataExportPackageHandler fail,
        RequestNotificationHandler requestNotification,
        ILogger<BeginDataExportPackageAssemblyHandler> logger)
    {
        _assembler = assembler;
        _store = store;
        _packages = packages;
        _build = build;
        _fail = fail;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.DataExportRequested).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DataExportRequestedPayload>(message.Payload);

        // Every member, not just the null literal: `Deserialize` returns null only for a JSON `null`, so a
        // payload missing a field would pass a bare `?? throw` and die further down on a
        // NullReferenceException naming neither the field nor the event.
        if (payload?.ActorId is null || payload.RequestId is null)
            throw new InvalidOperationException("outbox.privacy_request_unreadable");

        var actorId = new PlatformActorId(payload.ActorId.Value);
        var requestId = new PrivacyRequestId(payload.RequestId.Value);

        // The redelivery guard, and it is a guard against WORK, not against a wrong outcome: the build
        // handler already refuses to mint a second link and deletes the redundant archive. Asking first
        // is what stops a redelivery assembling and storing a whole second dossier to have it deleted a
        // moment later. Any existing package means the decision was already taken — built (the person
        // holds a link), delivered, or failed (the request belongs to a human now).
        if (await _packages.FindByRequestAsync(requestId, cancellationToken).ConfigureAwait(false) is not null)
            return;

        byte[] archive;
        var reference = PrivacyExportArtifact.NewReference();

        try
        {
            archive = await _assembler.AssembleAsync(actorId, cancellationToken).ConfigureAwait(false);
            await _store.PutAsync(reference, archive, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The reason names the STAGE, never the exception text: it is shown to an operator in the
            // privacy queue, and an exception message can carry a connection string or a key.
            _logger.LogError(ex, "Assembling the data export for privacy request {RequestId} failed.", requestId.Value);
            await FailAsync(actorId, requestId, "privacy.export_assembly_failed", cancellationToken).ConfigureAwait(false);
            return;
        }

        BuiltDataExportPackage? built;

        try
        {
            built = await _build
                .HandleAsync(new BuildDataExportPackageCommand(actorId, requestId, reference), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Recording the built data-export package for privacy request {RequestId} failed.", requestId.Value);
            await FailAsync(actorId, requestId, "privacy.export_build_failed", cancellationToken).ConfigureAwait(false);
            return;
        }

        // Null means a concurrent delivery got there first and its package is not deliverable — failed, or
        // still being assembled. It already deleted this attempt's archive. Nothing to send.
        if (built is null)
            return;

        await SendAsync(actorId, requestId, built, cancellationToken).ConfigureAwait(false);
    }

    private async Task SendAsync(
        PlatformActorId actorId,
        PrivacyRequestId requestId,
        BuiltDataExportPackage built,
        CancellationToken cancellationToken)
    {
        var recipient = RecipientRef.ForActor(actorId.Value).ToString();

        // The package id, not the request id: it is what the delivery tracker maps a NotificationSent back
        // to, and it is unique to this one handover.
        var correlationKey = built.PackageId.Value.ToString();

        // App-relative, so NotificationTarget accepts it and the letter renders it as its own CTA against
        // the configured base url. The TOKEN travels in it, which is a deliberate and bounded trade: the
        // parameter bag is never scrubbed, so this credential rests on the notification row — readable
        // only by its own recipient, and useless after the link's seven days.
        var route = DataExportDownloadEndpoints.RouteFor(built.PackageId, built.Token);
        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = route };

        var accepted = false;

        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        TenantId.Platform,
                        channel,
                        PrivacyNotificationTemplateKeys.ExportReady,
                        recipient,
                        correlationKey,
                        parameters),
                    cancellationToken).ConfigureAwait(false);

                accepted = true;
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // A redelivery that got past the package check above — the row this attempt would write is
                // already there, which is the outcome wanted rather than a failure.
                accepted = true;
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "The domain refused the export-ready notification on channel {Channel} for privacy request {RequestId}: {Code}.",
                    channel, requestId.Value, ex.Message);
            }
        }

        // Refused on EVERY channel: the person has a link nothing will ever hand them, and the request
        // would sit open with no one told why. Failing gives it to the operator queue with a reason.
        if (!accepted)
            await FailAsync(actorId, requestId, "privacy.export_notification_refused", cancellationToken).ConfigureAwait(false);
    }

    private async Task FailAsync(
        PlatformActorId actorId, PrivacyRequestId requestId, string reason, CancellationToken cancellationToken)
    {
        try
        {
            await _fail
                .HandleAsync(new FailDataExportPackageCommand(actorId, requestId, reason), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Recording the failure is itself best-effort — and it is the LAST thing this handler can do,
            // so a throw here would only turn a request that is already a human's problem into a poison
            // outbox row that retries the whole assembly forever.
            _logger.LogError(ex, "Recording the data-export failure for privacy request {RequestId} failed.", requestId.Value);
        }
    }

    // Nullable against the usual rule, for the reason the check above gives: this is JSON off a database
    // row, not a value the type system vouches for. Value objects serialise as { "Value": "<guid>" }.
    private sealed record DataExportRequestedPayload(GuidValue? ActorId, GuidValue? RequestId, DateTimeOffset RequestedAtUtc);

    private sealed record GuidValue(Guid Value);
}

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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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
    // EMAIL ONLY, and the three reasons are worth stating because the obvious choice is to add the in-app
    // card every sibling in this folder sends.
    //
    // It is the only channel that reports a TRANSPORT VERDICT — an in-app row is marked Sent inside
    // Create() and raises no NotificationSent — so it is the only one that can close this loop at all,
    // and a handover counted on a channel that never answers would leave the request open forever with
    // nothing recording why. It is the only one that reaches someone who is not looking at FlowOS, which
    // is most people a week after they asked. And the in-app card, specifically, could not carry this
    // link: its destination is followed with Nav.NavigateTo through the Blazor Router, which renders the
    // not-found page for anything that is not a @page — and this download is a minimal-API endpoint.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email];

    private readonly IConfiguration _configuration;
    private readonly DataExportPackageAssembler _assembler;
    private readonly IPrivacyExportStore _store;
    private readonly IDataExportPackageRepository _packages;
    private readonly BuildDataExportPackageHandler _build;
    private readonly IServiceScopeFactory _scopes;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<BeginDataExportPackageAssemblyHandler> _logger;

    public BeginDataExportPackageAssemblyHandler(
        IConfiguration configuration,
        DataExportPackageAssembler assembler,
        IPrivacyExportStore store,
        IDataExportPackageRepository packages,
        BuildDataExportPackageHandler build,
        IServiceScopeFactory scopes,
        RequestNotificationHandler requestNotification,
        ILogger<BeginDataExportPackageAssemblyHandler> logger)
    {
        _configuration = configuration;
        _assembler = assembler;
        _store = store;
        _packages = packages;
        _build = build;
        _scopes = scopes;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    /// <summary>The body parameter the export-ready letter substitutes its absolute link into.</summary>
    internal const string DownloadUrlParameter = "DownloadUrl";

    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.DataExportRequested).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DataExportRequestedPayload>(message.Payload);

        // Every member, not just the null literal: `Deserialize` returns null only for a JSON `null`, so a
        // payload missing a field would pass a bare `?? throw` and die further down on a
        // NullReferenceException naming neither the field nor the event.
        if (payload?.ActorId is null || payload.RequestId is null)
            throw new InvalidOperationException("outbox.privacy_request_unreadable");

        await AssembleForRequestAsync(
                new PlatformActorId(payload.ActorId.Value), new PrivacyRequestId(payload.RequestId.Value), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The whole assembly attempt for one request — shared by the outbox delivery above and by
    /// <see cref="OrphanedDataExportRequestSweepWorker"/> (#4678), which drives the same attempt for a
    /// request whose <c>DataExportRequested</c> event was drained before this handler existed to catch it.
    /// Both callers get the same redelivery guard, the same failure handling, and the same notification —
    /// there is exactly one way a request becomes a built-and-delivered package.
    /// </summary>
    public async Task AssembleForRequestAsync(
        PlatformActorId actorId, PrivacyRequestId requestId, CancellationToken cancellationToken)
    {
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

            // The bytes are already in the store and no row will ever name them. IPrivacyExportStore has
            // no listing operation by design, so nothing afterwards could find this object again: a
            // complete personal dossier would sit in the bucket, unreachable and uncollectable. This is
            // the one moment the reference is still known. Best-effort, like the failure record below —
            // and in that order, so a store that also refuses cannot cost us the reason.
            await FailAsync(actorId, requestId, "privacy.export_build_failed", cancellationToken).ConfigureAwait(false);
            await ForgetAsync(reference, cancellationToken).ConfigureAwait(false);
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

        // THE LETTER'S OWN TEXT MUST CARRY THE LINK, not only its HTML button.
        //
        // EmailLetterComposer renders the CTA from TargetRoute against the configured origin, and returns
        // null when no origin is configured — prod declares `Account__BaseUrl` with an empty default — so
        // the mail then goes out as the plain-text body alone. A body that says "open the link below"
        // above nothing, followed by MarkSent, would record a GDPR obligation as discharged against a
        // message that handed over nothing. The same holds for any text-only mail client. So the URL is
        // an ordinary template parameter of the body as well (the shape the password-reset mail already
        // uses), and if there is no origin to build one from, this refuses to send at all.
        var origin = FirstConfigured(_configuration["Account:BaseUrl"], _configuration["Seo:BaseUrl"]);

        if (origin is null)
        {
            _logger.LogError(
                "No Account:BaseUrl or Seo:BaseUrl is configured, so the export link for privacy request "
                + "{RequestId} cannot be written into a message. The request stays open for the manual path.",
                requestId.Value);
            await FailAsync(actorId, requestId, "privacy.export_no_delivery_origin", cancellationToken).ConfigureAwait(false);
            return;
        }

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = route,
            [DownloadUrlParameter] = origin + route,
        };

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

    // The origin a person follows a link to from an email, resolved exactly as EmailLetterComposer does —
    // Account:BaseUrl first, Seo:BaseUrl second — because the two must not disagree about where this link
    // points. An EMPTY value is not a configured one: both deploy composes declare
    // `Account__BaseUrl: ${Account__BaseUrl:-}`, so on a host whose .env omits it the variable exists and
    // is "", which `??` would happily select.
    private static string? FirstConfigured(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
                return candidate.Trim().TrimEnd('/');
        }

        return null;
    }

    /// <summary>Record why this went to a human — in a scope of its own, deliberately.</summary>
    /// <remarks>
    /// The failure this is most needed for is a <c>Build</c> whose commit threw, and that leaves an ADDED
    /// package tracked on the shared scoped <c>PlatformDbContext</c>. The failing command asks the
    /// database whether a package exists, which cannot see an uncommitted insert, so it would begin a
    /// SECOND one — and the save would then try to write both, hit the one-package-per-request unique
    /// index, and be swallowed here. The reason would be lost precisely in the case it exists for. A
    /// child scope gives it a context holding nothing, which is the only state that question has a
    /// correct answer in (ADR-0014's reasoning, arriving through a background handler rather than a
    /// circuit).
    /// </remarks>
    private async Task FailAsync(
        PlatformActorId actorId, PrivacyRequestId requestId, string reason, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();

            await scope.ServiceProvider.GetRequiredService<FailDataExportPackageHandler>()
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

    private async Task ForgetAsync(string reference, CancellationToken cancellationToken)
    {
        try
        {
            await _store.DeleteAsync(reference, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Nothing better is available here — the alternative to logging it is throwing, which would
            // redeliver the whole assembly and store a second dossier beside the one we failed to remove.
            _logger.LogError(ex, "Deleting the orphaned data-export archive {Reference} failed.", reference);
        }
    }

    // Nullable against the usual rule, for the reason the check above gives: this is JSON off a database
    // row, not a value the type system vouches for. Value objects serialise as { "Value": "<guid>" }.
    private sealed record DataExportRequestedPayload(GuidValue? ActorId, GuidValue? RequestId, DateTimeOffset RequestedAtUtc);

    private sealed record GuidValue(Guid Value);
}

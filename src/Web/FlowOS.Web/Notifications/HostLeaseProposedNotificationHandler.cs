// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #5953 — tells the practitioner a venue has offered them a hall. <c>HostLeaseProposed</c> had
/// <b>zero</b> consumers: the event was raised by <c>HostLease.Propose</c> and nothing anywhere subscribed
/// to it, so the only way to learn about an offer was to go and look for it.
/// </summary>
/// <remarks>
/// <para><b>An <see cref="IOutboxEventHandler"/>, never a post-commit dispatch.</b> The outbox already
/// delivers every aggregate's events inside the committing transaction; the gap on this project is always
/// consumers (AGENTS.md). Registering here is also what makes the notification survive a proposal whose
/// own request fails — and refuse to exist for one that rolled back.</para>
///
/// <para><b>Two channels, and each answers a different question.</b> <c>InApp</c> is the notification
/// centre, whose delivery IS display — it needs no binding, cannot rest <c>Requested</c> forever, and is
/// what puts the offer in front of someone already in the product, beside the «Оренда приміщень» badge.
/// <c>Email</c> is what reaches a practitioner who is not in the product at all, which is the actual
/// defect: the offer was invisible until they happened to look. The nearest precedent, the mirror event
/// «collaboration.invited» (a studio inviting a practitioner), sends Email for exactly that reason.
/// Telegram is deliberately absent: it reaches only a bound account, and adding a channel whose
/// <c>recipient_not_resolved</c> failures are the normal case buys retries, not readers.</para>
///
/// <para><b>Idempotent by the database, not by a check.</b> The correlation key is the lease's own id, so a
/// redelivered outbox message collides with the row the first attempt wrote (unique on
/// tenant/recipient/correlation/channel/template) and is refused there rather than raced here. One lease is
/// proposed once — <c>Propose</c> is a factory, and every later transition raises a different event.</para>
///
/// <para><b>What the message carries</b> (§11a's Required Content Contract): the studio's name, the window,
/// and the rate — the concrete thing that happened — plus a <c>TargetRoute</c> to the cell where the answer
/// is given. The hall is deliberately not a parameter: naming it needs Scheduling's hall list per tenant,
/// its «вся студія» case is a localized word rather than a value, and the row the link lands on already
/// spells the scope out. A missing parameter degrades the whole body to the static text
/// (<see cref="EmailTemplateResolver"/>), never a half-filled string.</para>
/// </remarks>
public sealed class HostLeaseProposedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "lease.proposed";

    private static readonly NotificationChannel[] Channels = [NotificationChannel.InApp, NotificationChannel.Email];

    private readonly ITenantRepository _tenants;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly StudioTime _studioTime;
    private readonly ILogger<HostLeaseProposedNotificationHandler> _logger;

    public HostLeaseProposedNotificationHandler(
        ITenantRepository tenants,
        RequestNotificationHandler requestNotification,
        StudioTime studioTime,
        ILogger<HostLeaseProposedNotificationHandler> logger)
    {
        _tenants = tenants;
        _requestNotification = requestNotification;
        _studioTime = studioTime;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Leasing.Domain.Events.HostLeaseProposed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<HostLeaseProposedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.host_lease_proposed_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);
        var tenant = await _tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);

        var parameters = BuildParameters(tenant?.Name, payload);

        // The lease is owned by the STUDIO, so the notification is written under the studio's tenant while
        // being addressed to an actor outside it — the same shape «collaboration.invited» has, and the
        // reason GetNotificationsByRecipientQuery is not tenant-scoped for the reader.
        var recipient = $"actor:{payload.GranteeActorId.Value}";
        var correlation = payload.HostLeaseId.Value.ToString();

        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(tenantId, channel, TemplateKey, recipient, correlation, parameters, IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // At-least-once delivery replaying an event already handled on this channel. The person has
                // the message; letting this bubble would make the drain retry forever.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                // A domain refusal is PERMANENT for this event — the channel is muted, quiet hours defer
                // it, a rule says no — and it will say no again. Swallowed and LOGGED: silence is what made
                // this class of gap invisible in the first place (#2648/#2705). A non-domain fault still
                // bubbles, and must: that one is a bug a retry can genuinely fix.
                _logger.LogWarning(
                    "Domain refused the lease.proposed notification on channel {Channel} for outbox message {OutboxId}: {Code}. "
                    + "Not retried — a rejection does not become acceptance.",
                    channel, message.Id, ex.Message);
            }
        }
    }

    // Formatted at REQUEST time, in the product default culture rather than the ambient one: this runs in
    // the outbox drain worker, which has no request culture, so the ambient culture is the host process's —
    // English on a container that ships no LANG (#4681). The residual gap is the same one every other
    // handler carries and is named there: the recipient's own language is not persisted yet (#1015).
    private IReadOnlyDictionary<string, string> BuildParameters(string? studioName, HostLeaseProposedPayload payload)
    {
        using var _ = NotificationCulture.Render();

        var parameters = new Dictionary<string, string>
        {
            // Two corrections, and the second is the one a reviewer caught before it shipped.
            //
            // EffectiveToUtc is EXCLUSIVE (HostLease.AuthorisesAt reads `now < EffectiveToUtc`), so the raw
            // value renders one day too many — the same correction HostLeaseStateFormatter.Window makes,
            // and the same defect it was written for (#4646, found live).
            //
            // And the conversion is the STUDIO's clock, never `.LocalDateTime`. This runs in the outbox
            // drain worker, which has no request context, so "local" is the HOST PROCESS's zone — UTC on
            // every deployed container. A window whose boundary was stored as Kyiv midnight (21:00Z the
            // previous day) then renders a day EARLY, which is #4646's off-by-one wearing the opposite
            // sign. `StudioTime.ToDisplay` is what the sibling handler uses for exactly this reason
            // (WaitlistPromotedNotificationHandler, #5640/#4681).
            ["Window"] =
                $"{_studioTime.ToDisplay(payload.EffectiveFromUtc):dd.MM.yyyy} – {_studioTime.ToDisplay(payload.EffectiveToUtc.AddSeconds(-1)):dd.MM.yyyy}",

            // Zero is a real term, not a missing value: DEC-098 makes a free lease a legitimate grant, and
            // «0,00 ₴» reads as a field nobody filled in.
            ["Price"] = payload.RateKopecks == 0
                ? AdminText.Get("State.HostLease.Free")
                : AdminMoneyDisplay.Format(payload.RateKopecks),

            // Where the answer is given — the cell, resolved by NotificationTarget from this stored value
            // rather than from the template key (#4139's mechanism, used here because the destination is a
            // feed group and the key alone would have to hardcode it in the resolver's switch).
            // #6296 — «Оренда приміщень» is now a sub-view of «Студії»; this names that surface directly
            // rather than the retired ?group=leased-halls alias (which still resolves permanently to the
            // same place, so a row written before this change keeps working unchanged).
            [NotificationParameterKeys.TargetRoute] = $"/me/feed?group={FeedGroupPolicy.StudioRelationsId}&view={FeedGroupPolicy.ViewLeases}",
        };

        // Absent rather than blank when the tenant no longer resolves: a missing required parameter degrades
        // the body to its parameter-free text, which is honest, while an empty Name would print a sentence
        // with a hole in it.
        if (!string.IsNullOrWhiteSpace(studioName))
            parameters["Name"] = studioName;

        return parameters;
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record HostLeaseProposedPayload(
        GuidValue HostLeaseId,
        GuidValue TenantId,
        GuidValue GranteeActorId,
        Guid? HallId,
        DateTimeOffset EffectiveFromUtc,
        DateTimeOffset EffectiveToUtc,
        long RateKopecks,
        DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}

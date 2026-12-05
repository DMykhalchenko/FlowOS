// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record RequestNotificationCommand(
    // Null for a notification of a class with no studio (DEC-366): legal only with an `actor:` recipient.
    TenantId? TenantId,
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey,
    IReadOnlyDictionary<string, string> Parameters,
    // Set by a bridge handler from OutboxMessage.WasRequeued — true only for an operator's explicit
    // requeue (#5987), never an ordinary at-least-once retry. Swaps the duplicate check from
    // pending-only to status-agnostic (#6019/#6053): a requeue must not re-send a notification whose
    // first attempt already reached Sent.
    bool IsRequeue = false)
{
    public RequestNotificationCommand(
        TenantId? TenantId,
        NotificationChannel Channel,
        string TemplateKey,
        string RecipientRef,
        string CorrelationKey)
        : this(TenantId, Channel, TemplateKey, RecipientRef, CorrelationKey, ImmutableDictionary<string, string>.Empty, IsRequeue: false)
    {
    }
}

public sealed class RequestNotificationHandler
{
    private readonly INotificationRepository _repository;
    private readonly INotificationPreferenceRepository _preferences;
    private readonly IPlatformNotificationPreferenceRepository _platformPreferences;
    private readonly IQuietHoursRepository _quietHours;
    private readonly IDigestPreferenceRepository _digestPreferences;
    private readonly ITenantNotificationDefaultsRepository _tenantDefaults;
    private readonly TimeProvider _clock;

    public RequestNotificationHandler(
        INotificationRepository repository,
        INotificationPreferenceRepository preferences,
        IPlatformNotificationPreferenceRepository platformPreferences,
        IQuietHoursRepository quietHours,
        IDigestPreferenceRepository digestPreferences,
        ITenantNotificationDefaultsRepository tenantDefaults,
        TimeProvider clock)
    {
        _repository = repository;
        _preferences = preferences;
        _platformPreferences = platformPreferences;
        _quietHours = quietHours;
        _digestPreferences = digestPreferences;
        _tenantDefaults = tenantDefaults;
        _clock = clock;
    }

    public async Task<NotificationDto> HandleAsync(RequestNotificationCommand command, CancellationToken cancellationToken)
    {
        // Reject an unroutable ref here rather than letting it fail silently in the background dispatcher
        // after five retries.
        //
        // This guard used to demand a "client:<guid>" on Telegram and nothing else — which is how it came
        // to REFUSE a teacher outright (#2671): staff are nobody's client, so no ref they could be given
        // was acceptable, and the check that existed to catch typos was quietly enforcing "you must be a
        // customer to be reachable". Both kinds route now, on every channel, so the rule is what it always
        // claimed to be: the ref must NAME somebody.
        if (!RecipientRef.TryParse(command.RecipientRef, out var parsedRecipient))
            throw new InvalidOperationException(DomainErrorCodes.Notification.InvalidRecipientRef);

        // DEC-265 (D22-R5) — «Як пройшло?» is never pushed. Refused here, where every request enters, so no handler can route around the dispatcher.
        if (command.Channel is NotificationChannel.WebPush && ChannelRouting.IsNeverPushed(command.TemplateKey))
            throw new InvalidOperationException(DomainErrorCodes.Notification.PushNotAllowed);

        // DEC-366 — refused before any tenant-scoped lookup is reached: a client ref names a studio's CRM row and cannot be read without the studio.
        if (command.TenantId is null && !parsedRecipient.IsActor)
            throw new InvalidOperationException(DomainErrorCodes.Notification.StudioLessRequiresActorRecipient);

        // ChannelConfigured / DuplicateRequest used to be caller-supplied and every caller hardcoded
        // them (true/false) — computed here instead so no future call site can get this wrong.
        //
        // #2953 — these three lookups MUST run SEQUENTIALLY, not under Task.WhenAll. They are all backed by
        // the one scoped NotificationsDbContext (through the injected repositories), and EF Core forbids two
        // operations on a single context concurrently — running them in parallel threw «A second operation
        // was started on this context instance before a previous operation completed» on every request.
        // FirstRunNudgeService caught and logged it, so the first-run nudge was NEVER delivered, silently
        // (the root of #2945). Three small awaited reads cost nothing measurable; a shared context is not
        // parallelisable. Do NOT reintroduce the concurrency without giving each lookup its own scope.
        var channelConfigured = await IsChannelConfiguredAsync(command, cancellationToken).ConfigureAwait(false);
        // #6053 — an operator requeue deliberately replays a message whose subscriber may already have
        // reached Sent, which the ordinary pending-only check does not see as a duplicate at all. Every
        // other caller (an at-least-once retry racing its own first attempt) keeps the pending-only
        // guard unchanged.
        var duplicateRequest = command.IsRequeue
            ? await _repository.ExistsAnyStatusForCorrelationAsync(
                command.TenantId, command.RecipientRef, command.CorrelationKey, command.Channel, command.TemplateKey, cancellationToken).ConfigureAwait(false)
            : await _repository.ExistsForCorrelationAsync(
                command.TenantId, command.RecipientRef, command.CorrelationKey, command.Channel, command.TemplateKey, cancellationToken).ConfigureAwait(false);
        var (deferUntilUtc, isDigest) = await ResolveDeferralAsync(command, cancellationToken).ConfigureAwait(false);

        var notification = NotificationRequest.Create(
            command.TenantId,
            command.Channel,
            command.TemplateKey,
            command.RecipientRef,
            command.CorrelationKey,
            channelConfigured,
            duplicateRequest,
            deferUntilUtc,
            isDigest,
            command.Parameters);

        // The in-memory ExistsForCorrelationAsync check above is a fast path only, not the real guard —
        // two concurrent requests for the same (tenant, recipient, correlation, channel, template) can
        // both pass it before either commits. TryAddAsync enforces the real guard via the DB's filtered
        // unique index (ux_notification_requests_pending_correlation) and reports a conflict here
        // instead of letting a raw constraint-violation exception leak out of the Infrastructure layer.
        var added = await _repository.TryAddAsync(notification, cancellationToken).ConfigureAwait(false);
        if (!added)
            throw new InvalidOperationException(DomainErrorCodes.Notification.DuplicateRequest);

        return NotificationDto.From(notification);
    }

    // TemplateKey doubles as the NotificationType key for preference lookup — no separate
    // notification-type concept exists anywhere in this module today (NotificationPreference.Create
    // uses whatever string SetNotificationPreferenceCommand was given, and the admin preferences UI
    // never derives it from a template catalog either). A recipient with no explicit preference row
    // for this (type, channel) pair defaults to enabled (opt-out model) — mandatory preferences
    // already can't be disabled via NotificationPreference.SetPreference's own isMandatory guard, so
    // there's no separate "must-configure-first" requirement to enforce here.
    //
    // #2678 — THE PREFERENCE IS LOOKED UP WHERE IT CAN ACTUALLY EXIST.
    //
    // This lookup was tenant-scoped for every recipient, and `collaboration.invited` is written under the
    // tenant of the studio doing the INVITING — one the practitioner has not met. So a teacher had no
    // tenant to save the preference under, and therefore no preference could ever be FOUND here: the
    // switch could not be honoured because it could not be expressed. A person's preference is looked up
    // by the person.
    private async Task<bool> IsChannelConfiguredAsync(RequestNotificationCommand command, CancellationToken cancellationToken)
    {
        var classification = NotificationTaxonomy.Classify(command.TemplateKey);

        // #2860 — a non-opt-outable (Transactional) type is always-on BY DEFINITION: the preference center
        // shows it always-on and offers no toggle, so the delivery gate must not honour a stale stored
        // opt-out either, or "always on" would be a lie the moment someone had turned it off before the
        // classification existed. Bypass the preference AND tenant-default lookups entirely — a tenant cannot
        // mute a person's own receipt any more than the person can (#2863).
        // D52-X26 (#11364) — except the PUSH of it: any type can be switched off for push, and a cancellation or a debt then still reaches the person by the fallback chain
        // (the e-mail / Telegram rows their handlers write, which this exception never touches). Only the person's own explicit choice counts here — a tenant default cannot mute
        // a receipt — and with none the push goes.
        if (!classification.IsOptOutable)
        {
            if (command.Channel is not NotificationChannel.WebPush || !RecipientRef.TryParse(command.RecipientRef, out var pushRecipient) || !pushRecipient.IsActor)
                return true;

            var pushChoice = await _platformPreferences.FindAsync(
                new PlatformActorId(pushRecipient.Id), command.TemplateKey, command.Channel, cancellationToken).ConfigureAwait(false);
            return pushChoice?.IsEnabled ?? true;
        }

        // Already validated above — a ref that names nobody never reaches here.
        RecipientRef.TryParse(command.RecipientRef, out var recipient);

        // The recipient's OWN explicit preference wins wherever it can exist (#2678): platform-scoped for a
        // person-addressed notification, tenant-scoped for a client-addressed one. Only when none is set does
        // the tenant default get a say.
        if (recipient.IsActor)
        {
            var platformPreference = await _platformPreferences.FindAsync(
                new PlatformActorId(recipient.Id), command.TemplateKey, command.Channel, cancellationToken)
                .ConfigureAwait(false);
            if (platformPreference is not null)
                return platformPreference.IsEnabled;
        }
        else
        {
            var preference = await _preferences.FindAsync(
                command.TenantId!.Value, command.RecipientRef, command.TemplateKey, command.Channel, cancellationToken)
                .ConfigureAwait(false);
            if (preference is not null)
                return preference.IsEnabled;
        }

        // DEC-336 (#7622) — no explicit choice and the e-mail is not mandatory: it stays off until the person switches it on in «Сповіщення».
        // Before the tenant default on purpose: a studio's default cannot switch on a letter the person never asked for. A daily digest is
        // an explicit choice about e-mail and is kept — that person asked for the letter, batched.
        if (classification.IsOffByDefaultOn(command.Channel) && !NotificationTaxonomy.IsEmailOnByDefault(command.TemplateKey))
        {
            if (!recipient.IsActor || !DigestPolicy.IsEligible(classification))
                return false;
            var digest = await _digestPreferences.FindAsync(new PlatformActorId(recipient.Id), cancellationToken).ConfigureAwait(false);
            return DigestPolicy.NextDeliveryUtc(digest?.Cadence ?? DigestCadence.Off, _clock.GetUtcNow()) is not null;
        }

        // #2863/#2895 — no explicit preference, so inherit the SENDING studio's tenant default. Two axes,
        // ANDed: the CATEGORY default (Operational on/off) and the per-CHANNEL default (is this channel on by
        // default). Both must allow delivery. A studio that never set defaults has no row, and the prior
        // behaviour applies (Operational on, every channel on) — so an unconfigured tenant changes no delivery
        // outcome. Transactional never reaches here (bypassed above), so a muted channel default can never
        // suppress a receipt (INV: Transactional stays deliverable on at least one channel).
        // DEC-366 — a request with no studio has no studio defaults to inherit: the platform's own apply (delivery allowed).
        if (command.TenantId is not { } defaultsTenant)
            return true;

        var tenantDefaults = await _tenantDefaults.FindAsync(defaultsTenant, cancellationToken).ConfigureAwait(false);
        if (tenantDefaults is null)
            return true;
        return tenantDefaults.IsEnabledByDefault(classification)
            && tenantDefaults.IsChannelEnabledByDefault(command.Channel);
    }

    // #2861/#2862 — resolve when (and how) this notification's channel dispatch is held. The record is always
    // created; this only sets DeferUntilUtc and the IsDigest flag, which the dispatch queries honour.
    //
    // Two holds, digest taking precedence over quiet hours:
    //   · DIGEST (#2862): a digest-eligible type (Low + Operational) whose recipient set a Daily cadence is
    //     held to the next daily boundary AND flagged IsDigest, so the digest worker batches it into one
    //     message rather than the per-item workers sending it.
    //   · QUIET HOURS (#2861): otherwise, a Normal/Low type requested inside the recipient's window is held to
    //     the window's end; Critical bypasses.
    //
    // Scope: both apply here for ACTOR-addressed notifications, where the person is named directly. A
    // client-addressed notification (`client:<guid>`) resolves to the person only through CRM, which this
    // module must not reference — so it is never held (delivered, not suppressed); that resolution is a
    // follow-up in the Web composition layer.
    private async Task<(DateTimeOffset? DeferUntilUtc, bool IsDigest)> ResolveDeferralAsync(
        RequestNotificationCommand command, CancellationToken cancellationToken)
    {
        RecipientRef.TryParse(command.RecipientRef, out var recipient);
        if (!recipient.IsActor)
            return (null, false);

        var actorId = new PlatformActorId(recipient.Id);
        var classification = NotificationTaxonomy.Classify(command.TemplateKey);
        var nowUtc = _clock.GetUtcNow();

        // #3651 — DigestDispatchWorker only ever queries NotificationChannel.Email (its own doc comment
        // says so: "Email only, deliberately"), so a digest hold on any other channel is a hold nobody
        // ever lifts. IsEligible is classification-only and knows nothing about channel, so without this
        // gate every Low+Operational notification on InApp/Telegram/Messenger — the six first-run nudges
        // requested on InApp, concretely — got flagged IsDigest for a recipient with Daily cadence, which
        // ALSO excludes it from per-item dispatch (NotificationRepository.GetDueForDeliveryAsync skips
        // IsDigest rows on every channel). The result was total loss: not on the digest, not one-by-one,
        // not ever. InApp's own delivery model ("delivered the moment the person can see it") never
        // wanted a digest hold to begin with.
        if (command.Channel == NotificationChannel.Email && DigestPolicy.IsEligible(classification))
        {
            var digest = await _digestPreferences.FindAsync(actorId, cancellationToken).ConfigureAwait(false);
            var digestAt = DigestPolicy.NextDeliveryUtc(digest?.Cadence ?? DigestCadence.Off, nowUtc);
            if (digestAt is not null)
                return (digestAt, true);
        }

        if (classification.Priority == NotificationPriority.Critical)
            return (null, false);

        // #2861/#2896/#6507 — the recipient's OWN quiet-hours setting wins whenever they have one, and
        // inheritance is keyed on ROW EXISTENCE, not on the window: a person who set a PlatformQuietHours row
        // has expressed a choice — even a row turned OFF means "no quiet hours for me", which neither the
        // tenant default nor the platform floor below may silently re-impose (asserted by
        // RequestNotification_PersonalQuietHoursSetButOff_IgnoresPlatformDefault).
        //
        // The tenant side of this is NOT symmetric, and that is a pre-existing limit of
        // TenantNotificationDefaults, not something this fix introduces: SetDefaultQuietHours has only one
        // "off" flag, and a studio that explicitly disabled its default is stored identically to a studio
        // that never configured one — DefaultQuietHoursWindow returns null either way (see its own doc
        // comment). So an unconfigured tenant AND an explicitly-disabled tenant both fall through to
        // PlatformQuietHoursDefault (DEC-005 "Current Direction: B") — the gap that let a Normal-priority
        // reminder fire at 2am by simple absence of configuration (#6507). A studio that wants recipients
        // reachable at any hour has no way to express that today; giving it one is a distinct, larger change
        // (a tri-state on TenantNotificationDefaults) out of scope for this fix. Critical already returned
        // above, so an urgent notification consults none of this.
        var quietHours = await _quietHours.FindAsync(actorId, cancellationToken).ConfigureAwait(false);
        QuietHoursWindow? window;
        var passThrough = QuietHoursPassThrough.None;
        if (quietHours is not null)
        {
            window = quietHours.ActiveWindow;
            passThrough = quietHours.PassThrough;
        }
        else
        {
            var tenantDefaults = command.TenantId is { } quietTenant
                ? await _tenantDefaults.FindAsync(quietTenant, cancellationToken).ConfigureAwait(false)
                : null;
            window = tenantDefaults?.DefaultQuietHoursWindow ?? PlatformQuietHoursDefault.Window;
        }
        return (QuietHoursPolicy.DeferUntil(window, classification.Priority, nowUtc, passThrough, command.TemplateKey), false);
    }
}

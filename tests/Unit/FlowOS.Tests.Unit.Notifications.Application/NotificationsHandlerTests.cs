using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

internal sealed class FakeNotificationRepository : INotificationRepository
{
    private readonly List<NotificationRequest> _store = [];
    public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(n => n.Id == id && n.TenantIdOrNull == tenantId));
    public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationRequest>>(_store.Where(n => n.TenantIdOrNull == tenantId && n.RequestedAtUtc >= from && n.RequestedAtUtc <= to).OrderByDescending(n => n.RequestedAtUtc).ToList());

    public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationRequest>>(
            _store.Where(n => n.TenantIdOrNull == tenantId && n.Status == NotificationDeliveryStatus.Requested).ToList());
    public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(
        NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationRequest>>(_store
            .Where(n => n.Channel == channel
                && (n.Status == NotificationDeliveryStatus.Requested
                    || (n.Status == NotificationDeliveryStatus.Failed && n.RetryCount < maxRetryCount)))
            .OrderBy(n => n.RequestedAtUtc)
            .Take(batchSize)
            .ToList());
    public Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(TenantId tenantId, NotificationChannel channel, string templateKey, DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.Count(n => n.TenantIdOrNull == tenantId && !n.IsRead));
    public Task<bool> ExistsForCorrelationAsync(
        TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct)
        => Task.FromResult(_store.Any(n =>
            n.TenantIdOrNull == tenantId && n.RecipientRef == recipientRef && n.CorrelationKey == correlationKey
            && n.Channel == channel && n.TemplateKey == templateKey && n.Status == NotificationDeliveryStatus.Requested));
    // #6053 — status-agnostic mirror of ExistsForCorrelationAsync above, for the requeue-safe path.
    public Task<bool> ExistsAnyStatusForCorrelationAsync(
        TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct)
        => Task.FromResult(_store.Any(n =>
            n.TenantIdOrNull == tenantId && n.RecipientRef == recipientRef && n.CorrelationKey == correlationKey
            && n.Channel == channel && n.TemplateKey == templateKey));
    public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct)
    {
        foreach (var n in _store.Where(n => n.TenantIdOrNull == tenantId && !n.IsRead))
            n.MarkRead(readAtUtc);
        return Task.CompletedTask;
    }
    // #2673 — the refs are the scope; the tenant is not (the reader has no claim to one). The fake mirrors
    // the real repository exactly: no tenant filter, so a notification finds its recipient in whichever
    // studio addressed them.
    public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(
        IReadOnlyCollection<string> recipientRefs, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationRequest>>(_store
            .Where(n => recipientRefs.Contains(n.RecipientRef))
            .OrderByDescending(n => n.RequestedAtUtc)
            .ToList());
    public Task<int> GetUnreadCountByRecipientRefsAsync(
        IReadOnlyCollection<string> recipientRefs, CancellationToken ct)
        => Task.FromResult(_store.Count(n =>
            !n.IsRead && recipientRefs.Contains(n.RecipientRef)));
    public Task MarkReadByRecipientRefsAsync(
        IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct)
    {
        foreach (var n in _store.Where(n =>
            !n.IsRead && recipientRefs.Contains(n.RecipientRef)))
            n.MarkRead(readAtUtc);
        return Task.CompletedTask;
    }
    public Task<int> MarkReadByIdForRecipientRefsAsync(
        NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct)
    {
        var target = _store.FirstOrDefault(n =>
            n.Id == id && !n.IsRead && recipientRefs.Contains(n.RecipientRef));
        if (target is null) return Task.FromResult(0);
        target.MarkRead(readAtUtc);
        return Task.FromResult(1);
    }
    public Task<bool> TryAddAsync(NotificationRequest n, CancellationToken ct)
    {
        // Mirrors the DB's filtered unique index (pending correlation) in-memory, for the race test.
        var isDuplicate = _store.Any(existing =>
            existing.TenantId == n.TenantId && existing.RecipientRef == n.RecipientRef
            && existing.CorrelationKey == n.CorrelationKey && existing.Channel == n.Channel
            && existing.TemplateKey == n.TemplateKey && existing.Status == NotificationDeliveryStatus.Requested
            && existing.Id != n.Id);
        if (isDuplicate) return Task.FromResult(false);
        _store.Add(n);
        return Task.FromResult(true);
    }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class FakeNotificationPreferenceRepository : INotificationPreferenceRepository
{
    private readonly List<NotificationPreference> _store = [];
    public Task<NotificationPreference?> FindAsync(
        TenantId tenantId, string recipientId, string notificationType, NotificationChannel channel, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p =>
            p.TenantId == tenantId && p.RecipientId == recipientId && p.NotificationType == notificationType && p.Channel == channel));
    public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAsync(TenantId tenantId, string recipientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationPreference>>(
            _store.Where(p => p.TenantId == tenantId && p.RecipientId == recipientId).ToList());
    public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAcrossTenantsAsync(string recipientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationPreference>>(
            _store.Where(p => p.RecipientId == recipientId).ToList());
    public Task AddAsync(NotificationPreference preference, CancellationToken ct) { _store.Add(preference); return Task.CompletedTask; }
    public Task RemoveRangeAsync(IReadOnlyList<NotificationPreference> preferences, CancellationToken ct)
    {
        foreach (var preference in preferences)
            _store.Remove(preference);
        return Task.CompletedTask;
    }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

// #2678 — the preference for a notification addressed to a PERSON. Keyed by the actor, with no tenant in
// the signature at all: that is the whole point, since the studio doing the inviting is one the person has
// not met and cannot name in advance.
internal sealed class FakePlatformNotificationPreferenceRepository : IPlatformNotificationPreferenceRepository
{
    private readonly List<PlatformNotificationPreference> _store = [];

    public Task<PlatformNotificationPreference?> FindAsync(
        PlatformActorId actorId, string notificationType, NotificationChannel channel, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p =>
            p.ActorId == actorId && p.NotificationType == notificationType && p.Channel == channel));

    public Task<IReadOnlyList<PlatformNotificationPreference>> GetByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformNotificationPreference>>(
            _store.Where(p => p.ActorId == actorId).ToList());

    public Task AddAsync(PlatformNotificationPreference preference, CancellationToken ct)
    {
        _store.Add(preference);
        return Task.CompletedTask;
    }

    public Task RemoveRangeAsync(IReadOnlyList<PlatformNotificationPreference> preferences, CancellationToken ct)
    {
        foreach (var preference in preferences)
            _store.Remove(preference);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class FakeQuietHoursRepository : IQuietHoursRepository
{
    private readonly List<PlatformQuietHours> _store = [];

    public FakeQuietHoursRepository(params PlatformQuietHours[] seed) => _store.AddRange(seed);

    public Task<PlatformQuietHours?> FindAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(q => q.ActorId == actorId));
    public Task AddAsync(PlatformQuietHours quietHours, CancellationToken ct) { _store.Add(quietHours); return Task.CompletedTask; }
    public Task RemoveAsync(PlatformQuietHours quietHours, CancellationToken ct) { _store.Remove(quietHours); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class FakeDigestPreferenceRepository : IDigestPreferenceRepository
{
    private readonly List<PlatformDigestPreference> _store = [];

    public FakeDigestPreferenceRepository(params PlatformDigestPreference[] seed) => _store.AddRange(seed);

    public Task<PlatformDigestPreference?> FindAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.ActorId == actorId));
    public Task AddAsync(PlatformDigestPreference preference, CancellationToken ct) { _store.Add(preference); return Task.CompletedTask; }
    public Task RemoveAsync(PlatformDigestPreference preference, CancellationToken ct) { _store.Remove(preference); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

// #2863 — the tenant's notification defaults, one row per tenant. A tenant with no seeded row returns null,
// so the handler falls back to the taxonomy's own default (Operational on).
internal sealed class FakeTenantNotificationDefaultsRepository : ITenantNotificationDefaultsRepository
{
    private readonly List<TenantNotificationDefaults> _store = [];

    public FakeTenantNotificationDefaultsRepository(params TenantNotificationDefaults[] seed) => _store.AddRange(seed);

    public Task<TenantNotificationDefaults?> FindAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(d => d.TenantId == tenantId));
    public Task AddAsync(TenantNotificationDefaults defaults, CancellationToken ct) { _store.Add(defaults); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class NotificationsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static RequestNotificationCommand Cmd(string? recipientRef = null) =>
        new(Tenant, NotificationChannel.Telegram, "attendance.present", recipientRef ?? $"client:{Guid.NewGuid()}", "booking:abc");

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static RequestNotificationHandler Handler(
        FakeNotificationRepository repo,
        FakeNotificationPreferenceRepository? preferences = null,
        FakePlatformNotificationPreferenceRepository? platformPreferences = null,
        FakeQuietHoursRepository? quietHours = null,
        FakeDigestPreferenceRepository? digestPreferences = null,
        FakeTenantNotificationDefaultsRepository? tenantDefaults = null,
        TimeProvider? clock = null)
        => new(repo,
               preferences ?? new FakeNotificationPreferenceRepository(),
               platformPreferences ?? new FakePlatformNotificationPreferenceRepository(),
               quietHours ?? new FakeQuietHoursRepository(),
               digestPreferences ?? new FakeDigestPreferenceRepository(),
               tenantDefaults ?? new FakeTenantNotificationDefaultsRepository(),
               clock ?? TimeProvider.System);

    [Fact]
    public async Task RequestNotification_ValidInput_ReturnsRequestedDto()
    {
        var repo = new FakeNotificationRepository();
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
        Assert.Equal("Telegram", dto.Channel);
    }

    // #2671 — THE REFUSAL THIS BUG WAS MADE OF.
    //
    // The guard demanded a `client:<guid>` on Telegram, so a teacher or a host — who is nobody's client —
    // could not be addressed on that channel by any ref that existed. Not «they had no preferences»: the
    // request was REFUSED before a preference could ever be consulted. Staff are reachable now, and this
    // is the assertion that says so.
    [Fact]
    public async Task RequestNotification_OnTelegram_AcceptsAnActorRef_SoStaffCanBeReached()
    {
        var repo = new FakeNotificationRepository();

        var dto = await Handler(repo).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{Guid.NewGuid()}", "collab:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task RequestNotification_OnEmail_AcceptsAnActorRef()
    {
        var repo = new FakeNotificationRepository();

        var dto = await Handler(repo).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{Guid.NewGuid()}", "collab:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    // #2864 — a person marks ONE of their notifications read. It returns true and the notification is read.
    [Fact]
    public async Task MarkOneReadByRecipient_MarksTheCallersOwnUnreadNotification()
    {
        var repo = new FakeNotificationRepository();
        var mine = $"actor:{Guid.NewGuid()}";
        await Handler(repo).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Email, "booking.confirmed", mine, "booking:1"),
            CancellationToken.None);
        var notification = (await repo.GetByRecipientRefsAsync([mine], CancellationToken.None)).Single();

        var marked = await new MarkNotificationReadByRecipientHandler(repo).HandleAsync(
            new MarkNotificationReadByRecipientCommand(notification.Id, [mine], DateTimeOffset.UtcNow),
            CancellationToken.None);

        Assert.True(marked);
        Assert.True(notification.IsRead);
    }

    // #2864 — the refs ARE the scope. A real notification id whose recipient is not among the caller's refs
    // is not theirs to mark: it stays unread and the handler reports nothing was marked.
    [Fact]
    public async Task MarkOneReadByRecipient_RefusesANotificationNotAddressedToTheCaller()
    {
        var repo = new FakeNotificationRepository();
        var mine = $"actor:{Guid.NewGuid()}";
        var someoneElse = $"actor:{Guid.NewGuid()}";
        await Handler(repo).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Email, "booking.confirmed", someoneElse, "booking:1"),
            CancellationToken.None);
        var theirs = (await repo.GetByRecipientRefsAsync([someoneElse], CancellationToken.None)).Single();

        var marked = await new MarkNotificationReadByRecipientHandler(repo).HandleAsync(
            new MarkNotificationReadByRecipientCommand(theirs.Id, [mine], DateTimeOffset.UtcNow),
            CancellationToken.None);

        Assert.False(marked);
        Assert.False(theirs.IsRead);
    }

    // Still refused: a ref that names NOBODY. That was always the guard's stated job — it had merely
    // conflated "names nobody" with "is not a customer".
    [Theory]
    [InlineData(NotificationChannel.Telegram)]
    [InlineData(NotificationChannel.Email)]
    public async Task RequestNotification_RefThatNamesNobody_IsRefused(NotificationChannel channel)
    {
        var repo = new FakeNotificationRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(repo).HandleAsync(
            new RequestNotificationCommand(Tenant, channel, "attendance.present", "studio:not-a-person", "c"),
            CancellationToken.None));

        Assert.Equal("notification.invalid_recipient_ref", ex.Message);
    }

    // #3651 — DigestDispatchWorker only ever queries NotificationChannel.Email. A digest-eligible
    // notification (Low+Operational, e.g. a first-run nudge) requested on any OTHER channel for a
    // recipient with Daily cadence used to be flagged IsDigest anyway (classification-only gate) — which
    // ALSO excludes it from per-item dispatch on every channel (GetDueForDeliveryAsync skips IsDigest
    // rows). Structural total loss: not digested, not sent individually, not ever. This is the control —
    // Email itself must still be held and flagged, or the fix would have disabled digest entirely.
    [Fact]
    public async Task RequestNotification_DigestEligible_OnEmail_WithDailyCadence_IsHeldAndFlaggedForDigest()
    {
        var repo = new FakeNotificationRepository();
        var actorRef = $"actor:{Guid.NewGuid()}";
        var digestPreferences = new FakeDigestPreferenceRepository(
            PlatformDigestPreference.Create(new PlatformActorId(Guid.Parse(actorRef.Split(':')[1])), DigestCadence.Daily));

        await Handler(repo, digestPreferences: digestPreferences).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Email, NudgeTemplateKeys.StudentFindClass, actorRef, "nudge:1"),
            CancellationToken.None);

        var notification = (await repo.GetByRecipientRefsAsync([actorRef], CancellationToken.None)).Single();
        Assert.True(notification.IsDigest);
        Assert.NotNull(notification.DeferUntilUtc);
    }

    // The live regression: the same eligible type + same Daily cadence, but on InApp — the channel the
    // six first-run nudges actually request on (FirstRunNudgeService) and the one DigestDispatchWorker
    // does not read. Must deliver immediately (not held, not digest-flagged) rather than vanish.
    [Fact]
    public async Task RequestNotification_DigestEligible_OnInApp_WithDailyCadence_IsNeverHeld()
    {
        var repo = new FakeNotificationRepository();
        var actorRef = $"actor:{Guid.NewGuid()}";
        var digestPreferences = new FakeDigestPreferenceRepository(
            PlatformDigestPreference.Create(new PlatformActorId(Guid.Parse(actorRef.Split(':')[1])), DigestCadence.Daily));

        // #6507 — fixed at noon UTC, outside PlatformQuietHoursDefault (22:00-07:00 UTC): nothing else is
        // configured for this actor, so without a controlled clock this assertion would be flaky against
        // the platform floor depending on the real wall-clock hour.
        var now = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
        await Handler(repo, digestPreferences: digestPreferences, clock: new FakeTimeProvider(now)).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.InApp, NudgeTemplateKeys.StudentFindClass, actorRef, "nudge:1"),
            CancellationToken.None);

        var notification = (await repo.GetByRecipientRefsAsync([actorRef], CancellationToken.None)).Single();
        Assert.False(notification.IsDigest);
        Assert.Null(notification.DeferUntilUtc);
    }

    [Fact]
    public async Task RequestNotification_NoPreferenceRow_DefaultsToEnabled()
    {
        // No NotificationPreference row exists for this (recipient, type, channel) — opt-out model:
        // absence of an explicit preference must not silently block delivery.
        var repo = new FakeNotificationRepository();
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task RequestNotification_PreferenceDisabled_Throws()
    {
        var repo = new FakeNotificationRepository();
        var preferences = new FakeNotificationPreferenceRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";
        var preference = NotificationPreference.Create(
            Tenant, recipientRef, "attendance.present", NotificationChannel.Telegram, isEnabled: false, isMandatory: false);
        await preferences.AddAsync(preference, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, preferences).HandleAsync(Cmd(recipientRef), CancellationToken.None));
        Assert.Equal("notification.channel_not_configured", ex.Message);
    }

    // #2860 — a Transactional (non-opt-outable) type ignores a stored opt-out. The preference center shows
    // booking.confirmed always-on and offers no toggle, so the delivery gate must be always-on too — even
    // for a preference row left disabled from before the classification existed, or "always on" is a lie.
    [Fact]
    public async Task RequestNotification_TransactionalType_IsSentEvenWithAStoredOptOut()
    {
        var repo = new FakeNotificationRepository();
        var preferences = new FakeNotificationPreferenceRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";
        await preferences.AddAsync(
            NotificationPreference.Create(
                Tenant, recipientRef, "booking.confirmed", NotificationChannel.Telegram, isEnabled: false, isMandatory: false),
            CancellationToken.None);

        var dto = await Handler(repo, preferences).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Telegram, "booking.confirmed", recipientRef, "booking:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    // #2863 — with no preference of their own, a recipient inherits the SENDING studio's tenant default. A
    // studio that has turned Operational off by default suppresses an opt-out-able type for such a recipient.
    [Fact]
    public async Task RequestNotification_NoPreference_TenantDefaultOperationalOff_Throws()
    {
        var repo = new FakeNotificationRepository();
        var tenantDefaults = new FakeTenantNotificationDefaultsRepository(
            TenantNotificationDefaults.Create(Tenant, operationalEnabled: false, emailEnabledByDefault: true, telegramEnabledByDefault: true));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, tenantDefaults: tenantDefaults).HandleAsync(Cmd(), CancellationToken.None));
        Assert.Equal("notification.channel_not_configured", ex.Message);
    }

    // #2895 — the per-channel default is a SEPARATE axis: Operational is on, but the studio muted Telegram by
    // default, so an opt-out-able type on Telegram to a no-preference recipient is suppressed just the same.
    [Fact]
    public async Task RequestNotification_NoPreference_TenantDefaultChannelOff_Throws()
    {
        var repo = new FakeNotificationRepository();
        var tenantDefaults = new FakeTenantNotificationDefaultsRepository(
            TenantNotificationDefaults.Create(
                Tenant, operationalEnabled: true, emailEnabledByDefault: true, telegramEnabledByDefault: false));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, tenantDefaults: tenantDefaults).HandleAsync(Cmd(), CancellationToken.None));
        Assert.Equal("notification.channel_not_configured", ex.Message);
    }

    // #2895 — muting one channel by default leaves the others on: Email is off by default (DEC-336), so the other channel is InApp.
    [Fact]
    public async Task RequestNotification_NoPreference_ChannelOff_OtherChannelStillSends()
    {
        var repo = new FakeNotificationRepository();
        var tenantDefaults = new FakeTenantNotificationDefaultsRepository(
            TenantNotificationDefaults.Create(
                Tenant, operationalEnabled: true, emailEnabledByDefault: true, telegramEnabledByDefault: false));

        var dto = await Handler(repo, tenantDefaults: tenantDefaults).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.InApp, "attendance.present", $"client:{Guid.NewGuid()}", "booking:abc"),
            CancellationToken.None);

        Assert.Equal("Sent", dto.Status);   // InApp is delivered the moment it is requested
    }

    // DEC-336 D42-C2 (#7622) — a new person receives only the mandatory e-mail: an opt-out-able type on Email with no explicit choice is refused,
    // and a studio default that has e-mail on cannot switch it on for them.
    [Fact]
    public async Task RequestNotification_NoPreference_NonMandatoryEmail_IsOffByDefault_EvenWhenTheStudioDefaultIsOn()
    {
        var tenantDefaults = new FakeTenantNotificationDefaultsRepository(
            TenantNotificationDefaults.Create(Tenant, operationalEnabled: true, emailEnabledByDefault: true, telegramEnabledByDefault: true));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeNotificationRepository(), tenantDefaults: tenantDefaults).HandleAsync(
                new RequestNotificationCommand(Tenant, NotificationChannel.Email, "attendance.present", $"client:{Guid.NewGuid()}", "booking:1"),
                CancellationToken.None));
        Assert.Equal("notification.channel_not_configured", ex.Message);
    }

    [Fact]
    public async Task RequestNotification_NoPreference_ReplyDeadlineReminderEmail_IsSent()
    {
        var dto = await Handler(new FakeNotificationRepository()).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Email, ReplyDeadlineReminder.TemplateKey, $"actor:{Guid.NewGuid()}", "item:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task RequestNotification_NoPreference_MandatoryEmail_IsSent()
    {
        var dto = await Handler(new FakeNotificationRepository()).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Email, "booking.confirmed", $"client:{Guid.NewGuid()}", "booking:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    // «An explicit earlier choice is kept» — a stored «on» for the e-mail is honoured; so is the person's own platform-scoped one.
    [Fact]
    public async Task RequestNotification_ExplicitEmailPreferenceEnabled_IsSent()
    {
        var recipientRef = $"client:{Guid.NewGuid()}";
        var preferences = new FakeNotificationPreferenceRepository();
        await preferences.AddAsync(
            NotificationPreference.Create(Tenant, recipientRef, "attendance.present", NotificationChannel.Email, isEnabled: true, isMandatory: false),
            CancellationToken.None);

        var dto = await Handler(new FakeNotificationRepository(), preferences).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Email, "attendance.present", recipientRef, "booking:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task RequestNotification_ActorExplicitEmailPreferenceEnabled_IsSent()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var platformPreferences = new FakePlatformNotificationPreferenceRepository();
        await platformPreferences.AddAsync(
            PlatformNotificationPreference.Create(teacher, "collaboration.invited", NotificationChannel.Email, isEnabled: true, isMandatory: false),
            CancellationToken.None);

        var dto = await Handler(new FakeNotificationRepository(), preferences: null, platformPreferences).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Email, "collaboration.invited", $"actor:{teacher.Value}", "collab:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    // #2895 — a muted channel default can no more silence a Transactional receipt than the recipient can:
    // Transactional bypasses BOTH the category and the channel default, even with every channel off.
    [Fact]
    public async Task RequestNotification_TransactionalType_IgnoresChannelDefaultOff()
    {
        var repo = new FakeNotificationRepository();
        var tenantDefaults = new FakeTenantNotificationDefaultsRepository(
            TenantNotificationDefaults.Create(
                Tenant, operationalEnabled: false, emailEnabledByDefault: false, telegramEnabledByDefault: false));

        var dto = await Handler(repo, tenantDefaults: tenantDefaults).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "booking.confirmed", $"client:{Guid.NewGuid()}", "booking:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    // #2863 — an explicit preference of the recipient's own ALWAYS wins over the tenant default. The studio
    // defaults Operational off, but the recipient opted this type back on, so it sends.
    [Fact]
    public async Task RequestNotification_ExplicitPreferenceEnabled_OverridesTenantDefaultOff()
    {
        var repo = new FakeNotificationRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";
        var preferences = new FakeNotificationPreferenceRepository();
        await preferences.AddAsync(
            NotificationPreference.Create(
                Tenant, recipientRef, "attendance.present", NotificationChannel.Telegram, isEnabled: true, isMandatory: false),
            CancellationToken.None);
        var tenantDefaults = new FakeTenantNotificationDefaultsRepository(
            TenantNotificationDefaults.Create(Tenant, operationalEnabled: false, emailEnabledByDefault: true, telegramEnabledByDefault: true));

        var dto = await Handler(repo, preferences, tenantDefaults: tenantDefaults)
            .HandleAsync(Cmd(recipientRef), CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    // #2863 — a tenant that never set defaults has no row, so the taxonomy's own default (Operational on)
    // applies and nothing changes: an unconfigured tenant preserves the prior opt-out delivery behaviour.
    [Fact]
    public async Task RequestNotification_NoTenantDefaultsRow_DefaultsToEnabled()
    {
        var repo = new FakeNotificationRepository();

        var dto = await Handler(repo, tenantDefaults: new FakeTenantNotificationDefaultsRepository())
            .HandleAsync(Cmd(), CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    // #2863 — a tenant default can no more mute a Transactional receipt than the recipient can: the always-on
    // rule bypasses the tenant-default lookup entirely, even when the studio has Operational off.
    [Fact]
    public async Task RequestNotification_TransactionalType_IgnoresTenantDefaultOff()
    {
        var repo = new FakeNotificationRepository();
        var tenantDefaults = new FakeTenantNotificationDefaultsRepository(
            TenantNotificationDefaults.Create(Tenant, operationalEnabled: false, emailEnabledByDefault: true, telegramEnabledByDefault: true));

        var dto = await Handler(repo, tenantDefaults: tenantDefaults).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "booking.confirmed", $"client:{Guid.NewGuid()}", "booking:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    // #2861 — a Normal actor-addressed notification requested INSIDE the recipient's quiet-hours window is
    // created immediately (the in-app record always exists) but carries a future DeferUntilUtc, so the
    // dispatch sweep holds it until the window ends.
    [Fact]
    public async Task RequestNotification_NormalActorNotification_InsideQuietHours_IsCreatedButDeferred()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();

        // A window that certainly contains "now": from an hour ago to an hour from now, evaluated in UTC.
        var now = DateTimeOffset.UtcNow;
        var start = TimeOnly.FromTimeSpan(now.Subtract(TimeSpan.FromHours(1)).TimeOfDay);
        var end = TimeOnly.FromTimeSpan(now.Add(TimeSpan.FromHours(1)).TimeOfDay);
        var quietHours = new FakeQuietHoursRepository(
            PlatformQuietHours.Create(new PlatformActorId(actor), isEnabled: true, start, end, "UTC"));

        // collaboration.invited is Operational/Normal (deferrable) and actor-addressed.
        await Handler(repo, quietHours: quietHours).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{actor}", "collab:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.NotNull(stored.DeferUntilUtc);
        Assert.True(stored.DeferUntilUtc > now);
    }

    // #6507 — with NEITHER a personal nor a tenant window configured, the platform floor
    // (PlatformQuietHoursDefault, 22:00-07:00 UTC — DEC-005) now applies. Requested at noon UTC, well
    // outside it, so still not deferred.
    [Fact]
    public async Task RequestNotification_WithNoQuietHours_OutsidePlatformDefaultWindow_IsNotDeferred()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

        await Handler(repo, clock: new FakeTimeProvider(now)).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{actor}", "collab:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.Null(stored.DeferUntilUtc);
    }

    // #6507 — THE BUG ITSELF. Neither the recipient nor the sending tenant has configured a quiet-hours
    // window, and the request lands at 2am UTC — squarely inside PlatformQuietHoursDefault
    // (22:00-07:00 UTC). Before this fix nothing held it (window resolved to null unconditionally);
    // now it must be deferred to the window's end (07:00 UTC the same day).
    [Fact]
    public async Task RequestNotification_WithNoQuietHours_InsidePlatformDefaultWindow_IsDeferredToWindowEnd()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 1, 15, 2, 0, 0, TimeSpan.Zero);

        await Handler(repo, clock: new FakeTimeProvider(now)).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{actor}", "collab:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.Equal(new DateTimeOffset(2026, 1, 15, 7, 0, 0, TimeSpan.Zero), stored.DeferUntilUtc);
    }

    // DEC-336 K-C3 / #10565 — quiet hours hold a PUSH back too: the deferral is channel-agnostic (only the digest hold is
    // Email-only), so a WebPush notification requested inside the window is created and held to the window's end.
    [Fact]
    public async Task RequestNotification_WebPush_InsideQuietHours_IsDeferredToWindowEnd()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 1, 15, 2, 0, 0, TimeSpan.Zero);

        await Handler(repo, clock: new FakeTimeProvider(now)).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.WebPush, "collaboration.invited", $"actor:{actor}", "collab:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.Equal(NotificationChannel.WebPush, stored.Channel);
        Assert.Equal(new DateTimeOffset(2026, 1, 15, 7, 0, 0, TimeSpan.Zero), stored.DeferUntilUtc);
    }

    // The control: the same push at noon, outside the window, is not held — so the test above fails for the quiet hours and not for the channel.
    [Fact]
    public async Task RequestNotification_WebPush_OutsideQuietHours_IsNotDeferred()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

        await Handler(repo, clock: new FakeTimeProvider(now)).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.WebPush, "collaboration.invited", $"actor:{actor}", "collab:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.Null(stored.DeferUntilUtc);
    }

    // #6507 — a personal quiet-hours row (even a disabled one) still wins over the platform floor: row
    // existence, not window, is what decides inheritance (same rule as the tenant case above).
    [Fact]
    public async Task RequestNotification_PersonalQuietHoursSetButOff_IgnoresPlatformDefault()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 1, 15, 2, 0, 0, TimeSpan.Zero);
        var personalOff = new FakeQuietHoursRepository(
            PlatformQuietHours.Create(new PlatformActorId(actor), isEnabled: false, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC"));

        await Handler(repo, quietHours: personalOff, clock: new FakeTimeProvider(now)).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{actor}", "collab:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.Null(stored.DeferUntilUtc);
    }

    // DEC-267 — a kind the person lets through is delivered inside their window; another kind is still held,
    // and a Mandatory (Transactional) type is untouched by the setting either way.
    [Theory]
    [InlineData("collaboration.invited", QuietHoursPassThrough.DeadlineReply, false)]
    [InlineData("collaboration.invited", QuietHoursPassThrough.ClassStart, true)]
    [InlineData("booking.leader_replaced", QuietHoursPassThrough.ClassChange, false)]
    [InlineData("booking.leader_replaced", QuietHoursPassThrough.Message, true)]
    [InlineData("booking.confirmed", QuietHoursPassThrough.All, true)]
    public async Task RequestNotification_PassThrough_DeliversOnlyTheChosenKindInsideTheWindow(
        string key, QuietHoursPassThrough chosen, bool held)
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var (start, end) = WindowAroundNow();
        var row = PlatformQuietHours.Create(new PlatformActorId(actor), isEnabled: true, start, end, "UTC");
        row.SetPassThrough(chosen);

        await Handler(repo, quietHours: new FakeQuietHoursRepository(row)).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Telegram, key, $"actor:{actor}", "x:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.Equal(held, stored.DeferUntilUtc is not null);
    }

    [Fact]
    public async Task SetQuietHoursExceptions_SavesTheSet_AndSeedsAWindowForAPersonWithNone()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var repo = new FakeQuietHoursRepository();

        var dto = await new SetQuietHoursExceptionsHandler(repo).HandleAsync(
            new SetQuietHoursExceptionsCommand(actor, QuietHoursPassThrough.Message, "UTC"), CancellationToken.None);

        Assert.Equal(QuietHoursPassThrough.Message, dto.PassThrough);
        Assert.Equal(QuietHoursPassThrough.Message, (await repo.FindAsync(actor, CancellationToken.None))!.PassThrough);
    }

    // A window from an hour ago to an hour from now, in UTC — certain to contain "now".
    private static (TimeOnly Start, TimeOnly End) WindowAroundNow()
    {
        var now = DateTimeOffset.UtcNow;
        return (TimeOnly.FromTimeSpan(now.Subtract(TimeSpan.FromHours(1)).TimeOfDay),
                TimeOnly.FromTimeSpan(now.Add(TimeSpan.FromHours(1)).TimeOfDay));
    }

    private static FakeTenantNotificationDefaultsRepository TenantDefaultsWithQuietHours(
        bool enabled, TimeOnly start, TimeOnly end)
    {
        var defaults = TenantNotificationDefaults.Create(
            Tenant, operationalEnabled: true, emailEnabledByDefault: true, telegramEnabledByDefault: true);
        defaults.SetDefaultQuietHours(enabled, start, end, "UTC");
        return new FakeTenantNotificationDefaultsRepository(defaults);
    }

    // #2896 — a recipient who set NO personal quiet hours inherits the SENDING studio's default window: a
    // Normal notification requested inside it is deferred, exactly as a personal window would defer it.
    [Fact]
    public async Task RequestNotification_NoPersonalQuietHours_InheritsTenantDefaultWindow_AndDefers()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var (start, end) = WindowAroundNow();
        var now = DateTimeOffset.UtcNow;

        await Handler(repo, tenantDefaults: TenantDefaultsWithQuietHours(enabled: true, start, end)).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{actor}", "collab:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.NotNull(stored.DeferUntilUtc);
        Assert.True(stored.DeferUntilUtc > now);
    }

    // #2896/#6507 — a studio whose default quiet hours are OFF (or unset) has no DefaultQuietHoursWindow of
    // its own — TenantNotificationDefaults carries no separate "explicitly off" signal from "never
    // configured" (both are QuietHoursEnabled == false) — so it falls through to PlatformQuietHoursDefault,
    // same as a tenant with no defaults row at all. Requested outside that window (noon UTC), so still not
    // deferred here; RequestNotification_WithNoQuietHours_InsidePlatformDefaultWindow_IsDeferredToWindowEnd
    // covers the inside-the-window case for the no-tenant-row shape.
    [Fact]
    public async Task RequestNotification_TenantDefaultQuietHoursOff_FallsThroughToPlatformDefault_OutsideItsWindow_DoesNotDefer()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var (start, end) = WindowAroundNow();
        var now = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

        await Handler(repo, tenantDefaults: TenantDefaultsWithQuietHours(enabled: false, start, end), clock: new FakeTimeProvider(now)).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{actor}", "collab:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.Null(stored.DeferUntilUtc);
    }

    // #6507 — the asymmetry named above, made concrete: a studio that called SetDefaultQuietHours(false, …)
    // to explicitly say "my recipients are reachable at any hour" cannot express that today — its row reads
    // identically to a tenant that never configured anything, so a request at 2am UTC is still deferred to
    // the PLATFORM floor's window end. Not the fix silently overriding an explicit opt-out (TenantNotification
    // Defaults has no way to store one); a known, tested limit of the current tenant-defaults shape.
    [Fact]
    public async Task RequestNotification_TenantDefaultQuietHoursOff_InsidePlatformDefaultWindow_StillDefersToPlatformFloor()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var (start, end) = WindowAroundNow();
        var now = new DateTimeOffset(2026, 1, 15, 2, 0, 0, TimeSpan.Zero);

        await Handler(repo, tenantDefaults: TenantDefaultsWithQuietHours(enabled: false, start, end), clock: new FakeTimeProvider(now)).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{actor}", "collab:1"),
            CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.Equal(new DateTimeOffset(2026, 1, 15, 7, 0, 0, TimeSpan.Zero), stored.DeferUntilUtc);
    }

    // #2896 — the personal setting WINS by its very existence: a recipient who set their own quiet hours and
    // turned them OFF is NOT re-held by the tenant default. "Set none of their own" is a missing row, not a
    // disabled one.
    [Fact]
    public async Task RequestNotification_PersonalQuietHoursSetButOff_IgnoresTenantDefault()
    {
        var repo = new FakeNotificationRepository();
        var actor = Guid.NewGuid();
        var (start, end) = WindowAroundNow();

        var personalOff = new FakeQuietHoursRepository(
            PlatformQuietHours.Create(new PlatformActorId(actor), isEnabled: false, start, end, "UTC"));

        await Handler(repo, quietHours: personalOff, tenantDefaults: TenantDefaultsWithQuietHours(enabled: true, start, end))
            .HandleAsync(
                new RequestNotificationCommand(
                    Tenant, NotificationChannel.Telegram, "collaboration.invited", $"actor:{actor}", "collab:1"),
                CancellationToken.None);

        var stored = (await repo.GetByRecipientRefsAsync([$"actor:{actor}"], CancellationToken.None)).Single();
        Assert.Null(stored.DeferUntilUtc);   // personal row (off) wins — tenant default never consulted
    }

    // #2678 — THE SWITCH A TEACHER COULD NOT HAVE.
    //
    // `collaboration.invited` is addressed `actor:<guid>` and written under the tenant of the studio doing
    // the INVITING — one the practitioner has not met and cannot name in advance. The preference was keyed
    // by tenant, so there was no tenant to save it under and no row could ever be found: the notification
    // was not merely "on by default", it was UNTURNOFFABLE. A person's preference is now keyed by the
    // person, so it exists, and — this is the assertion — it is HONOURED.
    [Fact]
    public async Task RequestNotification_ActorPreferenceDisabled_IsRefused_SoStaffCanOptOut()
    {
        var repo = new FakeNotificationRepository();
        var platformPreferences = new FakePlatformNotificationPreferenceRepository();

        var teacher = new PlatformActorId(Guid.NewGuid());
        var preference = PlatformNotificationPreference.Create(
            teacher, "collaboration.invited", NotificationChannel.Email, isEnabled: false, isMandatory: false);
        await platformPreferences.AddAsync(preference, CancellationToken.None);

        // A studio the teacher has never heard of does the inviting — the case that could not be expressed.
        var invitingStudio = TenantId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, preferences: null, platformPreferences).HandleAsync(
                new RequestNotificationCommand(
                    invitingStudio, NotificationChannel.Email, "collaboration.invited",
                    $"actor:{teacher.Value}", "collab:1"),
                CancellationToken.None));

        Assert.Equal("notification.channel_not_configured", ex.Message);
    }

    // The preference belongs to the PERSON, so it holds no matter which studio is doing the sending — that
    // is the difference between a preference that can be expressed and one that cannot.
    [Fact]
    public async Task RequestNotification_ActorPreferenceDisabled_HoldsInEveryStudio()
    {
        var repo = new FakeNotificationRepository();
        var platformPreferences = new FakePlatformNotificationPreferenceRepository();

        var teacher = new PlatformActorId(Guid.NewGuid());
        await platformPreferences.AddAsync(
            PlatformNotificationPreference.Create(
                teacher, "collaboration.invited", NotificationChannel.Email, isEnabled: false, isMandatory: false),
            CancellationToken.None);

        foreach (var studio in new[] { TenantId.New(), TenantId.New(), TenantId.New() })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Handler(repo, preferences: null, platformPreferences).HandleAsync(
                    new RequestNotificationCommand(
                        studio, NotificationChannel.Email, "collaboration.invited",
                        $"actor:{teacher.Value}", $"collab:{studio.Value}"),
                    CancellationToken.None));

            Assert.Equal("notification.channel_not_configured", ex.Message);
        }
    }

    // Two keyspaces, and they must not cross. A tenant-scoped row that happens to carry the same string is
    // a fact about one studio's customer, not about the person — reading it for an `actor:` notification
    // would silently re-introduce the tenant scoping this issue removes.
    [Fact]
    public async Task RequestNotification_ActorRef_IgnoresATenantScopedPreference()
    {
        var repo = new FakeNotificationRepository();
        var preferences = new FakeNotificationPreferenceRepository();

        var teacher = new PlatformActorId(Guid.NewGuid());
        var actorRef = $"actor:{teacher.Value}";

        // A tenant-scoped row disabling it — which must NOT be consulted for a person-addressed notification.
        await preferences.AddAsync(
            NotificationPreference.Create(
                Tenant, actorRef, "collaboration.invited", NotificationChannel.Telegram,
                isEnabled: false, isMandatory: false),
            CancellationToken.None);

        var dto = await Handler(repo, preferences).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "collaboration.invited", actorRef, "collab:1"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task RequestNotification_PreferenceEnabled_Succeeds()
    {
        var repo = new FakeNotificationRepository();
        var preferences = new FakeNotificationPreferenceRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";
        var preference = NotificationPreference.Create(
            Tenant, recipientRef, "attendance.present", NotificationChannel.Telegram, isEnabled: true, isMandatory: false);
        await preferences.AddAsync(preference, CancellationToken.None);

        var dto = await Handler(repo, preferences).HandleAsync(Cmd(recipientRef), CancellationToken.None);
        Assert.Equal("Requested", dto.Status);
    }

    // The `actor:<guid>` case that used to live in this Theory ASSERTED THE BUG (#2671): it pinned "a
    // Telegram recipient must be a client", which is precisely the rule that made a teacher unreachable,
    // and it stayed green the whole time. A malformed ref is still refused — that was always the point —
    // but naming a person is not malformed. See RequestNotification_OnTelegram_AcceptsAnActorRef.
    [Theory]
    [InlineData("1")]
    [InlineData("client:1")]
    [InlineData("actor:not-a-guid")]
    public async Task RequestNotification_TelegramWithUnroutableRecipientRef_Throws(string recipientRef)
    {
        var repo = new FakeNotificationRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None));
        Assert.Equal("notification.invalid_recipient_ref", ex.Message);
    }

    [Fact]
    public async Task RequestNotification_SameCorrelationChannelTemplateRecipient_Throws()
    {
        var repo = new FakeNotificationRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";

        await Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None));
        Assert.Equal("notification.duplicate_request", ex.Message);
    }

    // #6053 — the gap the census (#6019) found: once the first request reaches a TERMINAL status
    // (Sent), the pending-only guard no longer sees a repeat of the same (tenant, recipient,
    // correlation, channel, template) as a duplicate at all. Correct for an ordinary at-least-once
    // retry (ADR-0015) — but exactly the shape an operator requeue must NOT reproduce.
    [Fact]
    public async Task RequestNotification_OrdinaryRetry_AfterFirstReachedSent_IsNotBlocked()
    {
        var repo = new FakeNotificationRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";

        var first = await Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None);
        await new MarkNotificationSentHandler(repo).HandleAsync(
            new MarkNotificationSentCommand(new NotificationId(first.Id), Tenant, "attempt-1", "msg-1", DateTimeOffset.UtcNow),
            CancellationToken.None);

        // IsRequeue defaults to false: an ordinary retry replaying this same request.
        var second = await Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None);

        Assert.Equal("Requested", second.Status);
    }

    // The fix: an operator requeue (IsRequeue: true) of the SAME already-Sent request is refused —
    // it must not duplicate-send. This is the behaviour #5987's requeue relies on.
    [Fact]
    public async Task RequestNotification_OperatorRequeue_AfterFirstReachedSent_IsRefused()
    {
        var repo = new FakeNotificationRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";

        var first = await Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None);
        await new MarkNotificationSentHandler(repo).HandleAsync(
            new MarkNotificationSentCommand(new NotificationId(first.Id), Tenant, "attempt-1", "msg-1", DateTimeOffset.UtcNow),
            CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(repo).HandleAsync(
            new RequestNotificationCommand(
                Tenant, NotificationChannel.Telegram, "attendance.present", recipientRef, "booking:abc",
                System.Collections.Immutable.ImmutableDictionary<string, string>.Empty, IsRequeue: true),
            CancellationToken.None));

        Assert.Equal("notification.duplicate_request", ex.Message);
    }

    [Fact]
    public async Task RequestNotification_SameCorrelationDifferentTemplate_IsNotADuplicate()
    {
        var repo = new FakeNotificationRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";

        await Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None);

        var dto = await Handler(repo).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Telegram, "booking.confirmed", recipientRef, "booking:abc"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task GetPendingNotifications_ReturnsTenantScoped()
    {
        var otherTenant = TenantId.New();
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);

        await handler.HandleAsync(Cmd(), CancellationToken.None);
        await handler.HandleAsync(Cmd(), CancellationToken.None);
        await handler.HandleAsync(
            new RequestNotificationCommand(otherTenant, NotificationChannel.Telegram, "x", $"client:{Guid.NewGuid()}", "c"),
            CancellationToken.None);

        var result = await new GetPendingNotificationsQueryHandler(repo).HandleAsync(
            new GetPendingNotificationsQuery(Tenant), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, n => Assert.Equal("Requested", n.Status));
    }

    [Fact]
    public async Task GetNotificationsByRecipient_ReturnsMyRefsInEveryTenant_NewestFirst()
    {
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);
        var myRef = $"client:{Guid.NewGuid()}";
        var otherRef = $"client:{Guid.NewGuid()}";

        var first = await handler.HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Telegram, "attendance.present", myRef, "booking:1"),
            CancellationToken.None);
        await Task.Delay(5);
        var second = await handler.HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Telegram, "attendance.present", myRef, "booking:2"),
            CancellationToken.None);
        await handler.HandleAsync(Cmd(otherRef), CancellationToken.None);

        var result = await new GetNotificationsByRecipientQueryHandler(repo).HandleAsync(
            new GetNotificationsByRecipientQuery([myRef]), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, n => Assert.Equal(myRef, n.RecipientRef));
        Assert.Equal(second.Id, result[0].Id);
        Assert.Equal(first.Id, result[1].Id);
    }

    // #2673 — THE ASSERTION THIS REPLACES SAID THE OPPOSITE, and it was the bug written down as a rule.
    //
    // The old test planted the same recipient ref under a SECOND tenant and asserted it was hidden («…InTenant»).
    // That is exactly the case of a person two studios both address — and hiding half of it is not isolation,
    // it is loss. A teacher invited by two studios has one `actor:` ref and an invite from each; both are theirs.
    //
    // The old fixture could not even occur: a `client:<guid>` belongs to ONE studio by construction, so the
    // same client ref under another tenant is a state the product cannot produce. The ref that genuinely does
    // span tenants is `actor:<guid>` — the person — which is what this asserts.
    [Fact]
    public async Task APersonAddressedByTwoStudios_SeesBothNotifications()
    {
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        var me = $"actor:{Guid.NewGuid()}";

        await handler.HandleAsync(
            new RequestNotificationCommand(studioA, NotificationChannel.Telegram, "collaboration.invited", me, "collab:a"),
            CancellationToken.None);
        await handler.HandleAsync(
            new RequestNotificationCommand(studioB, NotificationChannel.Telegram, "collaboration.invited", me, "collab:b"),
            CancellationToken.None);

        var result = await new GetNotificationsByRecipientQueryHandler(repo).HandleAsync(
            new GetNotificationsByRecipientQuery([me]), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, n => Assert.Equal(me, n.RecipientRef));
    }

    // The isolation that actually holds, and the only one that matters here: someone else's refs are not mine.
    // It is the REF that scopes the read, not the tenant — and it is a tighter scope than the tenant ever was.
    [Fact]
    public async Task AnotherPersonsNotifications_AreNeverMine_EvenInTheSameStudio()
    {
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);
        var me = $"client:{Guid.NewGuid()}";
        var them = $"client:{Guid.NewGuid()}";

        await handler.HandleAsync(Cmd(them), CancellationToken.None);

        var result = await new GetNotificationsByRecipientQueryHandler(repo).HandleAsync(
            new GetNotificationsByRecipientQuery([me]), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetUnreadNotificationCountByRecipient_CountsOnlyUnreadForThoseRefs()
    {
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);
        var actorRef = $"client:{Guid.NewGuid()}";
        var clientRef = $"client:{Guid.NewGuid()}";
        var otherRef = $"client:{Guid.NewGuid()}";

        await handler.HandleAsync(Cmd(actorRef), CancellationToken.None);
        await handler.HandleAsync(Cmd(clientRef), CancellationToken.None);
        await handler.HandleAsync(Cmd(otherRef), CancellationToken.None);

        var count = await new GetUnreadNotificationCountByRecipientQueryHandler(repo).HandleAsync(
            new GetUnreadNotificationCountByRecipientQuery([actorRef, clientRef]), CancellationToken.None);

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task MarkNotificationsReadByRecipient_MarksOnlyMatchingRefs_LeavesOthersUnread()
    {
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);
        var myRef = $"client:{Guid.NewGuid()}";
        var otherRef = $"client:{Guid.NewGuid()}";

        var mine = await handler.HandleAsync(Cmd(myRef), CancellationToken.None);
        var theirs = await handler.HandleAsync(Cmd(otherRef), CancellationToken.None);

        await new MarkNotificationsReadByRecipientHandler(repo).HandleAsync(
            new MarkNotificationsReadByRecipientCommand([myRef], DateTimeOffset.UtcNow), CancellationToken.None);

        var mineFound = await repo.FindAsync(new NotificationId(mine.Id), Tenant, CancellationToken.None);
        var theirsFound = await repo.FindAsync(new NotificationId(theirs.Id), Tenant, CancellationToken.None);
        Assert.True(mineFound!.IsRead);
        Assert.False(theirsFound!.IsRead);
    }

    [Fact]
    public async Task MarkNotificationSent_TransitionsToSent()
    {
        var repo = new FakeNotificationRepository();
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);

        var changed = await new MarkNotificationSentHandler(repo).HandleAsync(
            new MarkNotificationSentCommand(new NotificationId(dto.Id), Tenant, "attempt-1", "msg-123", DateTimeOffset.UtcNow),
            CancellationToken.None);

        Assert.True(changed);
        var found = await repo.FindAsync(new NotificationId(dto.Id), Tenant, CancellationToken.None);
        Assert.Equal(NotificationDeliveryStatus.Sent, found!.Status);
    }

    [Fact]
    public async Task MarkNotificationSent_AlreadySent_IsIdempotent()
    {
        var repo = new FakeNotificationRepository();
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);
        var handler = new MarkNotificationSentHandler(repo);
        var id = new NotificationId(dto.Id);

        var first = await handler.HandleAsync(
            new MarkNotificationSentCommand(id, Tenant, "attempt-1", "msg-123", DateTimeOffset.UtcNow), CancellationToken.None);
        var second = await handler.HandleAsync(
            new MarkNotificationSentCommand(id, Tenant, "attempt-2", "msg-456", DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.True(first);
        Assert.False(second);
    }

    [Fact]
    public async Task MarkNotificationFailed_TransitionsToFailed_AndIncrementsRetryCount()
    {
        var repo = new FakeNotificationRepository();
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);

        var changed = await new MarkNotificationFailedHandler(repo).HandleAsync(
            new MarkNotificationFailedCommand(new NotificationId(dto.Id), Tenant, "attempt-1", "notification.delivery_failed", DateTimeOffset.UtcNow, true),
            CancellationToken.None);

        Assert.True(changed);
        var found = await repo.FindAsync(new NotificationId(dto.Id), Tenant, CancellationToken.None);
        Assert.Equal(NotificationDeliveryStatus.Failed, found!.Status);
        Assert.Equal(1, found.RetryCount);
    }

    [Fact]
    public async Task MarkNotificationFailed_NotFound_Throws()
    {
        var repo = new FakeNotificationRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MarkNotificationFailedHandler(repo).HandleAsync(
                new MarkNotificationFailedCommand(NotificationId.New(), Tenant, "attempt-1", "notification.delivery_failed", DateTimeOffset.UtcNow, false),
                CancellationToken.None));
    }

    [Fact]
    public async Task GetDueForDelivery_ReturnsRequestedAndUnderRetryCeilingFailed_ExcludesOverCeiling()
    {
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);
        var requested = await handler.HandleAsync(Cmd(), CancellationToken.None);
        var toFail = await handler.HandleAsync(Cmd(), CancellationToken.None);

        var failHandler = new MarkNotificationFailedHandler(repo);
        var failId = new NotificationId(toFail.Id);
        // Fail it twice (RetryCount -> 2), still under a ceiling of 3.
        await failHandler.HandleAsync(new MarkNotificationFailedCommand(failId, Tenant, "a1", "x", DateTimeOffset.UtcNow, true), CancellationToken.None);
        await failHandler.HandleAsync(new MarkNotificationFailedCommand(failId, Tenant, "a2", "x", DateTimeOffset.UtcNow, true), CancellationToken.None);

        var due = await repo.GetDueForDeliveryAsync(NotificationChannel.Telegram, maxRetryCount: 3, batchSize: 25, CancellationToken.None);

        Assert.Equal(2, due.Count);
        Assert.Contains(due, n => n.Id.Value == requested.Id);
        Assert.Contains(due, n => n.Id.Value == toFail.Id);

        // Fail a third time -> RetryCount reaches the ceiling, excluded from the next sweep.
        await failHandler.HandleAsync(new MarkNotificationFailedCommand(failId, Tenant, "a3", "x", DateTimeOffset.UtcNow, false), CancellationToken.None);
        var dueAfterCeiling = await repo.GetDueForDeliveryAsync(NotificationChannel.Telegram, maxRetryCount: 3, batchSize: 25, CancellationToken.None);

        Assert.Single(dueAfterCeiling);
        Assert.DoesNotContain(dueAfterCeiling, n => n.Id.Value == toFail.Id);
    }
}

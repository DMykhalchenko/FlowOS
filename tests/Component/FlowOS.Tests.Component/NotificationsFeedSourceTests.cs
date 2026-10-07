using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #2514 — «Повідомлення», the folded /admin/notifications screen. The source must hand the drum rows that
// name a human, say their delivery state in words, and carry every status (status is what places them).
public sealed class NotificationsFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset From = To.AddDays(-90);

    [Fact]
    public async Task GetAsync_NamesTheRecipient_NeverARawTypedRef()
    {
        var source = Source(View("client:8f3a", "Daria Koval", "Requested"));

        var item = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None));

        // A row that reads "client:8f3a…" names nobody.
        Assert.Equal("Daria Koval", item.StudioName);
        Assert.DoesNotContain("client:", item.StudioName);
    }

    // #2835 — an unresolvable recipient (a deleted client, or an actor whose profile is gone) shows a GENERIC
    // label, NEVER the raw typed ref: §8 forbids a raw GUID reaching the UI, and "actor:<guid>" is exactly
    // that. (Supersedes the old "keeps its raw ref" behaviour — a technical string is still a §8 violation.)
    [Fact]
    public async Task GetAsync_AnUnresolvableRecipient_ShowsAGenericLabel_NeverTheRawRef()
    {
        var source = Source(View("actor:1234", displayName: null, "Requested"));

        var name = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None)).StudioName;
        Assert.DoesNotContain("actor:", name);
        Assert.DoesNotContain("1234", name);
        Assert.False(string.IsNullOrWhiteSpace(name));
    }

    // #2835 — a DISPATCHED template key (collaboration.invited) renders its human label, never the raw dotted
    // key. It lives in the shared Notifications.Type.* vocabulary, not the admin send-form table — the cell
    // used to look only at the latter and so leaked the raw key for exactly the notifications people receive.
    [Fact]
    public async Task GetAsync_ADispatchedTemplateKey_RendersItsLabel_NeverTheRawKey()
    {
        var source = Source(new TenantNotificationView(
            Guid.NewGuid(), NotificationChannel.Email.ToString(), "collaboration.invited",
            "actor:1234", "Ruslan T.", "Requested", DateTimeOffset.UtcNow.AddDays(-1)));

        var title = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None)).Title;
        Assert.DoesNotContain("collaboration.invited", title);
        Assert.False(string.IsNullOrWhiteSpace(title));
    }

    // #3383 — attendance.class.closed (ClassClosedNotificationAdapter, Email channel, actor:<id> recipient)
    // is a dispatched key like collaboration.invited above, but it was missing from the shared vocabulary
    // and fell through to the generic title on every participant's inbox row. Regression-guards the mapping.
    [Fact]
    public async Task GetAsync_ClassClosedTemplateKey_RendersItsLabel_NeverTheRawKeyOrGenericTitle()
    {
        var source = Source(new TenantNotificationView(
            Guid.NewGuid(), NotificationChannel.Email.ToString(), "attendance.class.closed",
            "actor:1234", "Ruslan T.", "Requested", DateTimeOffset.UtcNow.AddDays(-1)));

        var title = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None)).Title;
        Assert.DoesNotContain("attendance.class.closed", title);
        Assert.NotEqual("Notification", title);
        Assert.False(string.IsNullOrWhiteSpace(title));
    }

    // #2835 — a key in NEITHER table degrades to a generic title, still never a raw dotted key.
    [Fact]
    public async Task GetAsync_AnUnknownTemplateKey_DegradesToAGenericTitle_NeverTheRawKey()
    {
        var source = Source(new TenantNotificationView(
            Guid.NewGuid(), NotificationChannel.Telegram.ToString(), "some.unregistered.key",
            "client:1", "Daria Koval", "Requested", DateTimeOffset.UtcNow.AddDays(-1)));

        var title = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None)).Title;
        Assert.DoesNotContain("some.unregistered.key", title);
        Assert.False(string.IsNullOrWhiteSpace(title));
    }

    [Fact]
    public async Task GetAsync_LocalizesTheStatus_NeverTheRawEnumName()
    {
        var source = Source(View("client:1", "Daria Koval", "Failed"));

        var item = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None));

        Assert.Contains("Failed", item.Location);  // the localized word, from the real resource set
        Assert.Contains("Telegram", item.Location); // …and the channel it went out on
    }

    // Status is not decoration: it is what places the row on the axis. Filtering it out of the source would
    // throw away the fact the cell is built on — the same reason PaymentsFeedSource must not filter (#2479).
    [Fact]
    public async Task GetAsync_CarriesEveryStatus_NotJustRequested()
    {
        var source = Source(
            View("client:1", "Daria Koval", "Requested"),
            View("client:2", "Oleh P.", "Sent"),
            View("client:3", "Iryna L.", "Failed"));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal(3, items.Count);
        Assert.Single(items.OfType<NotificationFeedItem>(), i => i.IsRequested);
    }

    [Fact]
    public async Task GetAsync_EmptyWindow_IsEmpty_NotAnError()
        => Assert.Empty(await Source().GetAsync(TenantId, From, To, CancellationToken.None));

    // #5698 — a face present/absent pair: the row's subject is WHO the notification was for.
    [Fact]
    public async Task GetAsync_ARecipientWithAFace_CarriesItOnTheRow()
    {
        var actorId = Guid.NewGuid();
        var view = View("actor:x", "Ruslan T.", "Requested", recipientActorId: actorId);
        var source = Source(new Dictionary<Guid, string> { [actorId] = "media/ruslan.jpg" }, view);

        var item = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None));

        Assert.Equal("media/ruslan.jpg", item.InstructorPhotoUrl);
    }

    [Fact]
    public async Task GetAsync_AnUnresolvableRecipient_HasNoFace()
    {
        var view = View("client:1", "Daria Koval", "Requested", recipientActorId: null);

        var item = Assert.Single(await Source(view).GetAsync(TenantId, From, To, CancellationToken.None));

        Assert.Null(item.InstructorPhotoUrl);
    }

    private static TenantNotificationView View(string recipientRef, string? displayName, string status, Guid? recipientActorId = null) =>
        new(Guid.NewGuid(), NotificationChannel.Telegram.ToString(), "telegram.booking.confirmed",
            recipientRef, displayName, status, DateTimeOffset.UtcNow.AddDays(-1), recipientActorId);

    private static NotificationsFeedSource Source(params TenantNotificationView[] views) => Source(faces: null, views);

    private static NotificationsFeedSource Source(IReadOnlyDictionary<Guid, string>? faces, params TenantNotificationView[] views) =>
        new(new FakeNotificationsAdminClient(views), Localizer<PublicResource>(), Localizer<SharedResource>(),
            new NotificationLabelResolver(Localizer<SharedResource>(), Localizer<AdminResource>()),
            new FakePersonAvatarClient(faces));

    private static IStringLocalizer<T> Localizer<T>()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<T>(factory);
    }

    private sealed class FakeNotificationsAdminClient : INotificationsAdminClient
    {
        public Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPlatformPreferencesAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success((IReadOnlyList<NotificationPreferenceDto>)[]));

        public Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPlatformPreferenceAsync(Guid actorId, string notificationType, NotificationChannel channel, bool isEnabled, CancellationToken ct)
            => throw new NotSupportedException();

        private readonly IReadOnlyList<TenantNotificationView> _views;
        public FakeNotificationsAdminClient(IReadOnlyList<TenantNotificationView> views) => _views = views;

        public Task<IReadOnlyList<TenantNotificationView>> GetInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult(_views);

        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(Guid tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<NotificationsAdminResult<NotificationDto>> RequestAsync(Guid tenantId, NotificationRequestInput input, CancellationToken ct) => throw new NotSupportedException();
        public Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(Guid tenantId, string recipientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(Guid tenantId, string recipientId, string notificationType, NotificationChannel channel, bool isEnabled, CancellationToken ct) => throw new NotSupportedException();
        public Task<NotificationsAdminResult<int>> GetUnreadCountAsync(Guid tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<NotificationsAdminResult<bool>> MarkAllReadAsync(Guid tenantId, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, string>> GetStudioLogoRefsAsync(IReadOnlyCollection<Guid> tenantIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());

        public Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> GetTenantDefaultsAsync(Guid tenantId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<TenantNotificationDefaultsDto>.Success(TenantNotificationDefaultsDto.Default));

        public Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultsAsync(Guid tenantId, bool operationalEnabled, bool emailEnabledByDefault, bool telegramEnabledByDefault, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<TenantNotificationDefaultsDto>.Success(TenantNotificationDefaultsDto.Default with { OperationalEnabled = operationalEnabled, EmailEnabledByDefault = emailEnabledByDefault, TelegramEnabledByDefault = telegramEnabledByDefault }));

        public Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultQuietHoursAsync(Guid tenantId, bool enabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<TenantNotificationDefaultsDto>.Success(TenantNotificationDefaultsDto.Default with { QuietHoursEnabled = enabled, QuietHoursStart = start, QuietHoursEnd = end, QuietHoursTimeZoneId = timeZoneId }));
        public Task<NotificationsAdminResult<QuietHoursDto>> GetQuietHoursAsync(Guid actorId, string fallbackTimeZoneId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<QuietHoursDto>.Success(QuietHoursDto.Disabled(fallbackTimeZoneId)));
        public Task<NotificationsAdminResult<QuietHoursDto>> SetQuietHoursAsync(Guid actorId, bool isEnabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<QuietHoursDto>.Success(new QuietHoursDto(isEnabled, start, end, timeZoneId)));
        public Task<NotificationsAdminResult<DigestPreferenceDto>> GetDigestCadenceAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<DigestPreferenceDto>.Success(DigestPreferenceDto.Default()));
        public Task<NotificationsAdminResult<DigestPreferenceDto>> SetDigestCadenceAsync(Guid actorId, FlowOS.Modules.Notifications.Domain.ValueObjects.DigestCadence cadence, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<DigestPreferenceDto>.Success(new DigestPreferenceDto(cadence)));
    }
}

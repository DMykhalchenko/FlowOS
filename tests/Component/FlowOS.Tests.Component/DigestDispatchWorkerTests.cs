using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.Letter;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #2862 — the batching itself: N digest-flagged notifications compose into ONE message that itemizes every
// one of them. This is the behaviour that makes it a digest rather than delayed individual sends.
public sealed class DigestDispatchWorkerTests
{
    [Fact]
    public void ComposeDigest_ItemizesEveryNotificationIntoOneMessage()
    {
        var tenant = TenantId.New();
        var items = new[]
        {
            Digest(tenant, "booking.confirmed"),
            Digest(tenant, "collaboration.invited"),
            Digest(tenant, "telegram.waitlist.promoted"),
        };

        // #4124 — ComposeDigest now takes items ALREADY RESOLVED, because the caller resolves once and
        // hands the same pairs to the plain-text and HTML halves. Resolving in here as well re-ran the
        // resolver over every item on every tick, duplicating its missing-parameter warnings.
        var templates = new FakeTemplates();
        var resolved = items
            .Select(n =>
            {
                var (itemSubject, itemBody) = templates.Resolve(n.TemplateKey);
                return new EmailLetterDigestItem(n.TemplateKey, itemSubject, itemBody);
            })
            .ToArray();

        var (subject, body) = DigestDispatchWorker.ComposeDigest(resolved, new FakeLocalizer());

        // One subject for the whole digest, not one per item.
        Assert.Equal("Notifications.Digest.Subject", subject);
        // Every item is present in the single body.
        Assert.Contains("Subj-booking.confirmed", body);
        Assert.Contains("Subj-collaboration.invited", body);
        Assert.Contains("Subj-telegram.waitlist.promoted", body);
        // The header names how many were batched.
        Assert.Contains("3", body);
    }

    // DEC-366 — a digest may hold requests with no studio (a teacher's own class). The Mark commands carry a nullable tenant now; the group is sent
    // and each row is marked Sent under its own tenant, null or not. The tenanted row beside it is the control: it is marked the same way.
    [Fact]
    public async Task ADigestHoldingARequestWithNoStudio_IsSent_AndEveryRowIsMarkedSent()
    {
        var items = new[] { Digest(null, "attendance.class.closed"), Digest(TenantId.New(), "booking.confirmed") };

        await RunAsync(items, new FakeSender(ok: true));

        Assert.All(items, n => Assert.Equal(NotificationDeliveryStatus.Sent, n.Status));
        Assert.Null(items[0].TenantIdOrNull);
        Assert.NotNull(items[1].TenantIdOrNull);
    }

    // #4133 — the outcome recording, which until now lived in branches no test could reach.
    //
    // HALF A: SmtpEmailSender throws InvalidOperationException for a PERMANENT failure (a malformed
    // address, a mailbox the server refuses). That throw escaped SendDigestAsync before either mark ran,
    // so every row in the group stayed Requested — and the due-query selects exactly Requested, so the
    // same rows came back on the very next tick, forever, with RetryCount never moving because only
    // MarkFailed increments it. One failed send and one LogError per tick with nothing able to end it.

    [Theory]
    [InlineData("notification.email_address_invalid")]
    [InlineData("notification.email_mailbox_rejected")]
    public async Task PermanentSendFailure_MarksEveryItemFailedAndNotRetryable(string reason)
    {
        var tenant = TenantId.New();
        var items = new[] { Digest(tenant, "booking.confirmed"), Digest(tenant, "collaboration.invited") };

        await RunAsync(items, new ThrowingSender(reason));

        Assert.All(items, n =>
        {
            Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
            Assert.False(n.WillRetry);
            // The two causes stay distinguishable in the row, as they are on the per-item path — a single
            // collapsed code would make the address defect and the server's refusal look identical to
            // whoever reads the row afterwards.
            Assert.Equal(reason, n.FailureCode);
        });
    }

    [Fact]
    public async Task TransientSendFailure_MarksEveryItemRetryable()
    {
        // The control for the theory above: it is satisfied by a SendDigestAsync that marks everything
        // non-retryable — including one that has stopped distinguishing the two outcomes at all.
        var tenant = TenantId.New();
        var items = new[] { Digest(tenant, "booking.confirmed"), Digest(tenant, "collaboration.invited") };

        await RunAsync(items, new FakeSender(ok: false));

        Assert.All(items, n =>
        {
            Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
            Assert.True(n.WillRetry);
            Assert.Equal("smtp_transient", n.FailureCode);
        });
    }

    [Fact]
    public async Task TransientSendFailure_StopsPromisingARetryAtTheCeiling()
    {
        // WillRetry was a flat `true`, so at the ceiling the row claimed a retry the due-query's own cap
        // would refuse — the notification centre's "no further attempt" (#3672) reading as a lie.
        var tenant = TenantId.New();
        var item = Digest(tenant, "booking.confirmed");
        for (var attempt = 1; attempt < EmailDeliveryRetry.MaxAttempts; attempt++)
            item.MarkFailed($"attempt-{attempt}", "smtp_transient", DateTimeOffset.UtcNow, willRetry: true);

        await RunAsync([item], new FakeSender(ok: false));

        Assert.Equal(NotificationDeliveryStatus.Failed, item.Status);
        Assert.False(item.WillRetry);
    }

    // AUD-NOTI-019 (#8691) — #4133 closed this hole for the InvalidOperationException the sender throws on purpose; anything else (an
    // HttpRequestException, a timeout) still escaped before either mark ran. Control: TransientSendFailure_MarksEveryItemRetryable shows a
    // failure is recorded at all, and the permanent-failure theory above shows a domain key keeps its own code.
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task UnmappedSendException_MarksEveryItemFailedWithAFixedCode_AndRetryCountReachesTheCeiling()
    {
        var tenant = TenantId.New();
        var items = new[] { Digest(tenant, "booking.confirmed"), Digest(tenant, "collaboration.invited") };
        var instant = new DateTimeOffset(2026, 10, 27, 9, 30, 0, TimeSpan.Zero);

        for (var attempt = 1; attempt <= EmailDeliveryRetry.MaxAttempts; attempt++)
        {
            await RunAsync(items, new ThrowingSender(new HttpRequestException("smtp unreachable")), clock: new FixedClock(instant));

            Assert.All(items, n =>
            {
                Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
                Assert.Equal(attempt, n.RetryCount);
                Assert.Equal(DomainErrorCodes.Notification.DeliveryFailed, n.FailureCode);
                Assert.Equal(attempt < EmailDeliveryRetry.MaxAttempts, n.WillRetry);
                Assert.Equal(instant, n.FailedAtUtc);
            });
        }
    }

    [Fact]
    public async Task AnInvalidOperationWhoseMessageIsFreeText_IsNotStoredAsTheFailureCode()
    {
        var items = new[] { Digest(TenantId.New(), "booking.confirmed") };

        await RunAsync(items, new ThrowingSender("Sequence contains no elements"));

        Assert.Equal(DomainErrorCodes.Notification.DeliveryFailed, items[0].FailureCode);
        Assert.True(items[0].WillRetry);
    }

    [Fact]
    public async Task SuccessfulSend_MarksEveryItemSent()
    {
        // The control for all three above: each asserts a FAILURE outcome, and every one of them would
        // pass against a method that never manages to send anything at all.
        var tenant = TenantId.New();
        var items = new[] { Digest(tenant, "booking.confirmed"), Digest(tenant, "collaboration.invited") };

        await RunAsync(items, new FakeSender(ok: true));

        Assert.All(items, n => Assert.Equal(NotificationDeliveryStatus.Sent, n.Status));
    }

    // #6412 — a phone-only group has no address at all: an EXPECTED outcome, not a delivery failure.
    // Undeliverable, not MarkFailed — nothing will ever retry it and nothing could.
    [Fact]
    public async Task NoResolvableAddress_MarksEveryItemUndeliverable()
    {
        var tenant = TenantId.New();
        var items = new[] { Digest(tenant, "booking.confirmed") };

        await RunAsync(items, new FakeSender(ok: true), address: null);

        Assert.All(items, n =>
        {
            Assert.Equal(NotificationDeliveryStatus.Undeliverable, n.Status);
            Assert.False(n.WillRetry);
            Assert.Equal("recipient_has_no_email", n.FailureCode);
        });
    }

    private static async Task RunAsync(
        IReadOnlyList<NotificationRequest> items, IEmailSender sender, string? address = "someone@example.com", TimeProvider? clock = null)
    {
        var repository = new FakeNotificationRepository(items);

        await DigestDispatchWorker.SendDigestAsync(
            items, address, sender, new FakeTemplates(), new FakeLocalizer(), new NoLetterComposer(),
            new MarkNotificationSentHandler(repository),
            new MarkNotificationFailedHandler(repository),
            new MarkNotificationUndeliverableHandler(repository),
            NullLogger.Instance,
            CancellationToken.None,
            clock);
    }

    private static NotificationRequest Digest(TenantId? tenant, string templateKey) =>
        NotificationRequest.Create(
            tenant, NotificationChannel.Email, templateKey, $"actor:{Guid.NewGuid()}", $"corr:{templateKey}",
            channelConfigured: true, duplicateRequest: false, deferUntilUtc: DateTimeOffset.UtcNow, isDigest: true);

    // #4124 — these tests are about OUTCOME RECORDING, and the HTML half is an addition to a message that
    // already works. Answering null is the composer's own "cannot build a letter" answer (no base URL
    // configured), so the worker takes the same path it takes in an unconfigured deployment.
    private sealed class NoLetterComposer : IEmailLetterComposer
    {
        public string? Compose(
            string templateKey, string subject, string body,
            IReadOnlyDictionary<string, string>? parameters = null,
            string? absoluteLink = null, string? callToActionText = null, string? origin = null) => null;

        public string? ComposeDigest(string subject, string header, IReadOnlyList<EmailLetterDigestItem> items) => null;
    }

    private sealed class FakeSender(bool ok) : IEmailSender
    {
        public bool IsConfigured => true;
        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken) => Task.FromResult(ok);
    }

    private sealed class ThrowingSender(Exception exception) : IEmailSender
    {
        public ThrowingSender(string reason) : this(new InvalidOperationException(reason)) { }

        public bool IsConfigured => true;
        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken) => throw exception;
    }

    // Only FindAsync and SaveChangesAsync are reached by the two mark-handlers; the rest of the interface
    // is present because it must be, and returns nothing rather than pretending to be a store.
    private sealed class FakeNotificationRepository(IReadOnlyList<NotificationRequest> seed) : INotificationRepository
    {
        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken ct) =>
            Task.FromResult(seed.FirstOrDefault(n => n.Id == id && n.TenantIdOrNull == tenantId));
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);
        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);
        public Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(TenantId tenantId, NotificationChannel channel, string templateKey, DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(0);
        public Task<bool> ExistsForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> ExistsAnyStatusForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => Task.FromResult(false);
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);
        public Task<int> GetUnreadCountByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => Task.FromResult(0);
        public Task MarkReadByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => Task.CompletedTask;
        public Task<int> MarkReadByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => Task.FromResult(0);
        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct) => Task.FromResult(true);
    }

    private sealed class FakeTemplates : IEmailTemplateResolver
    {
        public (string Subject, string Body) Resolve(string templateKey, IReadOnlyDictionary<string, string>? parameters = null) =>
            ($"Subj-{templateKey}", $"Body-{templateKey}");
    }

    private sealed class FakeLocalizer : IStringLocalizer<SharedResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, $"{name}|{string.Join(",", arguments)}");
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}

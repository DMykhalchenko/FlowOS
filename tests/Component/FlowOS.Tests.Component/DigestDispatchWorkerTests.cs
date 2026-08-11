using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Localization;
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

        var (subject, body) = DigestDispatchWorker.ComposeDigest(items, new FakeTemplates(), new FakeLocalizer());

        // One subject for the whole digest, not one per item.
        Assert.Equal("Notifications.Digest.Subject", subject);
        // Every item is present in the single body.
        Assert.Contains("Subj-booking.confirmed", body);
        Assert.Contains("Subj-collaboration.invited", body);
        Assert.Contains("Subj-telegram.waitlist.promoted", body);
        // The header names how many were batched.
        Assert.Contains("3", body);
    }

    private static NotificationRequest Digest(TenantId tenant, string templateKey) =>
        NotificationRequest.Create(
            tenant, NotificationChannel.Email, templateKey, $"actor:{Guid.NewGuid()}", $"corr:{templateKey}",
            channelConfigured: true, duplicateRequest: false, deferUntilUtc: DateTimeOffset.UtcNow, isDigest: true);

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

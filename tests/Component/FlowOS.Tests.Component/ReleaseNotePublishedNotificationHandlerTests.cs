using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Releases;
using FlowOS.Web.Notifications;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6976 slice 2 — the consumer of ReleaseNotePublished. The behaviour under test: the default-off flag gates
// the whole fan-out; a flagged-on window notifies each matched account in-app under the platform tenant; the
// deep link narrows to a single audience's slice only when the person matches exactly one; an at-least-once
// replay is collapsed to one notice per person per window; and a window nobody matches tells nobody.
public sealed class ReleaseNotePublishedNotificationHandlerTests
{
    private sealed record Attempt(
        string RecipientRef, string TemplateKey, string CorrelationKey,
        NotificationChannel Channel, TenantId TenantId, string? TargetRoute,
        IReadOnlyDictionary<string, string>? Parameters = null);

    private sealed class StubChangelog(params FlowOS.Web.WhatsNew.ChangelogEntry[] entries) : FlowOS.Web.WhatsNew.IChangelogSource
    {
        public FlowOS.Web.WhatsNew.ChangelogLoadResult Load() => new(
            [new FlowOS.Web.WhatsNew.ChangelogRelease("2026-w46", new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 15), entries)], []);
    }

    private sealed class StubFlagGate(bool on) : IReleaseFlagGate
    {
        public bool IsEnabled(ReleaseFlag flag) => on;
    }

    private sealed class StubRecipientResolver(IReadOnlyList<ReleaseAudienceRecipient> recipients)
        : IReleaseAudienceRecipientResolver
    {
        public Task<IReadOnlyList<ReleaseAudienceRecipient>> ResolveAsync(
            IReadOnlyCollection<string> windowAudiences, CancellationToken cancellationToken)
            => Task.FromResult(recipients);
    }

    private static (List<Attempt> Attempted, ReleaseNotePublishedNotificationHandler Handler) Build(
        bool flagOn, params ReleaseAudienceRecipient[] recipients) => Build(flagOn, null, recipients);

    private static (List<Attempt> Attempted, ReleaseNotePublishedNotificationHandler Handler) Build(
        bool flagOn, FlowOS.Web.WhatsNew.IChangelogSource? changelog, params ReleaseAudienceRecipient[] recipients)
    {
        var attempted = new List<Attempt>();
        var existing = new HashSet<string>(StringComparer.Ordinal);

        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var n = ci.ArgAt<NotificationRequest>(0);
                var accepted = existing.Add($"{n.TenantId}|{n.RecipientRef}|{n.CorrelationKey}|{n.Channel}|{n.TemplateKey}");
                if (accepted)
                    attempted.Add(new Attempt(
                        n.RecipientRef, n.TemplateKey, n.CorrelationKey, n.Channel, n.TenantId,
                        n.Parameters.TryGetValue(NotificationParameterKeys.TargetRoute, out var route) ? route : null,
                        n.Parameters));
                return Task.FromResult(accepted);
            });

        var requestNotification = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var handler = new ReleaseNotePublishedNotificationHandler(
            new StubFlagGate(flagOn),
            new StubRecipientResolver(recipients),
            requestNotification,
            changelog ?? new StubChangelog(),
            NullLogger<ReleaseNotePublishedNotificationHandler>.Instance);

        return (attempted, handler);
    }

    private static OutboxMessage Message(string windowId, params string[] audiences) =>
        OutboxMessage.For(
            null,
            typeof(ReleaseNotePublished).FullName!,
            JsonSerializer.Serialize(new
            {
                PublicationId = new { Value = Guid.NewGuid() },
                WindowId = windowId,
                Audiences = audiences,
                IssueNumbers = new[] { 101, 102 },
                PublishedAtUtc = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);

    private static ReleaseAudienceRecipient Recipient(Guid id, params string[] matched) =>
        new(new PlatformActorId(id), matched);

    // D52-N13: the row says how many changes of the window are for this person, and the sheet lists them.
    [Fact]
    public async Task TheNotificationCarriesTheChangesOfTheWindowForThePerson()
    {
        var changelog = new StubChangelog(
            new FlowOS.Web.WhatsNew.ChangelogEntry(FlowOS.Web.WhatsNew.ChangelogAudience.Studio, "Імпорт розкладу", 1),
            new FlowOS.Web.WhatsNew.ChangelogEntry(FlowOS.Web.WhatsNew.ChangelogAudience.Client, "«Як пройшло?»", 2),
            new FlowOS.Web.WhatsNew.ChangelogEntry(FlowOS.Web.WhatsNew.ChangelogAudience.Practitioner, "Для викладача", 3));
        var (attempted, handler) = Build(flagOn: true, changelog, Recipient(Guid.NewGuid(), ReleaseAudiences.Client));

        await handler.HandleAsync(Message("2026-w46", ReleaseAudiences.Client), CancellationToken.None);

        var parameters = Assert.Single(attempted).Parameters!;
        Assert.Equal("1", parameters[ReleaseNotePublishedNotificationHandler.CountKey]);
        Assert.Equal("client\t«Як пройшло?»", parameters[ReleaseNotePublishedNotificationHandler.ChangesKey]);
    }

    [Fact]
    public async Task FlagOff_NotifiesNobody()
    {
        var (attempted, handler) = Build(flagOn: false, Recipient(Guid.NewGuid(), ReleaseAudiences.Client));

        await handler.HandleAsync(Message("2026-W40", ReleaseAudiences.Client), CancellationToken.None);

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task FlagOn_NotifiesEachMatchedRecipient_InApp_UnderPlatformTenant()
    {
        var (attempted, handler) = Build(
            flagOn: true,
            Recipient(Guid.NewGuid(), ReleaseAudiences.Practitioner),
            Recipient(Guid.NewGuid(), ReleaseAudiences.Client));

        await handler.HandleAsync(
            Message("2026-W40", ReleaseAudiences.Practitioner, ReleaseAudiences.Client), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a =>
        {
            Assert.Equal(NotificationChannel.InApp, a.Channel);
            Assert.Equal(TenantId.Platform, a.TenantId);
            Assert.Equal(ReleaseNotificationTemplateKeys.ReleasePublished, a.TemplateKey);
            Assert.Equal("2026-W40", a.CorrelationKey);
        });
    }

    [Fact]
    public async Task SingleMatchedAudience_DeepLinksToThatAudiencesSlice()
    {
        var (attempted, handler) = Build(flagOn: true, Recipient(Guid.NewGuid(), ReleaseAudiences.Client));

        await handler.HandleAsync(Message("2026-W41", ReleaseAudiences.Client), CancellationToken.None);

        Assert.Equal("/me/whats-new?for=client", Assert.Single(attempted).TargetRoute);
    }

    [Fact]
    public async Task SeveralMatchedAudiences_DeepLinkToTheUnfilteredPage()
    {
        var (attempted, handler) = Build(
            flagOn: true, Recipient(Guid.NewGuid(), ReleaseAudiences.Practitioner, ReleaseAudiences.Studio));

        await handler.HandleAsync(
            Message("2026-W41", ReleaseAudiences.Practitioner, ReleaseAudiences.Studio), CancellationToken.None);

        Assert.Equal("/me/whats-new", Assert.Single(attempted).TargetRoute);
    }

    [Fact]
    public async Task Replay_NotifiesOncePerWindow()
    {
        var recipient = Recipient(Guid.NewGuid(), ReleaseAudiences.Client);
        var (attempted, handler) = Build(flagOn: true, recipient);
        var message = Message("2026-W42", ReleaseAudiences.Client);

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Single(attempted);
    }

    [Fact]
    public async Task WindowWithNoAudiences_NotifiesNobody()
    {
        var (attempted, handler) = Build(flagOn: true, Recipient(Guid.NewGuid(), ReleaseAudiences.Client));

        await handler.HandleAsync(Message("2026-W43"), CancellationToken.None);

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task NoMatchedRecipients_NotifiesNobody()
    {
        var (attempted, handler) = Build(flagOn: true);

        await handler.HandleAsync(Message("2026-W44", ReleaseAudiences.Studio), CancellationToken.None);

        Assert.Empty(attempted);
    }
}

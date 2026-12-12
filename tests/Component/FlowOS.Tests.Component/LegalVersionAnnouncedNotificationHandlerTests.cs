// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Legal;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-324 (D38-L2) / DEC-339 item 3 (#7628) — a version announced ahead of its date is told to the people who agreed to the one in force, by e-mail and in the app.
public sealed class LegalVersionAnnouncedNotificationHandlerTests
{
    private static readonly DateTimeOffset Announced = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private sealed record Attempt(NotificationChannel Channel, string RecipientRef, string TemplateKey, string CorrelationKey, IReadOnlyDictionary<string, string> Parameters);

    private readonly List<Attempt> _attempted = [];
    private readonly HashSet<string> _existing = new(StringComparer.Ordinal);
    private readonly ILegalVersionAnnouncedRecipientResolver _recipients = Substitute.For<ILegalVersionAnnouncedRecipientResolver>();

    private LegalVersionAnnouncedNotificationHandler Handler(params Guid[] people)
    {
        _recipients.ResolveAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(people.Select(p => new PlatformActorId(p)).ToList());

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                _attempted.Add(new Attempt(request.Channel, request.RecipientRef, request.TemplateKey, request.CorrelationKey, request.Parameters));
                return Task.FromResult(_existing.Add($"{request.RecipientRef}|{request.CorrelationKey}|{request.Channel}|{request.TemplateKey}"));
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return new LegalVersionAnnouncedNotificationHandler(_recipients, request, NullLogger<LegalVersionAnnouncedNotificationHandler>.Instance);
    }

    // The payload is what the outbox really writes: the event serialised by its own type.
    private static OutboxMessage Published(Guid id, LegalDocumentKind kind, int version, DateTimeOffset effectiveFrom, DateTimeOffset occurredAt) =>
        OutboxMessage.For(
            null, typeof(LegalDocumentPublished).FullName!,
            JsonSerializer.Serialize(new LegalDocumentPublished(new LegalDocumentId(id), kind, DocumentVersion.Create(version), effectiveFrom, occurredAt), typeof(LegalDocumentPublished)),
            occurredAt);

    [Fact]
    public async Task AnAnnouncedVersion_IsToldByEmailAndInTheApp_ToEachPerson_WithItsNumberDayAndPage()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var handler = Handler(first, second);
        var documentId = Guid.NewGuid();
        // 22:30 UTC on 31 Dec is already 1 Jan in Kyiv: the day is a Kyiv day, as on the page.
        var message = Published(documentId, LegalDocumentKind.PrivacyPolicy, 4, new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero), Announced);

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(4, _attempted.Count);
        Assert.All(_attempted, a =>
        {
            Assert.Equal(LegalNotificationTemplateKeys.VersionAnnounced, a.TemplateKey);
            Assert.Equal(documentId.ToString(), a.CorrelationKey);
            Assert.Equal("4", a.Parameters[LegalNotificationTemplateKeys.VersionParameter]);
            Assert.Equal("01.01.2027", a.Parameters[LegalNotificationTemplateKeys.EffectiveFromParameter]);
            Assert.Equal("/privacy?version=4", a.Parameters[NotificationParameterKeys.TargetRoute]);
        });
        Assert.Equal(
            [NotificationChannel.Email, NotificationChannel.InApp],
            _attempted.Where(a => a.RecipientRef == RecipientRef.ForActor(first).ToString()).Select(a => a.Channel).ToArray());
        Assert.Equal(2, _attempted.Count(a => a.RecipientRef == RecipientRef.ForActor(second).ToString()));
    }

    [Fact]
    public async Task ARepeatedDelivery_IsOneLetterPerPerson()
    {
        var handler = Handler(Guid.NewGuid());
        var message = Published(Guid.NewGuid(), LegalDocumentKind.TermsOfService, 2, Announced.AddDays(20), Announced);

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(2, _existing.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task AVersionPublishedAtOnce_AnnouncesNothing_AndAsksNobody(int daysAhead)
    {
        var handler = Handler(Guid.NewGuid());

        await handler.HandleAsync(Published(Guid.NewGuid(), LegalDocumentKind.TermsOfService, 2, Announced.AddDays(daysAhead), Announced), CancellationToken.None);

        Assert.Empty(_attempted);
        await _recipients.DidNotReceive().ResolveAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ADocumentWithNoPublicPage_AnnouncesNothing()
    {
        var handler = Handler(Guid.NewGuid());

        await handler.HandleAsync(Published(Guid.NewGuid(), LegalDocumentKind.LicenceContract, 2, Announced.AddDays(20), Announced), CancellationToken.None);

        Assert.Empty(_attempted);
        await _recipients.DidNotReceive().ResolveAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NobodyWhoAgreed_NobodyIsTold()
    {
        var handler = Handler();

        await handler.HandleAsync(Published(Guid.NewGuid(), LegalDocumentKind.PublicOffer, 3, Announced.AddDays(20), Announced), CancellationToken.None);

        Assert.Empty(_attempted);
    }

    [Fact]
    public async Task AnUnreadablePayload_IsRefused_NotSilentlySkipped()
    {
        var handler = Handler(Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(OutboxMessage.For(null, typeof(LegalDocumentPublished).FullName!, "{}", Announced), CancellationToken.None));
    }

    // The letter itself, on the real resources in both languages: the number and the day land in the text and no placeholder is left.
    [Theory]
    [InlineData("uk", "Версія 4 одного з документів FlowOS")]
    [InlineData("en", "Version 4 of a FlowOS document")]
    public void TheLetter_CarriesTheNumberAndTheDay_InBothLanguages(string culture, string start)
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance);
        var resolver = new EmailTemplateResolver(new StringLocalizer<SharedResource>(factory), NullLogger<EmailTemplateResolver>.Instance);
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
        try
        {
            var (subject, body) = resolver.Resolve(
                LegalNotificationTemplateKeys.VersionAnnounced,
                new Dictionary<string, string>
                {
                    [LegalNotificationTemplateKeys.VersionParameter] = "4",
                    [LegalNotificationTemplateKeys.EffectiveFromParameter] = "01.01.2027",
                });

            Assert.False(string.IsNullOrWhiteSpace(subject));
            Assert.StartsWith(start, body);
            Assert.Contains("01.01.2027", body);
            Assert.DoesNotContain('{', body);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }
}

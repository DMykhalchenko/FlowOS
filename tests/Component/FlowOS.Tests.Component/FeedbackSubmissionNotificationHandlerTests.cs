using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using System.Globalization;
using System.Text.Json;
using Xunit;

namespace FlowOS.Tests.Component;

// #4171 — FeedbackSubmissionCaptured had zero registered IOutboxEventHandler subscribers, so a visitor's
// message on the public /feedback form was collected and read by nobody. Mirrors
// ConversionLeadNotificationHandlerTests (#3727/#3922): both handlers share PlatformAdminAlerter, so the
// roster/channel/idempotency behaviour under test is identical — what differs is the payload's own shape.
public sealed class FeedbackSubmissionNotificationHandlerTests
{
    private static readonly Guid SubmissionId = Guid.NewGuid();
    private static readonly DateTimeOffset Submitted = new(2026, 8, 19, 6, 30, 0, TimeSpan.Zero);

    private sealed record Attempt(string RecipientRef, string TemplateKey, string CorrelationKey, NotificationChannel Channel, IReadOnlyDictionary<string, string> Parameters);

    private sealed record Fixture(List<Attempt> Attempted, FeedbackSubmissionNotificationHandler Handler);

    [Fact]
    public async Task HandleAsync_AddressesExactlyTheRoleHolders_AndNobodyElse()
    {
        var granted = Guid.NewGuid();
        var fixture = Build(admins: [granted]);

        await fixture.Handler.HandleAsync(Message(), CancellationToken.None);

        Assert.NotEmpty(fixture.Attempted);
        Assert.All(fixture.Attempted, a => Assert.Equal($"actor:{granted}", a.RecipientRef));
    }

    [Fact]
    public async Task HandleAsync_AlertsEveryAdministrator_OnBothChannels()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var fixture = Build(admins: [first, second]);

        await fixture.Handler.HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(4, fixture.Attempted.Count);
        foreach (var admin in new[] { first, second })
        {
            var mine = fixture.Attempted.Where(a => a.RecipientRef == $"actor:{admin}").ToList();
            Assert.Contains(mine, a => a.Channel == NotificationChannel.Email);
            Assert.Contains(mine, a => a.Channel == NotificationChannel.InApp);
        }

        Assert.All(fixture.Attempted, a =>
            Assert.Equal(FeedbackNotificationTemplateKeys.SubmissionCaptured, a.TemplateKey));
        Assert.All(fixture.Attempted, a => Assert.Equal(SubmissionId.ToString(), a.CorrelationKey));
    }

    [Fact]
    public async Task HandleAsync_CarriesTheSubmissionsOwnDetails()
    {
        // There is no feedback queue to send an administrator to, so a notification without these
        // parameters tells them a submission exists and gives them no way to read it
        // (EmailTemplateResolver falls back to the static Body when any one is missing).
        var fixture = Build(admins: [Guid.NewGuid()]);

        await fixture.Handler.HandleAsync(Message(), CancellationToken.None);

        Assert.All(fixture.Attempted, a =>
        {
            Assert.Equal("Margaret", a.Parameters["Name"]);
            Assert.Equal("visitor@example.com", a.Parameters["Email"]);
            Assert.Equal("The booking flow is confusing on mobile.", a.Parameters["Message"]);
            Assert.Equal(
                Submitted.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture),
                a.Parameters["SubmittedAt"]);
        });
    }

    [Fact]
    public async Task HandleAsync_AnonymousSubmission_StillCarriesEveryParameter()
    {
        // Name and Email are optional on the form — a visitor can leave feedback anonymously. A missing
        // one must not silently degrade the whole body to the parameter-free fallback.
        var fixture = Build(admins: [Guid.NewGuid()]);

        await fixture.Handler.HandleAsync(Message(name: null, email: null), CancellationToken.None);

        Assert.All(fixture.Attempted, a =>
        {
            Assert.Equal("—", a.Parameters["Name"]);
            Assert.Equal("—", a.Parameters["Email"]);
        });
    }

    [Fact]
    public async Task HandleAsync_NobodyHoldsTheRole_TellsNobody_WithoutThrowing()
    {
        var fixture = Build(admins: []);

        await fixture.Handler.HandleAsync(Message(), CancellationToken.None);

        Assert.Empty(fixture.Attempted);
    }

    [Fact]
    public async Task HandleAsync_Redelivered_RequestsNoSecondNotification()
    {
        var fixture = Build(admins: [Guid.NewGuid()]);

        await fixture.Handler.HandleAsync(Message(), CancellationToken.None);
        var afterFirst = fixture.Attempted.Count;
        await fixture.Handler.HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(2, afterFirst);
        Assert.Equal(afterFirst, fixture.Attempted.Count);
    }

    private static Fixture Build(Guid[] admins)
    {
        var attempted = new List<Attempt>();
        var existing = new HashSet<string>(StringComparer.Ordinal);

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var n = ci.ArgAt<NotificationRequest>(0);
                var accepted = existing.Add($"{n.TenantId}|{n.RecipientRef}|{n.CorrelationKey}|{n.Channel}|{n.TemplateKey}");
                if (accepted)
                    attempted.Add(new Attempt(n.RecipientRef, n.TemplateKey, n.CorrelationKey, n.Channel, n.Parameters));

                return Task.FromResult(accepted);
            });

        var adminResolver = Substitute.For<IPlatformAdminResolver>();
        adminResolver.ResolveAdminActorsAsync(Arg.Any<CancellationToken>())
            .Returns(admins.Select(id => new PlatformActorId(id)).ToList());

        var requestNotification = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return new Fixture(
            attempted,
            new FeedbackSubmissionNotificationHandler(
                new PlatformAdminAlerter(requestNotification, adminResolver, NullLogger<PlatformAdminAlerter>.Instance),
                NullLogger<FeedbackSubmissionNotificationHandler>.Instance));
    }

    private static OutboxMessage Message(string? name = "Margaret", string? email = "visitor@example.com") =>
        OutboxMessage.For(
            null,
            "FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionCaptured",
            JsonSerializer.Serialize(new
            {
                SubmissionId = new { Value = SubmissionId },
                Name = name,
                Email = email is null ? null : new { Value = email },
                Message = "The booking flow is confusing on mobile.",
                SubmittedAtUtc = Submitted,
            }),
            DateTimeOffset.UtcNow);
}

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

// #3727 — ConversionLeadCaptured had zero registered IOutboxEventHandler subscribers, so a visitor's
// contact on /bring-flowos was collected and read by nobody.
//
// #3922 — the property under test moved with the roster. It is no longer "somebody was notified" but WHO:
// the set that holds a platform admin role now, not the set the `Platform:Admins` seeder key records as
// having once been granted one. A test asserting only that a notification went out passes identically
// before and after that fix, which is why the first test names both people.
public sealed class ConversionLeadNotificationHandlerTests
{
    private static readonly Guid LeadId = Guid.NewGuid();
    private static readonly DateTimeOffset Submitted = new(2026, 8, 14, 6, 30, 0, TimeSpan.Zero);

    private sealed record Attempt(string RecipientRef, string TemplateKey, string CorrelationKey, NotificationChannel Channel, IReadOnlyDictionary<string, string> Parameters);

    private sealed record Fixture(List<Attempt> Attempted, ConversionLeadNotificationHandler Handler);

    [Fact]
    public async Task HandleAsync_AddressesExactlyTheRoleHolders_AndNobodyElse()
    {
        // A person granted the role DIRECTLY — never named in `Platform:Admins`, and so never told before
        // #3922 — is told here, and every recipient is one the resolver returned. The revoked half is now
        // structurally impossible rather than merely untested: this handler holds no IConfiguration at all,
        // so there is no seeder key left for it to read a departed administrator out of.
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
            Assert.Equal(ConversionNotificationTemplateKeys.LeadCaptured, a.TemplateKey));
        Assert.All(fixture.Attempted, a => Assert.Equal(LeadId.ToString(), a.CorrelationKey));
    }

    [Fact]
    public async Task HandleAsync_CarriesTheLeadsOwnDetails()
    {
        // There is no leads queue to send an administrator to, so a notification without these parameters
        // tells them a lead exists and gives them no way to reach the person (EmailTemplateResolver falls
        // back to the static Body when any one is missing).
        var fixture = Build(admins: [Guid.NewGuid()]);

        await fixture.Handler.HandleAsync(Message(), CancellationToken.None);

        Assert.All(fixture.Attempted, a =>
        {
            Assert.Equal("Margaret", a.Parameters["Name"]);
            Assert.Equal("practitioner@example.com", a.Parameters["Email"]);
            Assert.Equal("Lviv", a.Parameters["City"]);
            Assert.Equal("Yoga", a.Parameters["Discipline"]);
            // Present and culture-invariant: the template is localized at DELIVERY time, so a value
            // carrying the requesting culture's month names would be wrong for whoever reads it.
            Assert.Equal(
                Submitted.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture),
                a.Parameters["SubmittedAt"]);
        });
    }

    [Fact]
    public async Task HandleAsync_NoDiscipline_StillCarriesEveryParameter()
    {
        // A missing optional field must not silently degrade the whole body to the parameter-free fallback.
        var fixture = Build(admins: [Guid.NewGuid()]);

        await fixture.Handler.HandleAsync(Message(discipline: null), CancellationToken.None);

        Assert.All(fixture.Attempted, a => Assert.Equal("—", a.Parameters["Discipline"]));
    }

    [Fact]
    public async Task HandleAsync_NobodyHoldsTheRole_TellsNobody_WithoutThrowing()
    {
        // An empty roster must not fail the outbox drain: no redelivery grants somebody the role, and the
        // lead itself is a row in ConversionLeads either way.
        var fixture = Build(admins: []);

        await fixture.Handler.HandleAsync(Message(), CancellationToken.None);

        Assert.Empty(fixture.Attempted);
    }

    [Fact]
    public async Task HandleAsync_Redelivered_RequestsNoSecondNotification()
    {
        // Outbox delivery is at-least-once. The duplicate is refused by the notification module's own
        // index, and the refusal must not escape this handler and jam the row's retries.
        //
        // The fake dedupes regardless of status, which is the IN-APP guard
        // (ux_notification_requests_inapp_correlation, #3679). The email index only counts a still-Requested
        // row, so production can send a second EMAIL when a replay lands after the first was already sent —
        // the accepted cost of at-least-once delivery, and not something this test claims otherwise.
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

        // Mirrors the real guard: the database refuses a (tenant, recipient, correlation, channel,
        // template) already requested. Without it, "does a redelivery send a second copy?" would be asked
        // of a component that cannot say no.
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var n = ci.ArgAt<NotificationRequest>(0);
                var accepted = existing.Add($"{n.TenantId}|{n.RecipientRef}|{n.CorrelationKey}|{n.Channel}|{n.TemplateKey}");
                // Recorded only when the insert is ACCEPTED. Recording every attempt would count a row the
                // unique index refused as a notification somebody received, and the redelivery test would
                // then be unable to tell a swallowed duplicate from a second copy in an inbox.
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
            new ConversionLeadNotificationHandler(
                new PlatformAdminAlerter(requestNotification, adminResolver, NullLogger<PlatformAdminAlerter>.Instance),
                NullLogger<ConversionLeadNotificationHandler>.Instance));
    }

    private static OutboxMessage Message(string? discipline = "Yoga") =>
        OutboxMessage.For(
            null,
            "FlowOS.Modules.Platform.Domain.Conversion.ConversionLeadCaptured",
            JsonSerializer.Serialize(new
            {
                LeadId = new { Value = LeadId },
                Name = "Margaret",
                Email = new { Value = "practitioner@example.com" },
                City = "Lviv",
                Discipline = discipline,
                SubmittedAtUtc = Submitted,
            }),
            DateTimeOffset.UtcNow);
}

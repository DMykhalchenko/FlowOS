// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Privacy;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #13553 — «Нагадати простору»: who is written to, and that a replay writes nothing twice.
public sealed class PrivacySpacesRemindedNotificationHandlerTests
{
    private static readonly DateTimeOffset Requested = new(2099, 3, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EveryOwnerAndAdminOfEverySpace_GetsALetterAndANotification_AndThePersonDoesNot()
    {
        var subject = new PlatformActorId(Guid.NewGuid());
        var first = new TenantId(Guid.NewGuid());
        var second = new TenantId(Guid.NewGuid());
        var owner = new PlatformActorId(Guid.NewGuid());
        var admin = new PlatformActorId(Guid.NewGuid());
        var otherOwner = new PlatformActorId(Guid.NewGuid());
        var (handler, written) = Build(
            subject,
            (first, [owner, admin, subject]),
            (second, [otherOwner]));

        await handler.HandleAsync(Row(subject), CancellationToken.None);

        Assert.Equal(6, written.Count);
        Assert.Equal(
            [owner.Value, admin.Value],
            written.Where(n => n.TenantId == first && n.Channel == NotificationChannel.Email).Select(n => Actor(n.RecipientRef)));
        Assert.Equal(
            [otherOwner.Value],
            written.Where(n => n.TenantId == second && n.Channel == NotificationChannel.InApp).Select(n => Actor(n.RecipientRef)));
        Assert.DoesNotContain(written, n => Actor(n.RecipientRef) == subject.Value);
        Assert.All(written, n => Assert.Equal("Olena Koval", n.Parameters["Person"]));
    }

    [Fact]
    public async Task AReplayOfTheSameReminder_WritesNothingNew()
    {
        var subject = new PlatformActorId(Guid.NewGuid());
        var (handler, written) = Build(subject, (new TenantId(Guid.NewGuid()), [new PlatformActorId(Guid.NewGuid())]));
        var row = Row(subject);

        await handler.HandleAsync(row, CancellationToken.None);
        await handler.HandleAsync(row, CancellationToken.None);

        Assert.Equal(2, written.Count);
    }

    private static Guid Actor(string recipientRef) => Guid.Parse(recipientRef[(recipientRef.IndexOf(':') + 1)..]);

    private static OutboxMessage Row(PlatformActorId subject)
    {
        var domainEvent = new PrivacySpacesReminded(subject, new PrivacyRequestId(Guid.NewGuid()), Requested, Requested.AddDays(2));
        return OutboxMessage.For(
            null,
            domainEvent.GetType().FullName!,
            JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
            domainEvent.OccurredAtUtc);
    }

    private static (PrivacySpacesRemindedNotificationHandler Handler, List<NotificationRequest> Written) Build(
        PlatformActorId subject, params (TenantId Space, PlatformActorId[] Staff)[] spaces)
    {
        var clients = Substitute.For<IClientRepository>();
        var linked = spaces.Select(s => Client.CreateLinked(s.Space, subject, null, "Olena Koval")).ToList();
        clients.GetByLinkedActorAcrossTenantsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(linked);

        var authority = Substitute.For<ISpaceAuthority>();
        var tenants = Substitute.For<ITenantRepository>();
        foreach (var (space, staff) in spaces)
        {
            authority.GetOwnersAndAdminsAsync(space, Arg.Any<CancellationToken>()).Returns(staff);
            tenants.FindAsync(space, Arg.Any<CancellationToken>()).Returns(Tenant.Create(space, "Studio", $"s{space.Value:N}"));
        }

        var written = new List<NotificationRequest>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var n = ci.ArgAt<NotificationRequest>(0);
            var added = seen.Add($"{n.TenantId}|{n.RecipientRef}|{n.CorrelationKey}|{n.Channel}");
            if (added)
                written.Add(n);
            return Task.FromResult(added);
        });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return (new(clients, authority, tenants, request, NullLogger<PrivacySpacesRemindedNotificationHandler>.Instance), written);
    }
}

// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Booking;
using FlowOS.Web.Notifications;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-133 (#5894) — a phone-keyed account (DEC-116 (ruling 3 is DEC-117's): UserName = phone, no email) books, and is then asked
// once to add an email. On prod every such booking failed: the CRM was handed the phone number AS the email.
public sealed class PhoneKeyedAccountBookingTests
{
    private const string Phone = "+380501234567";
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    [Fact]
    public async Task Lookup_AccountWithNoEmail_GivesNoEmail_AndTheAccountPhone()
    {
        var command = await NewLookup(PhoneKeyedUser(phoneConfirmed: false)).ForAsync(Tenant, Actor, ClientOrigin.Booking, CancellationToken.None);

        Assert.Null(command.Email);
        Assert.Equal(Phone, command.Phone);
    }

    // Control: an account WITH a confirmed email keeps the #5017 rule — only a confirmed phone reaches the CRM.
    [Fact]
    public async Task Lookup_AccountWithAConfirmedEmail_GivesTheEmail_AndNoUnconfirmedPhone()
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(Phone), "olena@example.com");
        user.EmailConfirmed = true;

        var command = await NewLookup(user).ForAsync(Tenant, Actor, ClientOrigin.Booking, CancellationToken.None);

        Assert.Equal("olena@example.com", command.Email);
        Assert.Null(command.Phone);
    }

    // DEC-432 (#12166) — a Telegram-keyed account has no e-mail and no phone. The booking path hands the CRM its profile's name and no contact,
    // and the CRM makes the card: on staging this booking failed with crm.client_email_required (04.12).
    [Fact]
    public async Task TelegramKeyedAccount_WithNoEmailAndNoPhone_GetsANamedCard()
    {
        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(Actor, Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto(
                Guid.NewGuid(), Actor.Value, "Тарас Шевчук", "Active", [], false, null, DateTimeOffset.UnixEpoch));

        var command = await NewLookup(FlowOSUser.CreateTelegramKeyedUser(7_120_400_002), students)
            .ForAsync(Tenant, Actor, ClientOrigin.Booking, CancellationToken.None);
        var client = Client.CreateLinked(command.TenantId, command.ActorId, command.Email, command.DisplayName, command.Phone);

        Assert.Null(command.Email);
        Assert.Null(command.Phone);
        Assert.Equal(("Тарас", "Шевчук"), (client.FirstName, client.LastName));
        Assert.Equal(Actor, client.LinkedActorId);
    }

    // #11606 — the same account, the address not yet confirmed: it names no one, so it must not find a space's record.
    [Fact]
    public async Task Lookup_AccountWithAnUnconfirmedEmail_GivesNoEmail()
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(Phone), "olena@example.com");

        var command = await NewLookup(user).ForAsync(Tenant, Actor, ClientOrigin.Booking, CancellationToken.None);

        Assert.Null(command.Email);
    }

    [Fact]
    public async Task Nudge_BookerWithNoEmail_IsAskedOnceInApp_ToAddOne()
    {
        var built = BuildNudge(PhoneKeyedUser(phoneConfirmed: true));

        await built.Handler.HandleAsync(ABookingCreatedMessage(), CancellationToken.None);

        var request = Assert.Single(built.Attempted);
        Assert.Equal(NotificationChannel.InApp, request.Channel);
        Assert.Equal(NudgeTemplateKeys.StudentAddEmail, request.TemplateKey);
        Assert.Equal($"actor:{Actor.Value}", request.RecipientRef);
        Assert.Equal(TenantId.Platform, request.TenantId);
    }

    [Fact]
    public async Task Nudge_BookerWithAnEmail_IsNotAsked()
    {
        var built = BuildNudge(FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(Phone), "olena@example.com"));

        await built.Handler.HandleAsync(ABookingCreatedMessage(), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public void Nudge_LinksToTheEmailForm()
        => Assert.Equal("/me/settings?active=security", NotificationTarget.Resolve(NudgeTemplateKeys.StudentAddEmail));

    private static FlowOSUser PhoneKeyedUser(bool phoneConfirmed)
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(Phone));
        user.PhoneNumberConfirmed = phoneConfirmed;
        return user;
    }

    private static UserManager<FlowOSUser> Users(FlowOSUser user)
    {
        var users = Substitute.For<UserManager<FlowOSUser>>(
            Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(Actor.Value.ToString()).Returns(user);
        return users;
    }

    private static LinkedClientCommandLookup NewLookup(FlowOSUser user, IStudentClient? students = null) =>
        new(new ServiceCollection()
            .AddScoped(_ => Users(user))
            .AddScoped(_ => students ?? Substitute.For<IStudentClient>())
            .AddScoped(_ => Substitute.For<IPractitionerClient>())
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>());

    private sealed record Built(AddEmailNudgeOnBookingHandler Handler, List<NotificationRequest> Attempted);

    private static Built BuildNudge(FlowOSUser user)
    {
        var client = Client.CreateLinked(Tenant, Actor, email: null, phone: Phone);
        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Tenant, Arg.Any<CancellationToken>()).Returns(client);

        var attempted = new List<NotificationRequest>();
        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                attempted.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return new(
            new AddEmailNudgeOnBookingHandler(clients, Users(user), request, NullLogger<AddEmailNudgeOnBookingHandler>.Instance),
            attempted);
    }

    private static OutboxMessage ABookingCreatedMessage() =>
        OutboxMessage.For(
            Tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingCreated",
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = Tenant.Value },
                BookingId = new { Value = Guid.NewGuid() },
                ClientId = new { Value = Guid.NewGuid() },
                SlotId = new { Value = Guid.NewGuid() },
                OccurredAtUtc = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);
}

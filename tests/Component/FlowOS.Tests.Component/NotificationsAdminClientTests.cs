using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Notifications;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5248 — NotificationsAdminClient.IsReachableAsync, the request-side gate that must refuse a Telegram
// (or Messenger) request for a recipient nothing can actually deliver to, BEFORE a row is written that can
// only fail three retries deep, invisibly, on the tenant-wide «Сповіщення» feed rather than in front of
// the operator who just sent it. Exercised directly, without a DI container, the same reason
// TelegramNotificationDispatchWorker.ProcessOneAsync is (see that suite).
public sealed class NotificationsAdminClientTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static IClientRepository ClientRepositoryReturning(Client? client)
    {
        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(client));
        return clients;
    }

    // The exact reported scenario: a walk-in/staff-entered client with no platform account at all.
    private static Client AWalkInClient() =>
        Client.Create(Tenant, "Олена", "Коваль", "olena@example.test", null, gdprConsentGiven: true);

    [Theory]
    [InlineData(NotificationChannel.Telegram)]
    [InlineData(NotificationChannel.Messenger)]
    public async Task IsReachableAsync_ClientWithNoLinkedActor_NotReachable(NotificationChannel channel)
    {
        var client = AWalkInClient();
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            channel,
            ClientRepositoryReturning(client),
            HostReachability.For(actorId: null, telegramBound: true, messengerBound: true),
            CancellationToken.None);

        Assert.False(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ClientLinkedButNoTelegramBinding_NotReachable()
    {
        var client = Client.CreateLinked(Tenant, new PlatformActorId(Guid.NewGuid()), "olena@example.test");
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            NotificationChannel.Telegram,
            ClientRepositoryReturning(client),
            HostReachability.For(client.LinkedActorId, telegramBound: false),
            CancellationToken.None);

        Assert.False(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ClientLinkedWithActiveTelegramBinding_Reachable()
    {
        var client = Client.CreateLinked(Tenant, new PlatformActorId(Guid.NewGuid()), "olena@example.test");
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            NotificationChannel.Telegram,
            ClientRepositoryReturning(client),
            HostReachability.For(client.LinkedActorId, telegramBound: true),
            CancellationToken.None);

        Assert.True(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ErasedClient_NotReachable()
    {
        var client = Client.CreateLinked(Tenant, new PlatformActorId(Guid.NewGuid()), "olena@example.test");
        client.Erase(DateTimeOffset.UtcNow);

        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            NotificationChannel.Telegram,
            ClientRepositoryReturning(client),
            HostReachability.For(client.LinkedActorId, telegramBound: true),
            CancellationToken.None);

        Assert.False(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ActorRefWithNoBinding_NotReachable()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"actor:{actorId.Value}",
            NotificationChannel.Telegram,
            Substitute.For<IClientRepository>(),
            HostReachability.For(actorId, telegramBound: false),
            CancellationToken.None);

        Assert.False(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ActorRefWithBinding_Reachable()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"actor:{actorId.Value}",
            NotificationChannel.Telegram,
            Substitute.For<IClientRepository>(),
            HostReachability.For(actorId, telegramBound: true),
            CancellationToken.None);

        Assert.True(reachable);
    }

    // Email needs no binding and InApp is read in the product rather than delivered out of it — neither is
    // a channel HostChannelReachability gates, so this precheck must not refuse either, even for the exact
    // "no linked actor" case that IS refused on Telegram/Messenger above.
    [Theory]
    [InlineData(NotificationChannel.Email)]
    [InlineData(NotificationChannel.InApp)]
    public async Task IsReachableAsync_UngatedChannel_ReachableEvenWithNoLinkedActor(NotificationChannel channel)
    {
        var client = AWalkInClient();
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            channel,
            ClientRepositoryReturning(client),
            HostReachability.For(actorId: null, telegramBound: false, messengerBound: false),
            CancellationToken.None);

        Assert.True(reachable);
    }

    // An unparsable ref is not this gate's job — RequestNotificationHandler's own guard throws the more
    // specific notification.invalid_recipient_ref, so this precheck must not pre-empt it with the wrong code.
    [Fact]
    public async Task IsReachableAsync_UnparsableRecipientRef_TreatedAsReachable_LeavesTheGuardToTheHandler()
    {
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            "not-a-typed-ref",
            NotificationChannel.Telegram,
            Substitute.For<IClientRepository>(),
            HostReachability.For(actorId: null, telegramBound: false),
            CancellationToken.None);

        Assert.True(reachable);
    }

    // #5736 — the notifications cell rendered the "Отримувач" fallback placeholder for a reminder addressed
    // to a student's own actor, even though the avatar for that same actor resolved fine: the avatar client
    // resolves any FlowOSUser, but the actor-name lookup only tried IPractitionerClient, which returns null
    // for an actor with no PractitionerProfile — exactly what a student is. ResolveActorNameAsync must also
    // try the student profile before giving up.
    private static IPractitionerClient PractitionerClientReturning(PractitionerProfileDto? profile)
    {
        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(profile));
        return practitioners;
    }

    private static IStudentClient StudentClientReturning(StudentProfileDto? profile)
    {
        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(profile));
        return students;
    }

    [Fact]
    public async Task ResolveActorNameAsync_NoPractitionerProfile_FallsBackToStudentProfile()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var studentProfile = new StudentProfileDto(
            Guid.NewGuid(), actorId.Value, "Олена Коваль", "Active", [], OnboardingSkipped: false,
            Location: null, CreatedAtUtc: DateTimeOffset.UtcNow);

        var name = await NotificationsAdminClient.ResolveActorNameAsync(
            actorId,
            PractitionerClientReturning(null),
            StudentClientReturning(studentProfile),
            CancellationToken.None);

        Assert.Equal("Олена Коваль", name);
    }

    [Fact]
    public async Task ResolveActorNameAsync_PractitionerProfilePresent_PrefersItOverStudentProfile()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var practitionerProfile = new PractitionerProfileDto(
            Guid.NewGuid(), actorId.Value, "Ігор Мельник", "igor-melnyk", "Active", [], [],
            Location: null, Bio: null, CreatedAtUtc: DateTimeOffset.UtcNow);
        var studentProfile = new StudentProfileDto(
            Guid.NewGuid(), actorId.Value, "Wrong Name", "Active", [], OnboardingSkipped: false,
            Location: null, CreatedAtUtc: DateTimeOffset.UtcNow);

        var name = await NotificationsAdminClient.ResolveActorNameAsync(
            actorId,
            PractitionerClientReturning(practitionerProfile),
            StudentClientReturning(studentProfile),
            CancellationToken.None);

        Assert.Equal("Ігор Мельник", name);
    }

    [Fact]
    public async Task ResolveActorNameAsync_NeitherProfileExists_ReturnsNull()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());

        var name = await NotificationsAdminClient.ResolveActorNameAsync(
            actorId,
            PractitionerClientReturning(null),
            StudentClientReturning(null),
            CancellationToken.None);

        Assert.Null(name);
    }

    // #5806 — StudentProfile carried no write-side guard against an email-shaped DisplayName until this
    // same change, so a demo-stand row like this one is exactly the shape the notifications cell leaked
    // on reminder rows (stand.student@demo.flowos.ua) while a sibling surface showed only the local part.
    [Fact]
    public async Task ResolveActorNameAsync_StudentProfileDisplayNameLooksLikeEmail_ReturnsTheLocalPartOnly()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var studentProfile = new StudentProfileDto(
            Guid.NewGuid(), actorId.Value, "stand.student@demo.flowos.ua", "Active", [], OnboardingSkipped: false,
            Location: null, CreatedAtUtc: DateTimeOffset.UtcNow);

        var name = await NotificationsAdminClient.ResolveActorNameAsync(
            actorId,
            PractitionerClientReturning(null),
            StudentClientReturning(studentProfile),
            CancellationToken.None);

        Assert.Equal("stand.student", name);
    }

    // A pre-#5737 practitioner row can carry the same shape.
    [Fact]
    public async Task ResolveActorNameAsync_PractitionerProfileDisplayNameLooksLikeEmail_ReturnsTheLocalPartOnly()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var practitionerProfile = new PractitionerProfileDto(
            Guid.NewGuid(), actorId.Value, "probe@example.com", "probe", "Active", [], [],
            Location: null, Bio: null, CreatedAtUtc: DateTimeOffset.UtcNow);

        var name = await NotificationsAdminClient.ResolveActorNameAsync(
            actorId,
            PractitionerClientReturning(practitionerProfile),
            StudentClientReturning(null),
            CancellationToken.None);

        Assert.Equal("probe", name);
    }
}

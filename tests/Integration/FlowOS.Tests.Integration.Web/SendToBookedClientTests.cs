// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Conversations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7451 (D24-C4/K3/K7) — «Написати записаним» through the REAL host: the booked people come from Booking, who has an account from CRM, each
/// message goes into that person's own conversation as the space, a client without an account receives nothing, and only the owner or an
/// administrator of the space can ask (so only they get the names).
/// </summary>
[Trait("Category", "RequiresContainer")]
public sealed class SendToBookedClientTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    private sealed record World(
        PublicRoutesWebFactory Factory, TenantId Studio, PlatformActorId Host, Guid SlotId, ISendToBookedClient Client, IConversationsClient Conversations)
    {
        public IServiceProvider Services => Factory.Services;
    }

    private static async Task<PlatformActorId> SeedHostAsync(IServiceProvider services, TenantId studio)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var phoneTail = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1_000_000, 9_999_999);
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create($"+38067{phoneTail}"), studio, $"{Guid.NewGuid():N}@example.com");
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        db.Users.Add(user);
        var role = await db.Roles.SingleOrDefaultAsync(r => r.Name == FlowOSRoles.Host);
        if (role is null)
        {
            role = new FlowOSRole(FlowOSRoles.Host) { NormalizedName = FlowOSRoles.Host.ToUpperInvariant() };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }

        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        return new PlatformActorId(user.Id);
    }

    private static async Task<Guid> SeedClassAsync(IServiceProvider services, TenantId studio)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var start = DateTimeOffset.UtcNow.AddDays(3);
        var slot = ScheduleSlot.Create(studio, "Вечірня віньяса", new TimeRange(start, start.AddHours(1)), 12, "Yoga", null);
        slot.OpenBooking();
        db.ScheduleSlots.Add(slot);
        await db.SaveChangesAsync();
        return slot.Id.Value;
    }

    // A class of the studio led by a person with an account (DEC-032: the roster row is linked to the actor), optionally for a given leader.
    private static async Task<Guid> SeedClassLedByAsync(IServiceProvider services, TenantId studio, PlatformActorId leader, string title, bool confidential = false)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var instructor = StudioInstructor.Create(studio, "Оксана");
        instructor.LinkActor(leader);
        db.StudioInstructors.Add(instructor);
        var start = new DateTimeOffset(2030, 1, 14, 9, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(studio, title, new TimeRange(start, start.AddHours(1)), 12, "Yoga", null, instructorId: instructor.Id);
        slot.OpenBooking();
        if (confidential)
            slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        db.ScheduleSlots.Add(slot);
        await db.SaveChangesAsync();
        return slot.Id.Value;
    }

    // A CRM client of the studio, linked to an account or not, holding a booking of the class (confirmed unless said otherwise).
    private static async Task<PlatformActorId?> BookAsync(
        IServiceProvider services, TenantId studio, Guid slotId, string name, bool withAccount, bool confirmed = true)
    {
        await using var scope = services.CreateAsyncScope();
        var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();
        var actor = withAccount ? PlatformActorId.New() : (PlatformActorId?)null;
        var client = actor is { } a
            ? Client.CreateLinked(studio, a, $"{Guid.NewGuid():N}@example.com", name)
            : Client.Create(studio, name, "Без акаунта", $"{Guid.NewGuid():N}@example.com", null, gdprConsentGiven: true);
        await clients.AddAsync(client, default);
        await clients.SaveChangesAsync(default);

        var bookings = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        var start = DateTimeOffset.UtcNow.AddDays(3);
        var booking = BookingAggregate.Create(
            studio, new BookingClientId(client.Id.Value), new BookingSlotId(slotId),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: start, nowUtc: DateTimeOffset.UtcNow);
        if (confirmed)
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        await bookings.AddAsync(booking, default);
        await bookings.SaveChangesAsync(default);
        return actor;
    }

    private async Task<World> BuildAsync()
    {
        var factory = new PublicRoutesWebFactory(world.ConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ConversationsDbContext>().Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<RelationshipsDbContext>().Database.MigrateAsync();
        }

        var studio = TenantId.New();
        var host = await SeedHostAsync(factory.Services, studio);
        var slot = await SeedClassAsync(factory.Services, studio);
        return new World(
            factory, studio, host, slot,
            factory.Services.GetRequiredService<ISendToBookedClient>(), factory.Services.GetRequiredService<IConversationsClient>());
    }

    [Fact]
    public async Task ThePreview_CountsThoseWithAnAccount_AndThoseWithout_AndNamesOnlyTheFirst()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        await BookAsync(w.Services, w.Studio, w.SlotId, "Ірина Мороз", withAccount: true);
        await BookAsync(w.Services, w.Studio, w.SlotId, "Олег Бондар", withAccount: true);
        await BookAsync(w.Services, w.Studio, w.SlotId, "Марта Коваль", withAccount: false);

        var view = (await w.Client.PreviewAsync(w.Host.Value, w.Studio.Value, w.SlotId, default)).Value!;

        Assert.Equal((2, 1), (view.WithAccount, view.WithoutAccount));
        Assert.Equal(["Ірина Мороз", "Олег Бондар"], view.Recipients.Select(r => r.Name));
    }

    [Fact]
    public async Task OnlyThoseWhoHoldASeatAreCounted_ARequestedBookingIsNotRecorded()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        await BookAsync(w.Services, w.Studio, w.SlotId, "Ірина Мороз", withAccount: true);
        await BookAsync(w.Services, w.Studio, w.SlotId, "Олег Бондар", withAccount: true, confirmed: false);

        var view = (await w.Client.PreviewAsync(w.Host.Value, w.Studio.Value, w.SlotId, default)).Value!;

        Assert.Equal(["Ірина Мороз"], view.Recipients.Select(r => r.Name));
    }

    [Fact]
    public async Task ANonAdministrator_AnotherStudiosAdministrator_AndAnotherStudiosClass_AreTheSameNotFound_AndNameNobody()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        await BookAsync(w.Services, w.Studio, w.SlotId, "Ірина Мороз", withAccount: true);
        var otherStudio = TenantId.New();
        var otherHost = await SeedHostAsync(w.Services, otherStudio);
        var otherClass = await SeedClassAsync(w.Services, otherStudio);

        var stranger = await w.Client.PreviewAsync(PlatformActorId.New().Value, w.Studio.Value, w.SlotId, default);
        var otherAdmin = await w.Client.PreviewAsync(otherHost.Value, w.Studio.Value, w.SlotId, default);
        var theirClassOnMyTenant = await w.Client.PreviewAsync(w.Host.Value, w.Studio.Value, otherClass, default);
        var sendByStranger = await w.Client.SendAsync(PlatformActorId.New().Value, w.Studio.Value, w.SlotId, "Привіт", default);

        Assert.All(
            new[] { stranger.Kind, otherAdmin.Kind, theirClassOnMyTenant.Kind, sendByStranger.Kind },
            kind => Assert.Equal(ConversationsResultKind.NotFound, kind));
        Assert.Null(stranger.Value);
        Assert.Null(otherAdmin.Value);
    }

    [Fact]
    public async Task TheLeaderOfThisClass_SeesTheBookedAndWritesToThem_ButNotTheLeaderOfAnotherClassOfTheSameSpace()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        var leader = PlatformActorId.New();
        var ledClass = await SeedClassLedByAsync(w.Services, w.Studio, leader, "Ранкова хатха");
        var otherLeader = PlatformActorId.New();
        await SeedClassLedByAsync(w.Services, w.Studio, otherLeader, "Вечірня нідра");
        var irina = (await BookAsync(w.Services, w.Studio, ledClass, "Ірина Мороз", withAccount: true))!.Value;

        var preview = await w.Client.PreviewAsync(leader.Value, w.Studio.Value, ledClass, default);
        var sent = await w.Client.SendAsync(leader.Value, w.Studio.Value, ledClass, "Беремо килимки", default);
        var otherLeaderPreview = await w.Client.PreviewAsync(otherLeader.Value, w.Studio.Value, ledClass, default);
        var otherLeaderSend = await w.Client.SendAsync(otherLeader.Value, w.Studio.Value, ledClass, "Привіт", default);

        Assert.Equal(["Ірина Мороз"], preview.Value!.Recipients.Select(r => r.Name));
        Assert.Equal(1, sent.Value!.Sent);
        var hers = Assert.Single((await w.Conversations.ListAsync(irina.Value, [], default)).Value!);
        Assert.Equal("Беремо килимки", hers.Last!.Text);
        Assert.Equal(leader.Value, hers.Last.AuthorActorId);
        Assert.Equal(ConversationsResultKind.NotFound, otherLeaderPreview.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, otherLeaderSend.Kind);
    }

    // #7673 (R3, R6, D52-X10) — the names of a confidential class are the leader's: the space gets the same NotFound as a stranger, for the preview and for the send, and the leader still sees and writes to the booked.
    [Fact]
    public async Task AConfidentialClass_IsNotFoundForTheSpace_AndStillWorksForItsLeader()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        var leader = PlatformActorId.New();
        var confidentialClass = await SeedClassLedByAsync(w.Services, w.Studio, leader, "Група підтримки", confidential: true);
        await BookAsync(w.Services, w.Studio, confidentialClass, "Ірина Мороз", withAccount: true);

        var spacePreview = await w.Client.PreviewAsync(w.Host.Value, w.Studio.Value, confidentialClass, default);
        var spaceSend = await w.Client.SendAsync(w.Host.Value, w.Studio.Value, confidentialClass, "Привіт", default);
        var leaderPreview = await w.Client.PreviewAsync(leader.Value, w.Studio.Value, confidentialClass, default);

        Assert.Equal(ConversationsResultKind.NotFound, spacePreview.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, spaceSend.Kind);
        Assert.Equal(["Ірина Мороз"], leaderPreview.Value!.Recipients.Select(r => r.Name));
    }

    // #7680 (DEC-355 item 6) — the students of a renter's class in the hall are the renter's: the owner of the hall has no list to write to and no names, the renter still does.
    [Fact]
    public async Task ARentedClass_IsNotFoundForTheOwnerOfTheHall_AndStillWorksForTheRenter()
    {
        using var factory = new PublicRoutesWebFactory(world.ConnectionString)
            .WithWebHostBuilder(b => b.UseSetting("Release:Booking:RouteByOwner", "true"));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ConversationsDbContext>().Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<RelationshipsDbContext>().Database.MigrateAsync();
        }

        var studio = TenantId.New();
        var host = await SeedHostAsync(factory.Services, studio);
        var renter = PlatformActorId.New();
        Guid rented;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            var start = new DateTimeOffset(2030, 1, 14, 9, 0, 0, TimeSpan.Zero);
            var slot = ScheduleSlot.Create(studio, "Віньяса орендарки", new TimeRange(start, start.AddHours(1)), 12, "Yoga", HallId.New(), ownedBy: SlotOwner.Practitioner(renter));
            slot.OpenBooking();
            db.ScheduleSlots.Add(slot);
            await db.SaveChangesAsync();
            rented = slot.Id.Value;
        }

        await BookAsync(factory.Services, studio, rented, "Ірина Мороз", withAccount: true);
        var client = factory.Services.GetRequiredService<ISendToBookedClient>();

        var hallPreview = await client.PreviewAsync(host.Value, studio.Value, rented, default);
        var hallSend = await client.SendAsync(host.Value, studio.Value, rented, "Привіт", default);
        var renterPreview = await client.PreviewAsync(renter.Value, studio.Value, rented, default);

        Assert.Equal(ConversationsResultKind.NotFound, hallPreview.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, hallSend.Kind);
        Assert.Equal(["Ірина Мороз"], renterPreview.Value!.Recipients.Select(r => r.Name));
    }

    [Fact]
    public async Task ABookedStudent_AndTheLeaderOfAClassOfAnotherStudio_AreNotFound()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        var leader = PlatformActorId.New();
        var ledClass = await SeedClassLedByAsync(w.Services, w.Studio, leader, "Ранкова хатха");
        var student = (await BookAsync(w.Services, w.Studio, ledClass, "Ірина Мороз", withAccount: true))!.Value;
        var otherStudio = TenantId.New();
        var foreignLeader = PlatformActorId.New();
        await SeedClassLedByAsync(w.Services, otherStudio, foreignLeader, "Чужа група");

        var asStudent = await w.Client.SendAsync(student.Value, w.Studio.Value, ledClass, "Привіт", default);
        var asForeignLeader = await w.Client.PreviewAsync(foreignLeader.Value, w.Studio.Value, ledClass, default);

        Assert.Equal(ConversationsResultKind.NotFound, asStudent.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, asForeignLeader.Kind);
    }

    [Fact]
    public async Task OneAction_GivesEachPersonWithAnAccountTheMessageInTheirOwnConversation_AndTheOthersNothing()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        var irina = (await BookAsync(w.Services, w.Studio, w.SlotId, "Ірина Мороз", withAccount: true))!.Value;
        var oleh = (await BookAsync(w.Services, w.Studio, w.SlotId, "Олег Бондар", withAccount: true))!.Value;
        await BookAsync(w.Services, w.Studio, w.SlotId, "Марта Коваль", withAccount: false);

        var sent = await w.Client.SendAsync(w.Host.Value, w.Studio.Value, w.SlotId, "Завтра беремо килимки", default);

        Assert.Equal(ConversationsResultKind.Success, sent.Kind);
        Assert.Equal((2, 1, 0), (sent.Value!.Sent, sent.Value.WithoutAccount, sent.Value.Refused.Count));

        var forIrina = (await w.Conversations.ListAsync(irina.Value, [], default)).Value!;
        var forOleh = (await w.Conversations.ListAsync(oleh.Value, [], default)).Value!;
        var onlyHers = Assert.Single(forIrina);
        var onlyHis = Assert.Single(forOleh);
        Assert.NotEqual(onlyHers.ConversationId, onlyHis.ConversationId);
        Assert.Equal(w.Studio.Value, onlyHers.CounterpartId);
        Assert.Equal("Завтра беремо килимки", onlyHers.Last!.Text);
        Assert.Equal(w.Host.Value, onlyHers.Last.AuthorActorId);
        Assert.Equal(w.Studio.Value, onlyHers.Last.WrittenForSpaceId);

        // They do not see each other: a thread holds the space's message and nothing about who else got it.
        var thread = (await w.Conversations.OpenAsync(irina.Value, [], onlyHers.ConversationId, null, default)).Value!;
        Assert.Equal(["Завтра беремо килимки"], thread.Messages.Select(m => m.Text));
        Assert.DoesNotContain("Олег", string.Concat(thread.Messages.Select(m => m.Text + m.AuthorName)));
    }

    [Fact]
    public async Task AReplyArrivesInThePersonalConversation_WhereTheSpaceSeesIt()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        var irina = (await BookAsync(w.Services, w.Studio, w.SlotId, "Ірина Мороз", withAccount: true))!.Value;
        await w.Client.SendAsync(w.Host.Value, w.Studio.Value, w.SlotId, "Завтра беремо килимки", default);
        var id = Assert.Single((await w.Conversations.ListAsync(irina.Value, [], default)).Value!).ConversationId;

        await w.Conversations.SendAsync(irina.Value, null, id, "Добре, дякую", null, default);

        var asSpace = (await w.Conversations.OpenAsync(w.Host.Value, [w.Studio.Value], id, null, default)).Value!;
        Assert.Equal(["Завтра беремо килимки", "Добре, дякую"], asSpace.Messages.Select(m => m.Text));
    }

    // #8024 — the owner of a studio, acting in a role that carries no tenant claim (the teacher facet passes NO space ids), is still the studio:
    // the thread, the list and the unread count come from the account, not from the claim of the role.
    [Fact]
    public async Task TheStudiosOwner_WithNoSpaceIdsFromTheirRole_StillSeesTheStudiosConversations_AndTheirUnread()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        var irina = (await BookAsync(w.Services, w.Studio, w.SlotId, "Ірина Мороз", withAccount: true))!.Value;
        await w.Client.SendAsync(w.Host.Value, w.Studio.Value, w.SlotId, "Завтра беремо килимки", default);
        var id = Assert.Single((await w.Conversations.ListAsync(irina.Value, [], default)).Value!).ConversationId;
        await w.Conversations.SendAsync(irina.Value, null, id, "Добре, дякую", null, default);

        var list = (await w.Conversations.ListAsync(w.Host.Value, [], default)).Value!;
        var unread = (await w.Conversations.UnreadAsync(w.Host.Value, [], default)).Value;
        var thread = (await w.Conversations.OpenAsync(w.Host.Value, [], id, null, default)).Value!;

        Assert.Equal(id, Assert.Single(list).ConversationId);
        Assert.Equal(1, unread);
        Assert.Equal(["Завтра беремо килимки", "Добре, дякую"], thread.Messages.Select(m => m.Text));
    }

    [Fact]
    public async Task AStranger_NamingTheStudioAsAHint_StillGetsNothing_AndAnotherStudiosOwnerSeesNone()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        var irina = (await BookAsync(w.Services, w.Studio, w.SlotId, "Ірина Мороз", withAccount: true))!.Value;
        await w.Client.SendAsync(w.Host.Value, w.Studio.Value, w.SlotId, "Завтра беремо килимки", default);
        var id = Assert.Single((await w.Conversations.ListAsync(irina.Value, [], default)).Value!).ConversationId;
        await w.Conversations.SendAsync(irina.Value, null, id, "Добре, дякую", null, default);
        var otherHost = await SeedHostAsync(w.Services, TenantId.New());
        var stranger = PlatformActorId.New();

        Assert.Empty((await w.Conversations.ListAsync(stranger.Value, [w.Studio.Value], default)).Value!);
        Assert.Equal(0, (await w.Conversations.UnreadAsync(stranger.Value, [w.Studio.Value], default)).Value);
        Assert.Empty((await w.Conversations.ListAsync(otherHost.Value, [w.Studio.Value], default)).Value!);
        Assert.Equal(ConversationsResultKind.NotFound, (await w.Conversations.OpenAsync(otherHost.Value, [], id, null, default)).Kind);
    }

    [Fact]
    public async Task AnEmptyMessage_IsRefusedOnce_AndNobodyIsWrittenTo()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        var irina = (await BookAsync(w.Services, w.Studio, w.SlotId, "Ірина Мороз", withAccount: true))!.Value;

        var result = await w.Client.SendAsync(w.Host.Value, w.Studio.Value, w.SlotId, "   ", default);

        Assert.Equal((ConversationsResultKind.Refused, "conversations.message_empty"), (result.Kind, result.Message));
        Assert.Empty((await w.Conversations.ListAsync(irina.Value, [], default)).Value!);
    }
}

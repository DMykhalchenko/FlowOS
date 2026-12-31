// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Conversations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7459 (A6) — the Web client behind «Вхідні», through the REAL host: the real authority (a Host account of the tenant), the real
/// CRM link between a studio and a student, the real Conversations handlers and store. What is checked is the glue — who may act
/// as a space, what «not found» and «not yours» answer, what a refused send says, and that the unread number is the list's.
/// </summary>
[Trait("Category", "RequiresContainer")]
public sealed class ConversationsClientTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    private static async Task<PlatformActorId> SeedHostAsync(IServiceProvider services, TenantId studio, string phone)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), studio, $"{Guid.NewGuid():N}@example.com");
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

    private static async Task LinkStudentAsync(IServiceProvider services, TenantId studio, PlatformActorId student)
    {
        await using var scope = services.CreateAsyncScope();
        var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();
        await clients.AddAsync(Client.CreateLinked(studio, student, $"{Guid.NewGuid():N}@example.com", "Ірина Мороз"), default);
        await clients.SaveChangesAsync(default);
    }

    private static async Task<ConversationId> StartAsync(IServiceProvider services, PlatformActorId host, TenantId studio, PlatformActorId student, string text)
    {
        await using var scope = services.CreateAsyncScope();
        var sent = await scope.ServiceProvider.GetRequiredService<SendMessageHandler>().HandleAsync(
            new SendMessageCommand(host, ConversationParty.Space(studio), ConversationParty.Person(student), text), default);
        return sent.ConversationId;
    }

    private sealed record World(PublicRoutesWebFactory Factory, TenantId Studio, PlatformActorId Host, PlatformActorId Student, IConversationsClient Client)
    {
        public IServiceProvider Services => Factory.Services;
    }

    private async Task<World> BuildAsync()
    {
        var factory = new PublicRoutesWebFactory(world.ConnectionString);

        // ScenarioWorld migrates neither this module's schema nor Relationships' (where the people's profiles, and so their names,
        // live); the app does both at startup (Program.cs), which this host skips.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ConversationsDbContext>().Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<RelationshipsDbContext>().Database.MigrateAsync();
        }

        var studio = TenantId.New();
        var phoneTail = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1_000_000, 9_999_999);
        var host = await SeedHostAsync(factory.Services, studio, $"+38067{phoneTail}");
        var student = PlatformActorId.New();
        await LinkStudentAsync(factory.Services, studio, student);
        return new World(factory, studio, host, student, factory.Services.GetRequiredService<IConversationsClient>());
    }

    [Fact]
    public async Task TheStudentSeesTheSpaceThatWroteToThem_AndWhoWroteForIt()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Нагадуємо про оплату");

        var result = await world_.Client.ListAsync(world_.Student.Value, [], default);

        var row = Assert.Single(result.Value!);
        Assert.Equal(ConversationCounterpartKind.Space, row.CounterpartKind);
        Assert.Equal(world_.Studio.Value, row.CounterpartId);
        Assert.Equal(1, row.UnreadCount);
        Assert.NotNull(row.Last);
        Assert.Equal(world_.Host.Value, row.Last.AuthorActorId);
        Assert.Equal(world_.Studio.Value, row.Last.WrittenForSpaceId);
        Assert.False(row.Last.IsMine);
        Assert.Equal("Нагадуємо про оплату", row.Last.Text);
    }

    // #8024 (owner ruling 2026-10-18): the inbox is counted by PERSON. This test used to pin the opposite — the host saw the space's conversations only
    // when the space was NAMED by the role they were in (the tenant claim), so a host in the teacher facet saw nothing of their own studio. The spaces
    // now come from the account: naming the studio changes nothing for its owner, and a stranger who names it still gets nothing.
    [Fact]
    public async Task TheHostSeesTheSpacesConversations_WhetherOrNotTheirRoleNamesTheSpace_AndAStrangerNamingItSeesNone()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");

        var unnamed = await world_.Client.ListAsync(world_.Host.Value, [], default);
        var asSpace = await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default);
        var stranger = await world_.Client.ListAsync(PlatformActorId.New().Value, [world_.Studio.Value], default);

        Assert.Equal(Assert.Single(asSpace.Value!).ConversationId, Assert.Single(unnamed.Value!).ConversationId);
        var row = Assert.Single(asSpace.Value!);
        Assert.Equal(ConversationCounterpartKind.Person, row.CounterpartKind);
        Assert.Equal(world_.Student.Value, row.CounterpartId);
        Assert.Equal(world_.Studio.Value, row.ActingForSpaceId);
        Assert.Equal(ConversationRelation.StudentOfThisSpace, row.Relation);
        Assert.True(row.Last!.IsMine);
        Assert.Empty(stranger.Value!);
    }

    [Fact]
    public async Task ASpaceNamedByAPersonWhoIsNotInIt_IsDropped_NotTrusted()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");
        var outsider = PlatformActorId.New();

        var result = await world_.Client.ListAsync(outsider.Value, [world_.Studio.Value], default);
        var open = await world_.Client.OpenAsync(outsider.Value, [world_.Studio.Value], Guid.NewGuid(), null, default);

        Assert.Empty(result.Value!);
        Assert.Equal(ConversationsResultKind.NotFound, open.Kind);
    }

    [Fact]
    public async Task NotFoundAndNotYours_AreTheSameAnswer()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");

        var theirs = await world_.Client.OpenAsync(PlatformActorId.New().Value, [], id.Value, null, default);
        var nowhere = await world_.Client.OpenAsync(world_.Student.Value, [], Guid.NewGuid(), null, default);
        var mine = await world_.Client.OpenAsync(world_.Student.Value, [], id.Value, null, default);

        Assert.Equal(ConversationsResultKind.NotFound, theirs.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, nowhere.Kind);
        Assert.Equal(ConversationsResultKind.Success, mine.Kind);
    }

    [Fact]
    public async Task ASendFromTheSpacesSide_IsRefusedForAPersonWhoIsNotInIt_AndWorksForOneWhoIs()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");

        var notIn = await world_.Client.SendAsync(PlatformActorId.New().Value, world_.Studio.Value, id.Value, "Hi", null, default);
        var admin = await world_.Client.SendAsync(world_.Host.Value, world_.Studio.Value, id.Value, "Друге повідомлення", null, default);

        Assert.Equal(ConversationsResultKind.NotFound, notIn.Kind);
        Assert.Equal(ConversationsResultKind.Success, admin.Kind);

        var thread = await world_.Client.OpenAsync(world_.Student.Value, [], id.Value, null, default);
        Assert.Equal(["Привіт", "Друге повідомлення"], thread.Value!.Messages.Select(m => m.Text));
    }

    private static async Task<Guid> SeedClassAsync(IServiceProvider services, TenantId studio, bool byInvitation)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var start = DateTimeOffset.UtcNow.AddDays(3);
        var slot = ScheduleSlot.Create(
            studio, byInvitation ? "Особисте заняття" : "Вечірня віньяса", new TimeRange(start, start.AddHours(1)), byInvitation ? 1 : 12, "Yoga", null,
            eventType: byInvitation ? ScheduleEventType.Individual : ScheduleEventType.Class, byInvitation: byInvitation);
        slot.OpenBooking();
        db.ScheduleSlots.Add(slot);
        await db.SaveChangesAsync();
        return slot.Id.Value;
    }

    // #7874 (INV-PRIV-003) — a class is attached only by somebody with a right to it, and a missing class and a class the sender has no right
    // to are ONE refusal; nothing is stored for a refused send.
    [Fact]
    public async Task AClassTheSenderHasNoRightTo_IsRefusedWithOneKey_WhetherOrNotItExists_AndNothingIsStored()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");
        var existing = await SeedClassAsync(world_.Services, world_.Studio, byInvitation: false);

        var notBooked = await world_.Client.SendAsync(world_.Student.Value, null, id.Value, "Дивись", new ConversationContextRef("class", existing), default);
        var missing = await world_.Client.SendAsync(world_.Student.Value, null, id.Value, "Дивись", new ConversationContextRef("class", Guid.NewGuid()), default);
        var unknownKind = await world_.Client.SendAsync(world_.Student.Value, null, id.Value, "Дивись", new ConversationContextRef("order", existing), default);

        Assert.Equal((ConversationsResultKind.Refused, "conversations.context_not_permitted"), (notBooked.Kind, notBooked.Message));
        Assert.Equal((notBooked.Kind, notBooked.Message), (missing.Kind, missing.Message));
        Assert.Equal((ConversationsResultKind.Refused, "conversations.context_invalid"), (unknownKind.Kind, unknownKind.Message));
        var thread = (await world_.Client.OpenAsync(world_.Student.Value, [], id.Value, null, default)).Value!;
        Assert.Equal(["Привіт"], thread.Messages.Select(m => m.Text));
    }

    [Fact]
    public async Task TheSpaceAttachesItsOwnClass_AndTheStudentSeesItsCard_WhenItIsPublic()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");
        var classId = await SeedClassAsync(world_.Services, world_.Studio, byInvitation: false);

        var sent = await world_.Client.SendAsync(world_.Host.Value, world_.Studio.Value, id.Value, "Чекаємо вас", new ConversationContextRef("class", classId), default);

        Assert.Equal(ConversationsResultKind.Success, sent.Kind);
        var forStudent = (await world_.Client.OpenAsync(world_.Student.Value, [], id.Value, null, default)).Value!.Messages[^1];
        Assert.Equal("class", forStudent.Card!.Kind);
        Assert.Equal("Вечірня віньяса", forStudent.Card.Class!.Title);
        Assert.Null((await world_.Client.OpenAsync(world_.Student.Value, [], id.Value, null, default)).Value!.Messages[0].Card);
    }

    [Fact]
    public async Task AnInvitationOnlyClassAttachedBytheSpace_IsTheUnavailableLabelToAStudentNotBookedInIt_AndACardToTheSpace()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");
        var classId = await SeedClassAsync(world_.Services, world_.Studio, byInvitation: true);
        await world_.Client.SendAsync(world_.Host.Value, world_.Studio.Value, id.Value, "Для вас", new ConversationContextRef("class", classId), default);

        var student = (await world_.Client.OpenAsync(world_.Student.Value, [], id.Value, null, default)).Value!.Messages[^1];
        var host = (await world_.Client.OpenAsync(world_.Host.Value, [world_.Studio.Value], id.Value, null, default)).Value!.Messages[^1];

        Assert.NotNull(student.Card);
        Assert.Null(student.Card.Class);
        Assert.Equal("Особисте заняття", host.Card!.Class!.Title);
    }

    [Fact]
    public async Task AnEmptyMessage_IsRefusedWithItsKey_NotThrown()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");

        var result = await world_.Client.SendAsync(world_.Student.Value, null, id.Value, "   ", null, default);

        Assert.Equal(ConversationsResultKind.Refused, result.Kind);
        Assert.Equal("conversations.message_empty", result.Message);
    }

    [Fact]
    public async Task TheThread_ShowsOldestFirst_WithTheAuthorOnEveryMessageWrittenForTheSpace_AndMineMarked()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Від простору");
        await world_.Client.SendAsync(world_.Student.Value, null, id.Value, "Від учениці", null, default);

        var thread = (await world_.Client.OpenAsync(world_.Student.Value, [], id.Value, null, default)).Value!;

        Assert.Equal(["Від простору", "Від учениці"], thread.Messages.Select(m => m.Text));
        var forSpace = thread.Messages[0];
        Assert.Equal(world_.Host.Value, forSpace.AuthorActorId);
        Assert.Equal(world_.Studio.Value, forSpace.WrittenForSpaceId);
        Assert.False(forSpace.IsMine);
        Assert.False(forSpace.FromMySide);
        Assert.True(thread.Messages[1].IsMine);
        Assert.True(thread.Messages[1].FromMySide);
        Assert.False(thread.HasOlder);
    }

    // The page token comes back from the browser, so it is input. One out of range used to throw out of the constructor of an
    // instant; none of these may throw, and each gives the newest page.
    [Theory]
    [InlineData("garbage")]
    [InlineData("")]
    [InlineData("ffffffffffffffff.0123456789abcdef0123456789abcdef")]
    [InlineData("-1.0123456789abcdef0123456789abcdef")]
    [InlineData("1.not-a-guid")]
    public async Task ABadPageToken_IsNoCursor_NotAnException(string token)
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");

        var thread = await world_.Client.OpenAsync(world_.Student.Value, [], id.Value, token, default);

        Assert.Equal(ConversationsResultKind.Success, thread.Kind);
        Assert.Equal(["Привіт"], thread.Value!.Messages.Select(m => m.Text));
    }

    [Fact]
    public async Task ARedactedMessage_IsMarkedRedacted_NotGuessedFromAnEmptyText()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Це буде затерто");
        await using (var scope = world_.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.Queries.IConversationRepository>()
                .RedactMessagesOnBehalfOfAsync(ConversationParty.Space(world_.Studio), default);

        var thread = (await world_.Client.OpenAsync(world_.Student.Value, [], id.Value, null, default)).Value!;

        var message = Assert.Single(thread.Messages);
        Assert.True(message.IsRedacted);
        Assert.Equal(string.Empty, message.Text);
    }

    [Fact]
    public async Task MarkingRead_ClearsTheUnread_AndTheNumberIsTheListsNotMore()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var id = await StartAsync(world_.Services, world_.Host, world_.Studio, world_.Student, "Привіт");

        var before = await world_.Client.UnreadAsync(world_.Student.Value, [], default);
        var list = await world_.Client.ListAsync(world_.Student.Value, [], default);
        await world_.Client.MarkReadAsync(world_.Student.Value, null, id.Value, DateTimeOffset.UtcNow.AddMinutes(1), default);
        var after = await world_.Client.UnreadAsync(world_.Student.Value, [], default);

        Assert.Equal(1, before.Value);
        Assert.Equal(list.Value!.Count(r => r.UnreadCount > 0), before.Value);
        Assert.Equal(0, after.Value);
    }

    // #7450 slice 3 — «Написати» from a card, through the real host: the right to act for the space and the basis are the SERVER's, `as` is a hint.
    [Fact]
    public async Task APairWithNoThread_IsPrepared_WithTheNames_AndTheFirstSendCreatesTheThread()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;

        var prepared = await world_.Client.PrepareNewAsync(world_.Host.Value, world_.Studio.Value, world_.Student.Value, default);
        Assert.Equal(ConversationsResultKind.Success, prepared.Kind);
        Assert.Null(prepared.Value!.ExistingConversationId);
        Assert.Empty((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);

        var started = await world_.Client.StartAsync(world_.Host.Value, world_.Studio.Value, world_.Student.Value, "Привіт!", default);

        Assert.Equal(ConversationsResultKind.Success, started.Kind);
        var thread = Assert.Single((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);
        Assert.Equal(started.Value, thread.ConversationId);
        var again = await world_.Client.PrepareNewAsync(world_.Host.Value, world_.Studio.Value, world_.Student.Value, default);
        Assert.Equal(started.Value, again.Value!.ExistingConversationId);
    }

    [Fact]
    public async Task AForgedSpaceHint_AStranger_AndAPersonWithNoBasis_AreOneAnswer_AndStoreNothing()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var stranger = PlatformActorId.New();
        var nobody = PlatformActorId.New();

        var notInTheSpace = await world_.Client.PrepareNewAsync(stranger.Value, world_.Studio.Value, world_.Student.Value, default);
        var noBasis = await world_.Client.PrepareNewAsync(world_.Host.Value, world_.Studio.Value, nobody.Value, default);
        var toSelf = await world_.Client.PrepareNewAsync(world_.Host.Value, null, world_.Host.Value, default);
        var forged = await world_.Client.StartAsync(stranger.Value, world_.Studio.Value, world_.Student.Value, "Я від студії", default);
        var noBasisStart = await world_.Client.StartAsync(world_.Host.Value, world_.Studio.Value, nobody.Value, "Привіт", default);

        Assert.Equal(ConversationsResultKind.NotFound, notInTheSpace.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, noBasis.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, toSelf.Kind);
        Assert.Equal(ConversationsResultKind.Refused, forged.Kind);
        Assert.Equal(ConversationsResultKind.Refused, noBasisStart.Kind);
        Assert.Empty((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);
        Assert.Empty((await world_.Client.ListAsync(world_.Student.Value, [], default)).Value!);
    }
    private static async Task<PlatformActorId> SeedLinkedInstructorAsync(IServiceProvider services, TenantId studio)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var teacher = PlatformActorId.New();
        var instructor = StudioInstructor.Create(studio, "Олена Ковальчук");
        instructor.LinkActor(teacher);
        db.StudioInstructors.Add(instructor);
        await db.SaveChangesAsync();
        return teacher;
    }

    // #13950 — before the first message the head shows the same picture as after it: the person's photo, the space's logo.
    [Fact]
    public async Task APairWithNoThread_IsPreparedWithThePhotoOfThePerson_AndTheLogoOfTheSpace_AndWithoutOneWhenThereIsNone()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var teacher = await SeedLinkedInstructorAsync(world_.Services, world_.Studio);
        var phoneTail = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1_000_000, 9_999_999);
        var pictured = await SeedHostAsync(world_.Services, TenantId.New(), $"+38063{phoneTail}");
        await LinkStudentAsync(world_.Services, world_.Studio, pictured);
        await using (var scope = world_.Services.CreateAsyncScope())
        {
            var platformDb = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            (await platformDb.Users.SingleAsync(u => u.Id == pictured.Value)).SetAvatar("faces/a.webp");
            var studio = FlowOS.Modules.Platform.Domain.Tenants.Tenant.Create(world_.Studio, "Простір Дихання", $"dykhannia-{Guid.NewGuid():N}");
            studio.SetLogo("logos/s.webp");
            platformDb.Tenants.Add(studio);
            await platformDb.SaveChangesAsync();
        }

        var person = await world_.Client.PrepareNewAsync(world_.Host.Value, world_.Studio.Value, pictured.Value, default);
        var faceless = await world_.Client.PrepareNewAsync(world_.Host.Value, world_.Studio.Value, world_.Student.Value, default);
        var space = await world_.Client.PrepareNewWithSpaceAsync(teacher.Value, world_.Studio.Value, default);

        Assert.Equal("faces/a.webp", person.Value!.CounterpartAvatarRef);
        Assert.Equal(ConversationsResultKind.Success, faceless.Kind);
        Assert.Null(faceless.Value!.CounterpartAvatarRef);
        Assert.Equal("logos/s.webp", space.Value!.CounterpartAvatarRef);
    }

    // #9400 layer 9 — «Написати» on a collaboration card: a teacher writes to the SPACE as themselves, and the space's host reads it as the space.
    [Fact]
    public async Task ATeacherWhoLeadsInTheSpace_IsPreparedWithTheSpacesName_AndTheFirstSendCreatesAThreadTheHostSees()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var teacher = await SeedLinkedInstructorAsync(world_.Services, world_.Studio);

        var prepared = await world_.Client.PrepareNewWithSpaceAsync(teacher.Value, world_.Studio.Value, default);
        Assert.Equal(ConversationsResultKind.Success, prepared.Kind);
        Assert.Null(prepared.Value!.ExistingConversationId);
        Assert.Empty((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);

        var started = await world_.Client.StartWithSpaceAsync(teacher.Value, world_.Studio.Value, "Добрий день!", null, default);

        Assert.Equal(ConversationsResultKind.Success, started.Kind);
        var seenByHost = Assert.Single((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);
        Assert.Equal(started.Value, seenByHost.ConversationId);
        var again = await world_.Client.PrepareNewWithSpaceAsync(teacher.Value, world_.Studio.Value, default);
        Assert.Equal(started.Value, again.Value!.ExistingConversationId);
    }

    private static async Task SeedProfileAsync(IServiceProvider services, PlatformActorId actor, string name, string slug, bool active)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        var profile = PractitionerProfile.Create(actor, name);
        profile.SetSlug(PractitionerSlug.From(slug));
        if (active)
        {
            profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Water));
            profile.Activate();
        }

        db.PractitionerProfiles.Add(profile);
        await db.SaveChangesAsync();
    }

    // #12156 layer 5b (board ChatSeekResponse): the teacher's profile as the card of the first message. Only their own, only while it can be shown; the host reads it as a card with the name and the public link.
    [Fact]
    public async Task ATeacherAttachesOnlyTheirOwnShowableProfile_AndTheHostReadsItAsACard()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var teacher = await SeedLinkedInstructorAsync(world_.Services, world_.Studio);
        var other = PlatformActorId.New();
        var tag = Guid.NewGuid().ToString("N")[..8];
        await SeedProfileAsync(world_.Services, teacher, $"Own{tag}", $"own-{tag}", active: true);
        await SeedProfileAsync(world_.Services, other, $"Other{tag}", $"other-{tag}", active: true);

        var theirs = await world_.Client.StartWithSpaceAsync(teacher.Value, world_.Studio.Value, "Хай", new ConversationContextRef("teacher", other.Value), default);
        Assert.Equal(ConversationsResultKind.Refused, theirs.Kind);
        Assert.Empty((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);

        var own = await world_.Client.StartWithSpaceAsync(teacher.Value, world_.Studio.Value, "Відгукуюсь", new ConversationContextRef("teacher", teacher.Value), default);
        Assert.Equal(ConversationsResultKind.Success, own.Kind);

        var thread = await world_.Client.OpenAsync(world_.Host.Value, [world_.Studio.Value], own.Value, null, default);
        var card = Assert.Single(thread.Value!.Messages).Card;
        Assert.Equal("teacher", card!.Kind);
        Assert.Equal($"Own{tag}", card.Teacher!.DisplayName);
        Assert.Equal($"own-{tag}", card.Teacher.Slug);
    }

    [Fact]
    public async Task AProfileThatCannotBeShown_IsNotAttached_AndOneThatStopsBeingShown_ReadsAsUnavailable()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var teacher = await SeedLinkedInstructorAsync(world_.Services, world_.Studio);
        var tag = Guid.NewGuid().ToString("N")[..8];
        await SeedProfileAsync(world_.Services, teacher, $"Draft{tag}", $"draft-{tag}", active: false);

        var refused = await world_.Client.StartWithSpaceAsync(teacher.Value, world_.Studio.Value, "Хай", new ConversationContextRef("teacher", teacher.Value), default);
        var unknown = await world_.Client.StartWithSpaceAsync(teacher.Value, world_.Studio.Value, "Хай", new ConversationContextRef("pet", teacher.Value), default);

        Assert.Equal(ConversationsResultKind.Refused, refused.Kind);
        Assert.Equal(ConversationsResultKind.Refused, unknown.Kind);
        Assert.Empty((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);
        Assert.Null(await world_.Client.GetOwnTeacherCardAsync(teacher.Value, default));
    }

    // DEC-425 (D52-X28, #11550 layer 2) — through the REAL host: a space's host writes to «Підтримка FlowOS» as the space, a stranger cannot, the thread is the
    // space's own, and what an operator writes back reaches the space with the platform's id and the operator's FIRST name — never the operator's id.
    [Fact]
    public async Task ASpacesHostWritesToSupport_TheThreadIsTheSpacesOwn_AndTheOperatorsIdNeverReachesIt()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var stranger = PlatformActorId.New();

        var sent = await world_.Client.SendToSupportAsync(world_.Host.Value, world_.Studio.Value, "Підписка не оновилась", default);
        var refused = await world_.Client.SendToSupportAsync(stranger.Value, world_.Studio.Value, "Привіт", default);
        Assert.Equal(ConversationsResultKind.Success, sent.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, refused.Kind);

        // The operator side is layer 4; here the operator's answer is written through the aggregate, as that layer will store it.
        var operatorId = PlatformActorId.New();
        await using (var scope = world_.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.Queries.IConversationRepository>();
            var conversation = (await repository.FindByPairAsync(ConversationParty.Space(world_.Studio), ConversationParty.Platform, default))!;
            await repository.AddMessageAsync(
                conversation.Send(operatorId, ConversationParty.Platform, "Ми виправили оплату", WriteBasis.Support, new DateTimeOffset(2099, 1, 1, 12, 0, 0, TimeSpan.Zero)), default);
            await repository.SaveChangesAsync(default);
        }

        var row = Assert.Single((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);
        Assert.Equal(ConversationCounterpartKind.Platform, row.CounterpartKind);
        Assert.Equal(ConversationParty.PlatformId, row.CounterpartId);
        Assert.Null(row.CounterpartName);
        Assert.Equal(world_.Studio.Value, row.ActingForSpaceId);
        Assert.Equal(sent.Value, row.ConversationId);
        Assert.NotNull(row.Last);
        Assert.Equal(ConversationParty.PlatformId, row.Last.AuthorActorId);
        Assert.False(row.Last.IsMine);

        var thread = (await world_.Client.OpenAsync(world_.Host.Value, [world_.Studio.Value], sent.Value, null, default)).Value!;
        Assert.Equal(["Підписка не оновилась", "Ми виправили оплату"], thread.Messages.Select(m => m.Text).ToArray());
        Assert.All(thread.Messages, m => Assert.NotEqual(operatorId.Value, m.AuthorActorId));
        Assert.Equal(ConversationParty.PlatformId, thread.Messages[1].AuthorActorId);

        // A stranger sees nothing of the space's thread, and the host's own person list does not carry it.
        Assert.Empty((await world_.Client.ListAsync(stranger.Value, [world_.Studio.Value], default)).Value!);
    }

    // D52-X60 (#12102 layer 4): the founder's welcome reaches the person's pane as a welcome — the kind is what drops the operator's prefix — and, like an operator's answer,
    // it is the platform's, never the founder's own id.
    [Fact]
    public async Task TheFoundersWelcome_ReachesThePersonAsAWelcome_InThePlatformsName()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var founder = PlatformActorId.New();

        await using (var scope = world_.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<PostWelcomeHandler>()
                .HandleAsync(new PostWelcomeCommand(world_.Student, founder, WelcomeKind.Student, "Вітаємо у FlowOS!"), default);
        var sent = await world_.Client.SendToSupportAsync(world_.Student.Value, null, "Дякую", default);
        Assert.Equal(ConversationsResultKind.Success, sent.Kind);

        var thread = (await world_.Client.OpenAsync(world_.Student.Value, [], sent.Value, null, default)).Value!;
        Assert.Equal(
            [("Вітаємо у FlowOS!", MessageKind.WelcomeStudent), ("Дякую", MessageKind.Regular)],
            thread.Messages.Select(m => (m.Text, m.Kind)).ToArray());
        Assert.Equal(ConversationParty.PlatformId, thread.Messages[0].AuthorActorId);
        Assert.All(thread.Messages, m => Assert.NotEqual(founder.Value, m.AuthorActorId));
    }

    // DEC-425 (#11550 layer 2, screen half) — the pane before the first message to support: no thread yet answers with the space's name for the empty stream, an existing thread
    // answers with its id (never a second one, D24-Q3), and a space the reader is not in is one answer, NotFound.
    [Fact]
    public async Task PreparingASupportThread_OpensTheExistingOne_NamesTheSpace_AndRefusesAStranger()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var stranger = PlatformActorId.New();
        await using (var seed = world_.Services.CreateAsyncScope())
        {
            var platformDb = seed.ServiceProvider.GetRequiredService<PlatformDbContext>();
            platformDb.Tenants.Add(FlowOS.Modules.Platform.Domain.Tenants.Tenant.Create(world_.Studio, "Простір Дихання", $"dykhannia-{Guid.NewGuid():N}"));
            await platformDb.SaveChangesAsync();
        }

        var none = await world_.Client.PrepareNewSupportAsync(world_.Student.Value, null, default);
        Assert.Equal(ConversationsResultKind.Success, none.Kind);
        Assert.Null(none.Value!.ExistingConversationId);

        var noneForSpace = await world_.Client.PrepareNewSupportAsync(world_.Host.Value, world_.Studio.Value, default);
        Assert.Null(noneForSpace.Value!.ExistingConversationId);
        Assert.Equal("Простір Дихання", noneForSpace.Value.SpaceName);

        Assert.Equal(ConversationsResultKind.NotFound, (await world_.Client.PrepareNewSupportAsync(stranger.Value, world_.Studio.Value, default)).Kind);

        var started = await world_.Client.SendToSupportAsync(world_.Student.Value, null, "Оплатила, а запису немає", default);
        Assert.Equal(started.Value, (await world_.Client.PrepareNewSupportAsync(world_.Student.Value, null, default)).Value!.ExistingConversationId);
        Assert.Null((await world_.Client.PrepareNewSupportAsync(world_.Host.Value, world_.Studio.Value, default)).Value!.ExistingConversationId);

        var row = Assert.Single((await world_.Client.ListAsync(world_.Student.Value, [], default)).Value!);
        Assert.Equal(ConversationCounterpartKind.Platform, row.CounterpartKind);
        Assert.Null(row.CounterpartName);
    }

    // #7555 layer 8 / #11550 layer 5 (D34-K7, D52-X40, DEC-425) — «Написати власнику» through the REAL host: the operator's message lands in the space's own thread
    // for its host to read as the platform, the reason is the Audit's and never in the message, and a write with no reason sends nothing and records nothing.
    [Fact]
    public async Task AnOperatorWritesToAStudiosOwners_TheHostReadsItAsThePlatform_AndTheReasonIsOnlyInTheAudit()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var operatorId = Guid.NewGuid();
        var admin = world_.Services.GetRequiredService<FlowOS.Web.Platform.IStudiosAdminClient>();
        const string reason = "Оплата тарифу не пройшла двічі — нагадати";
        await using (var seed = world_.Services.CreateAsyncScope())
        {
            var platformDb = seed.ServiceProvider.GetRequiredService<PlatformDbContext>();
            platformDb.Tenants.Add(FlowOS.Modules.Platform.Domain.Tenants.Tenant.Create(world_.Studio, "Студія Рух", $"rukh-{Guid.NewGuid():N}"));
            await platformDb.SaveChangesAsync();
        }

        var refused = await admin.WriteToOwnerAsync(world_.Studio.Value, "Привіт", "коротко", operatorId.ToString(), default);
        Assert.False(refused.Ok);
        Assert.Equal("tenant.reason_required", refused.Error);
        Assert.Empty((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);

        var written = await admin.WriteToOwnerAsync(world_.Studio.Value, "Добрий день! Оплата не пройшла.", reason, operatorId.ToString(), default);
        Assert.True(written.Ok, written.Error);

        var row = Assert.Single((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);
        Assert.Equal(ConversationCounterpartKind.Platform, row.CounterpartKind);
        Assert.Equal(written.Value, row.ConversationId);
        Assert.Equal(1, row.UnreadCount);
        Assert.Equal(ConversationParty.PlatformId, row.Last!.AuthorActorId);
        Assert.NotEqual(operatorId, row.Last.AuthorActorId);
        Assert.DoesNotContain(reason, row.Last.Text, StringComparison.Ordinal);

        await using var scope = world_.Services.CreateAsyncScope();
        var entries = await scope.ServiceProvider
            .GetRequiredService<FlowOS.Modules.Platform.Application.Audit.IOperatorAuditRepository>()
            .ListAsync(new FlowOS.Modules.Platform.Application.Audit.OperatorAuditFilter(Action: FlowOS.Modules.Platform.Domain.Audit.OperatorAuditActions.StudiosWriteToOwner, SubjectId: world_.Studio.Value), 0, 50, default);
        var entry = Assert.Single(entries, e => e.Action == FlowOS.Modules.Platform.Domain.Audit.OperatorAuditActions.StudiosWriteToOwner);
        Assert.Equal(reason, entry.Reason);
        Assert.Equal(world_.Studio.Value, entry.SubjectId);
    }

    [Fact]
    public async Task AWriteToASpace_ByAStranger_ByItsOwnHost_OrToAMissingSpace_IsOneAnswer_AndStoresNothing()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var stranger = PlatformActorId.New();
        var teacherOfAnotherSpace = await SeedLinkedInstructorAsync(world_.Services, TenantId.New());

        var strangerPrepared = await world_.Client.PrepareNewWithSpaceAsync(stranger.Value, world_.Studio.Value, default);
        var otherSpacesTeacher = await world_.Client.PrepareNewWithSpaceAsync(teacherOfAnotherSpace.Value, world_.Studio.Value, default);
        var hostToOwnSpace = await world_.Client.PrepareNewWithSpaceAsync(world_.Host.Value, world_.Studio.Value, default);
        var missingSpace = await world_.Client.PrepareNewWithSpaceAsync(stranger.Value, Guid.NewGuid(), default);
        var strangerStarted = await world_.Client.StartWithSpaceAsync(stranger.Value, world_.Studio.Value, "Привіт", null, default);
        var hostStarted = await world_.Client.StartWithSpaceAsync(world_.Host.Value, world_.Studio.Value, "Сам собі", null, default);

        Assert.All([strangerPrepared.Kind, otherSpacesTeacher.Kind, hostToOwnSpace.Kind, missingSpace.Kind, hostStarted.Kind],
            kind => Assert.Equal(ConversationsResultKind.NotFound, kind));
        Assert.Equal(ConversationsResultKind.Refused, strangerStarted.Kind);
        Assert.Empty((await world_.Client.ListAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!);
        Assert.Empty((await world_.Client.ListAsync(stranger.Value, [], default)).Value!);
    }
    // #9400 (board NewChat) — the picker's list, through the real host: the space's linked students and the teachers who lead in it, each once, named by
    // the space's own records; the reader is asked as a space, never on the caller's word.
    [Fact]
    public async Task TheHostOfASpace_ListsItsStudentsAndTeachers_AndNoOneElse()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var teacher = await SeedLinkedInstructorAsync(world_.Services, world_.Studio);
        await SeedLinkedInstructorAsync(world_.Services, TenantId.New());

        var listed = await world_.Client.ListNewChatCandidatesAsync(world_.Host.Value, [world_.Studio.Value], default);

        Assert.Equal(ConversationsResultKind.Success, listed.Kind);
        Assert.Equal(
            [(teacher.Value, FlowOS.BuildingBlocks.Application.Platform.SpaceWriteCandidateKind.Teacher), (world_.Student.Value, FlowOS.BuildingBlocks.Application.Platform.SpaceWriteCandidateKind.Student)],
            listed.Value!.Select(c => (c.PersonId, c.Kind)));
        Assert.All(listed.Value!, c => Assert.Equal(world_.Studio.Value, c.SpaceId));
        Assert.DoesNotContain(listed.Value!, c => c.PersonId == world_.Host.Value);
    }

    [Fact]
    public async Task AReaderWhoIsInNoSpace_OrForgesTheSpaceHint_GetsAnEmptyList()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var stranger = PlatformActorId.New();

        var forged = await world_.Client.ListNewChatCandidatesAsync(stranger.Value, [world_.Studio.Value], default);
        var none = await world_.Client.ListNewChatCandidatesAsync(stranger.Value, [], default);
        var student = await world_.Client.ListNewChatCandidatesAsync(world_.Student.Value, [world_.Studio.Value], default);

        Assert.Empty(forged.Value!);
        Assert.Empty(none.Value!);
        Assert.Empty(student.Value!);
    }

    // #9400 (DEC-397 item 6) — the mentions of a team message, on the real store: the migration's `uuid[]` column round-trips the chosen ids, a person who is no member is dropped, and erasing
    // a person takes their id out of what others wrote of them and clears what they themselves mentioned.
    [Fact]
    public async Task TeamMentions_RoundTrip_DropANonMember_AndErasureClearsThemBothWays()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var teacher = await SeedLinkedInstructorAsync(world_.Services, world_.Studio);

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            var sent = await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.Commands.PostTeamMessageHandler>().HandleAsync(
                new FlowOS.Modules.Conversations.Application.Commands.PostTeamMessageCommand(
                    world_.Host, world_.Studio, "@Марія, @Ірина", Mentions: [teacher, world_.Student, teacher]), default);

            Assert.Equal([teacher.Value], sent.Mentions);
        }

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConversationsDbContext>();
            var stored = await db.TeamMessages.AsNoTracking().SingleAsync(m => m.TenantId == world_.Studio);
            Assert.Equal([teacher.Value], stored.MentionedActorIds);
        }

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            var teams = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.Queries.ITeamConversationRepository>();
            Assert.Equal(1, await teams.ClearMentionsOfAsync(teacher, default));
        }

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConversationsDbContext>();
            Assert.Empty((await db.TeamMessages.AsNoTracking().SingleAsync(m => m.TenantId == world_.Studio)).MentionedActorIds);
        }
    }

    [Fact]
    public async Task ErasingTheAuthor_ClearsWhatTheyMentioned_AndTheirWordsAreRedacted()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var teacher = await SeedLinkedInstructorAsync(world_.Services, world_.Studio);

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.Commands.PostTeamMessageHandler>().HandleAsync(
                new FlowOS.Modules.Conversations.Application.Commands.PostTeamMessageCommand(teacher, world_.Studio, "@Хост", Mentions: [world_.Host]), default);
        }

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.Commands.ErasePersonHandler>()
                .HandleAsync(new FlowOS.Modules.Conversations.Application.Commands.ErasePersonCommand(teacher), default);
        }

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConversationsDbContext>();
            var stored = await db.TeamMessages.AsNoTracking().SingleAsync(m => m.TenantId == world_.Studio);
            Assert.True(stored.IsRedacted);
            Assert.Empty(stored.MentionedActorIds);
        }
    }
    // #9400 (DEC-397 item 6, board NotifSettingsTeam) — the person's own choice of how the team chats notify them, on the real store: the migration's table, a member who reads the default and chooses,
    // a student who is never in a team chat (the read is null, the write NotFound, no row), the bulk read the push handlers use, and erasure.
    [Fact]
    public async Task TeamChatSetting_ADefaultThenAChoice_ForAMember_NeverForAStudent_AndErasureRemovesIt()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var settings = world_.Factory.Services.GetRequiredService<FlowOS.Web.Conversations.ITeamChatSettingsClient>();
        var studio = new[] { world_.Studio.Value };

        Assert.Equal(FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.MentionsOnly, await settings.GetAsync(world_.Host.Value, studio, default));

        var saved = await settings.SetAsync(world_.Host.Value, studio, FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.All, default);
        Assert.Equal(ConversationsResultKind.Success, saved.Kind);
        Assert.Equal(FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.All, await settings.GetAsync(world_.Host.Value, studio, default));

        // A student is in no team chat: nothing is drawn for them, nothing is stored, and the refusal says nothing about a team chat existing.
        Assert.Null(await settings.GetAsync(world_.Student.Value, studio, default));
        Assert.Equal(ConversationsResultKind.NotFound, (await settings.SetAsync(world_.Student.Value, studio, FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.Muted, default)).Kind);

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.Queries.ITeamChatSettingRepository>();
            var levels = await repo.LevelsOfAsync([world_.Host, world_.Student], default);

            Assert.Equal(FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.All, levels[world_.Host]);
            Assert.Equal(FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.MentionsOnly, levels[world_.Student]);

            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ConversationsDbContext>().TeamChatSettings.CountAsync());
        }

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.Commands.ErasePersonHandler>()
                .HandleAsync(new FlowOS.Modules.Conversations.Application.Commands.ErasePersonCommand(world_.Host), default);
        }

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<ConversationsDbContext>().TeamChatSettings.CountAsync());
        }
        Assert.Equal(FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.MentionsOnly, await settings.GetAsync(world_.Host.Value, studio, default));
    }

    // Owner 03.11 — one person, one name: the picker shows the PROFILE's name, the same one the chat head shows; a person with no profile shows the name the space keeps; the photo is the profile's.
    [Fact]
    public async Task ThePickerNames_AreTheProfilesFirst_ThenTheSpacesOwnRecord()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var teacher = await SeedLinkedInstructorAsync(world_.Services, world_.Studio);

        await using (var scope = world_.Services.CreateAsyncScope())
        {
            var profiles = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Queries.IStudentProfileRepository>();
            await profiles.AddAsync(FlowOS.Modules.Relationships.Domain.Aggregates.StudentProfile.Provision(world_.Student, "Ірина Профільна"), default);
            await profiles.SaveChangesAsync(default);
        }

        var listed = (await world_.Client.ListNewChatCandidatesAsync(world_.Host.Value, [world_.Studio.Value], default)).Value!;

        Assert.Equal("Ірина Профільна", listed.Single(c => c.PersonId == world_.Student.Value).Name);
        Assert.Equal("Олена Ковальчук", listed.Single(c => c.PersonId == teacher.Value).Name);
    }
    // #9400 part 4b (board ChatTeamMention, DEC-397 item 6) — what «@» offers is the MEMBERS of the chat the thread names, never a student (INV-PRIV-003); a message carries the ids of the people its author chose.
    [Fact]
    public async Task TheTeamThread_NamesItsMembersForAt_NeverAStudent_AndAMessageCarriesTheChosenIds()
    {
        var world_ = await BuildAsync();
        using var _ = world_.Factory;
        var teacher = await SeedLinkedInstructorAsync(world_.Services, world_.Studio);
        var team = world_.Factory.Services.GetRequiredService<FlowOS.Web.Conversations.ITeamChatClient>();

        var sent = await team.SendAsync(world_.Host.Value, world_.Studio.Value, "@Олена, візьмеш суботу?", [teacher.Value, world_.Student.Value], default);
        Assert.Equal(ConversationsResultKind.Success, sent.Kind);

        var thread = (await team.OpenForSpaceAsync(world_.Host.Value, world_.Studio.Value, default)).Value!;

        var members = thread.Members!;
        Assert.Contains(members, m => m.Id == world_.Host.Value && m.IsSpaceWriter);
        Assert.Contains(members, m => m.Id == teacher.Value && !m.IsSpaceWriter);
        Assert.DoesNotContain(members, m => m.Id == world_.Student.Value);
        Assert.Equal([teacher.Value], Assert.Single(thread.Messages).Mentions);
    }
}

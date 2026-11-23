// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-422 (D52-V3, #11042, boards ContactAsk / DeskContactAsk) — «Запит контактів» in the ASKED person's «Потребує дії»: the item for the ask and the two answers that close it. Through the real ActionItem repository, fed the payload
// exactly as the outbox stores it (the events the aggregate itself raised, serialised with the real serializer — ContactAskerRef is a record struct and must survive the round trip).
public sealed class ContactAskActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly FixedTime _time = new(Now);
    private readonly PlatformActorId _student = PlatformActorId.New();

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(OutboxMessage.For(TenantId.Platform, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

    private ContactRequest Ask(ContactAskerRef asker) => ContactRequest.Ask(asker, PlatformActorId.New(), _student, "причина", Now);

    private Task OpenItemAsync(ContactRequest request) =>
        SendAsync(new ContactAskedActionItemHandler(new CreateActionItemHandler(Items()), _time), request.DomainEvents.OfType<ContactAsked>().Single());

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task AnAskFromASpace_OpensThePersonsItem_AboutTheRequest_InThatSpace_WithNoDeadline()
    {
        var space = TenantId.New();
        var request = Ask(ContactAskerRef.Space(space.Value));

        await OpenItemAsync(request);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.ContactAsk, item.Type);
        Assert.Equal(ActionItemSubjectKind.ContactRequest, item.SubjectKind);
        Assert.Equal(request.Id.Value, item.SubjectId);
        Assert.Equal(space, item.TenantId);
        Assert.Null(item.DeadlineUtc);
        Assert.Equal(ActionItemStatus.Open, item.Status);
        Assert.Contains(_student.Value.ToString(), item.RecipientRef);
    }

    // A teacher has no space of their own: the item carries none (ActionItem is INullableTenantOwned).
    [Fact]
    public async Task AnAskFromATeacher_OpensTheItemWithNoTenant()
    {
        var request = Ask(ContactAskerRef.Teacher(Guid.NewGuid()));

        await OpenItemAsync(request);

        var item = Assert.Single(await AllAsync());
        Assert.Null(item.TenantId);
        Assert.Equal(request.Id.Value, item.SubjectId);
        Assert.Contains(_student.Value.ToString(), item.RecipientRef);
    }

    [Fact]
    public async Task ARedeliveredAsk_NeverOpensASecondItem()
    {
        var request = Ask(ContactAskerRef.Space(Guid.NewGuid()));

        await OpenItemAsync(request);
        await OpenItemAsync(request);

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task TheOpeningAnswer_ClosesTheItemAsDone()
    {
        var request = Ask(ContactAskerRef.Space(Guid.NewGuid()));
        await OpenItemAsync(request);
        request.ClearDomainEvents();
        request.Open(phone: true, email: false, Now.AddHours(1));

        await SendAsync(new ContactAskOpenedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<ContactAskOpened>().Single());

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // DEC-422 item 10 (D52-X7a): an ask nobody answered closes the item as EXPIRED — a row that says it lapsed, never one that says the person answered.
    [Fact]
    public async Task AnAskThatLapsed_ClosesTheItemAsExpired_NotAsDone()
    {
        var request = Ask(ContactAskerRef.Space(Guid.NewGuid()));
        await OpenItemAsync(request);
        request.ClearDomainEvents();
        request.Expire(Now.AddDays(30));

        await SendAsync(new ContactAskExpiredActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<ContactAskExpired>().Single());

        Assert.Equal(ActionItemStatus.Expired, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task TheDecliningAnswer_ClosesTheItemAsPutOffByThePerson_AndOnlyThatRequests()
    {
        var request = Ask(ContactAskerRef.Space(Guid.NewGuid()));
        var other = Ask(ContactAskerRef.Teacher(Guid.NewGuid()));
        await OpenItemAsync(request);
        await OpenItemAsync(other);
        request.ClearDomainEvents();
        request.Decline(Now.AddHours(1));

        await SendAsync(new ContactAskDeclinedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<ContactAskDeclined>().Single());

        var items = await AllAsync();
        var closed = items.Single(i => i.SubjectId == request.Id.Value);
        Assert.Equal(ActionItemStatus.Expired, closed.Status);
        Assert.Equal(ActionItemClosedBy.Person, closed.ClosedBy);
        Assert.Equal(ActionItemStatus.Open, items.Single(i => i.SubjectId == other.Id.Value).Status);
    }

    // The control: an answer for a request the person was never asked leaves another person's item alone — the resolver is keyed on the subject.
    [Fact]
    public async Task AnAnswerForUnknownRequest_TouchesNothing()
    {
        var request = Ask(ContactAskerRef.Space(Guid.NewGuid()));
        await OpenItemAsync(request);
        var stranger = Ask(ContactAskerRef.Space(Guid.NewGuid()));
        stranger.ClearDomainEvents();
        stranger.Decline(Now.AddHours(1));

        await SendAsync(new ContactAskDeclinedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), stranger.DomainEvents.OfType<ContactAskDeclined>().Single());

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    // The row speaks the verb of an answer and its closed form is the one of an answer; nothing opens it as a class or a hall (it has no slot) until the sheet of a later layer, and its kind is told by the type, because a teacher's
    // ask carries no tenant.
    [Fact]
    public void TheRowSpeaksTheVerbOfAnAnswer_AndItsSheetKindIsToldByTheTypeAlone()
    {
        var space = new ActionItemDto(Guid.NewGuid(), ActionItemType.ContactAsk, ActionItemSubjectKind.ContactRequest, Guid.NewGuid(), null, Now, null, ActionItemStatus.Open, null, false, TenantId.New().Value);
        var teacher = space with { TenantId = null };

        Assert.Equal("Actual.Actions.Verb.Reply", ActionItemPresentation.VerbKey(space));
        Assert.Equal("MyNotifications.Action.DoneContactOpened", ActionItemPresentation.DoneKey(space with { Status = ActionItemStatus.Done }));
        Assert.Equal(ActionItemSheetKind.ContactAsk, ActionItemSheets.KindOf(new ActionItemRow(space, "Запит контактів", null)));
        Assert.Equal(ActionItemSheetKind.ContactAsk, ActionItemSheets.KindOf(new ActionItemRow(teacher, "Запит контактів", null)));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // DEC-422 item 7 (D52-V4, D52-X7b, board ActualContact) — «Ваші контакти закриті»: the ONE-TIME offer's item, about the person's own profile, with no space.
    private StudentProfile OfferedProfile()
    {
        var profile = StudentProfile.Provision(_student, "Марія");
        typeof(StudentProfile).GetProperty(nameof(StudentProfile.CreatedAtUtc))!.SetValue(profile, StudentProfile.ContactOfferCutoffUtc.AddDays(-30));
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, Now);
        profile.SetContactShared(TeacherContactDisclosureKind.Email, false, Now);
        profile.ClearDomainEvents();
        profile.OfferContactOnce(Now);
        return profile;
    }

    [Fact]
    public async Task TheOffer_OpensThePersonsItem_AboutTheirProfile_WithNoTenantAndNoDeadline_AndNeverTwice()
    {
        var profile = OfferedProfile();
        var made = profile.DomainEvents.OfType<StudentContactOfferMade>().Single();
        var handler = new ContactOfferMadeActionItemHandler(new CreateActionItemHandler(Items()), _time);

        await SendAsync(handler, made);
        await SendAsync(handler, made);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.ContactOffer, item.Type);
        Assert.Equal(ActionItemSubjectKind.StudentProfile, item.SubjectKind);
        Assert.Equal(profile.Id.Value, item.SubjectId);
        Assert.Null(item.TenantId);
        Assert.Null(item.DeadlineUtc);
        Assert.Contains(_student.Value.ToString(), item.RecipientRef);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheOffersAnswer_ClosesItsItem_AsDoneWhenShown_AndAsPutOffByThePersonWhenNotNow(bool show)
    {
        var profile = OfferedProfile();
        await SendAsync(new ContactOfferMadeActionItemHandler(new CreateActionItemHandler(Items()), _time), profile.DomainEvents.OfType<StudentContactOfferMade>().Single());
        profile.ClearDomainEvents();
        if (show)
        {
            profile.AcceptContactOffer(phone: true, email: false, Now.AddHours(1));
            await SendAsync(new ContactOfferOpenedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), profile.DomainEvents.OfType<StudentContactOfferOpened>().Single());
        }
        else
        {
            profile.DeclineContactOffer(Now.AddHours(1));
            await SendAsync(new ContactOfferDeclinedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), profile.DomainEvents.OfType<StudentContactOfferDeclined>().Single());
        }

        var item = Assert.Single(await AllAsync());
        Assert.Equal(show ? ActionItemStatus.Done : ActionItemStatus.Expired, item.Status);
        Assert.Equal(show ? ActionItemClosedBy.Event : ActionItemClosedBy.Person, item.ClosedBy);
    }

    // D52-X7c: an offer nobody answered in thirty days lapses; its row closes as lapsed, not as put off by the person.
    [Fact]
    public async Task AnOfferThatLapsed_ClosesItsItemAsExpired_ByTheWorld()
    {
        var profile = OfferedProfile();
        await SendAsync(new ContactOfferMadeActionItemHandler(new CreateActionItemHandler(Items()), _time), profile.DomainEvents.OfType<StudentContactOfferMade>().Single());
        profile.ClearDomainEvents();
        profile.ExpireContactOffer(Now.AddDays(30));

        await SendAsync(new ContactOfferExpiredActionItemHandler(new ResolveActionItemsHandler(Items()), _time), profile.DomainEvents.OfType<StudentContactOfferExpired>().Single());

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Expired, item.Status);
        Assert.Equal(ActionItemClosedBy.Event, item.ClosedBy);
    }
}

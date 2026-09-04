using Bunit;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.ContentHub;
using FlowOS.Web.CRM;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #4046 / DEC-081 — the accent letter must always name the row's ENTITY, never a STATUS. Seven
// projections carry no instructor and put a status word in StudioName, so the letter rung meant for "the
// eyebrow is a name" drew from "the eyebrow is a state" instead — every WITHDRAWN membership plan
// rendered the same letter «З», from «Знято з продажу», not from the plan. Each test below constructs
// the real projection record (not a test double) so a regression that re-enables the eyebrow as a letter
// source is caught at the type that actually ships it. ClientFeedItem was the seventh, found in review
// the same change (not in the issue's original six) — same shape, same fix.
public sealed class FlowCardAccentLetterEntityLawTests : FlowOSTestContext
{
    [Fact]
    public void WithdrawnMembershipPlan_LetterNamesThePlan_NotTheWithdrawnStatus()
    {
        var item = new MembershipPlanFeedItem(
            new MembershipPlanDto(Guid.NewGuid(), "Абонемент на 8 занять", 8, false, 30, 120000, IsActive: false),
            "Знято з продажу");

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("А", cut.Find(".fc-avatar text").TextContent);
    }

    [Fact]
    public void Payment_LetterNamesTheDescription_NotThePaymentStatus()
    {
        var item = new PaymentFeedItem(new PaymentDto(
            Guid.NewGuid(), "order-1", Guid.NewGuid(), 100_00,
            "Оплата за абонемент", "Expired", DateTimeOffset.UtcNow,
            null, null, null, null, null, null, null, null, null, "Charge"));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("О", cut.Find(".fc-avatar text").TextContent);
    }

    [Fact]
    public void Debt_LetterNamesTheOrderDescription_NotTheSettlementState()
    {
        var item = new DebtFeedItem(new HostDebtView(
            Guid.NewGuid(), "sub-1", Guid.NewGuid(), "Разовий візит",
            50_00, 20_00, 30_00, DateTimeOffset.UtcNow, "Клієнт", HasSettlementInFlight: false));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("Р", cut.Find(".fc-avatar text").TextContent);
    }

    [Fact]
    public void Slot_LetterNamesTheClassTitle_NotItsDraftStatus()
    {
        var item = new SlotFeedItem(
            new ScheduleSlotDto(Guid.NewGuid(), "Вечірня практика", DateTimeOffset.UtcNow.AddHours(1),
                DateTimeOffset.UtcNow.AddHours(2), 10, "Draft"),
            "Чернетка");

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("В", cut.Find(".fc-avatar text").TextContent);
    }

    [Fact]
    public void ScheduleSlot_LetterNamesTheClassTitle_NotItsCancelledStatus()
    {
        var item = new ScheduleSlotFeedItem(
            new ScheduleSlotDto(Guid.NewGuid(), "Ранкова Хатха", DateTimeOffset.UtcNow.AddHours(1),
                DateTimeOffset.UtcNow.AddHours(2), 10, "Cancelled"),
            "Скасовано");

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("Р", cut.Find(".fc-avatar text").TextContent);
    }

    [Fact]
    public void ContentPage_LetterNamesTheTitle_NotItsDraftStatus()
    {
        var item = new ContentPageFeedItem(
            new ContentPageListItemDto(Guid.NewGuid(), "pro-yogu", "Про йогу", "Draft", null, DateTimeOffset.UtcNow),
            "Чернетка", "/p/pro-yogu");

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("П", cut.Find(".fc-avatar text").TextContent);
    }

    [Fact]
    public void Client_LetterNamesTheClient_NotTheRelationshipStatus()
    {
        var client = new ClientDto(
            Guid.NewGuid(), "Марія", "Іваненко", "maria@example.com", null, "Inactive",
            GdprConsentGiven: true, IsErased: false, RelationshipStartedAt: DateTimeOffset.UtcNow.AddMonths(-2));
        var item = new ClientFeedItem(client, "Марія Іваненко", "Неактивний");

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("М", cut.Find(".fc-avatar text").TextContent);
    }

    // The control: StudioNameIsEntityName defaults to true, so a row whose eyebrow genuinely IS a name
    // (a studio, with no instructor) keeps drawing its letter from the eyebrow — this DEC narrows which
    // projections are excluded, it does not remove the eyebrow as a letter source everywhere.
    [Fact]
    public void RowWithNoInstructor_AndARealStudioName_StillTakesItsLetterFromTheStudio()
    {
        var item = new StudioNamedEventRow();

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("С", cut.Find(".fc-avatar text").TextContent);
    }

    private sealed record StudioNamedEventRow : IEventFeedItem
    {
        public Guid Id => new("4046e0e0-0000-4000-8000-000000000001");
        public string Title => "Ранкова Хатха";
        public string? AccentElement => "wood";
        public FeedItemKind Kind => FeedItemKind.Schedule;
        public DateTimeOffset FeedTime => DateTimeOffset.UtcNow;
        public DateTimeOffset StartUtc => DateTimeOffset.UtcNow.AddHours(2);
        public DateTimeOffset EndUtc => DateTimeOffset.UtcNow.AddHours(3);
        public string? InstructorName => null;
        public string? InstructorPhotoUrl => null;
        public string? StudioPhotoUrl => null;
        public string StudioName => "Синтез";
        public string? Location => "Головний зал";
        public int CapacityTotal => 0;
        public int? CapacityBooked => null;
        public Guid? BookingId => null;
    }
}

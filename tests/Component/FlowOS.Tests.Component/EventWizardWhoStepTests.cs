// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Components;
using Domain = FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 step 4 — the body of «Хто й скільки» (slice S4a): the seats stepper and the price. It draws the model and writes
// the person's choices back into it; the rules — including the hall's seat ceiling, which travels on the model — are the
// model's (EventWizardModelTests).
public sealed class EventWizardWhoStepTests : FlowOSTestContext
{
    private readonly EventWizardModel _model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
    private int _changes;

    private static readonly IReadOnlyList<StudioInstructorDto> OneTeacher = [new(Guid.NewGuid(), "Марія Бондар", null)];

    private IRenderedComponent<EventWizardWhoStep> RenderStep(bool withHall = false, params WhoError[] errors)
    {
        if (withHall)
        {
            _model.HallId = Guid.NewGuid();
            _model.HallCapacity = 14;
        }

        return Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Errors, errors)
            .Add(x => x.PrepayAvailable, true)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));
    }

    [Fact]
    public void TheTeacherPicker_IsShown_AndItsErrorRendersWhenRefused()
    {
        Assert.Single(RenderStep().FindAll(".wzr-row"));   // «Веде» is a pick row (board EventTeach)
        Assert.Single(RenderStep(false, WhoError.TeacherRequired).FindAll(".wzo-err"));
    }

    [Fact]
    public void PickingATeacher_WritesTheInstructorToTheModel()
    {
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, OneTeacher)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

        cut.Find(".wzr-row").Click();       // the row opens the sheet «Хто веде»
        cut.Find(".wzc-item").Click();      // a tap marks a leader; nothing changes yet
        Assert.Null(_model.InstructorId);

        ChooseOnTheDock(cut);               // «Обрати» (board EventTeach)

        Assert.Equal(OneTeacher[0].Id, _model.InstructorId);
    }

    // Code review #7317 S4b: an empty roster is not a dead end — the required «Веде» offers a way to add one. Since #7431 S4 it is the sheet's «+ Додати інструктора».
    [Fact]
    public void AnEmptyRoster_StillOffersToAddAnInstructor_InTheSheet()
    {
        var added = 0;
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.OnAddInstructor, EventCallback.Factory.Create(this, () => added++)));

        cut.Find(".wzr-row").Click();
        cut.Find(".wzc-add").Click();

        Assert.Equal(1, added);
    }

    // D21-N1/N2: an account makes a «викладач» with an avatar, no account an «інструктор» with a dashed circle; the role stands on the right and the words never mix.
    [Fact]
    public void TheSheet_NamesEachLeaderByRole_AndDrawsADashedCircleOnlyForAnInstructor()
    {
        var teacher = new StudioInstructorDto(Guid.NewGuid(), "Марія Коваленко", Guid.NewGuid());
        var instructor = new StudioInstructorDto(Guid.NewGuid(), "Петро Іваненко", null);
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, [teacher, instructor]));

        cut.Find(".wzr-row").Click();
        var items = cut.FindAll(".wzc-item");

        Assert.Equal(2, items.Count);
        Assert.Contains("teacher", items[0].TextContent);       // roles are lower case on the board
        Assert.Contains("instructor", items[1].TextContent);
        Assert.Empty(items[0].QuerySelectorAll(".wza--dashed"));
        Assert.Single(items[0].QuerySelectorAll(".wza--person"));
        Assert.Single(items[1].QuerySelectorAll(".wza--dashed"));
    }

    [Fact]
    public void TheRow_ShowsTheChosenLeaderWithTheirRole_AndAPlaceholderBeforeAnyChoice()
    {
        var before = Render<EventWizardWhoStep>(p => p.Add(x => x.Model, _model).Add(x => x.Instructors, OneTeacher));
        Assert.Contains("Choose who leads", before.Find(".wzr-row").TextContent);

        _model.InstructorId = OneTeacher[0].Id;
        var after = Render<EventWizardWhoStep>(p => p.Add(x => x.Model, _model).Add(x => x.Instructors, OneTeacher));
        Assert.Contains(OneTeacher[0].DisplayName, after.Find(".wzr-row").TextContent);
    }

    [Fact]
    public void TheStepper_Increments_AndWillNotGoBelowOne()
    {
        _model.Seats = 1;
        var cut = RenderStep();

        var buttons = cut.FindAll(".flow-stepper__key");
        Assert.True(buttons[0].HasAttribute("disabled")); // «−» off at one seat

        buttons[1].Click(); // «+»
        Assert.Equal(2, _model.Seats);
        Assert.True(_changes > 0);
    }

    [Fact]
    public void WithAHall_TheStepperCapsAtItsCapacity()
    {
        _model.Seats = 14;
        var cut = RenderStep(withHall: true);

        Assert.True(cut.FindAll(".flow-stepper__key")[1].HasAttribute("disabled")); // «+» off at the hall's 14
    }

    [Theory]
    [InlineData("30", false, 30, null)]
    [InlineData("0", false, 0, "at least")]
    [InlineData("", false, 0, "at least")]
    [InlineData("15", true, 15, "14")]
    [InlineData("14", true, 14, null)]
    public void ATypedSeatCount_IsKept_OrRefusedAtOnceUnderTheField(string typed, bool withHall, int seats, string? refusal)
    {
        var cut = RenderStep(withHall);

        cut.Find("input[name=wzo-seats]").Change(typed);

        Assert.Equal(seats, _model.Seats);
        var said = cut.FindAll("#wzo-seats-err");
        Assert.Equal(refusal is null ? 0 : 1, said.Count);
        if (refusal is not null)
            Assert.Contains(refusal, said[0].TextContent, StringComparison.OrdinalIgnoreCase);
    }

    // Owner Q5 / QA review: «Індивідуальне» is one seat, and step 4 hides the «Місць» stepper for it.
    [Fact]
    public void Individual_HidesTheSeatsStepper_ButKeepsThePrice()
    {
        _model.Type = EventType.Individual;

        var cut = RenderStep();

        Assert.Empty(cut.FindAll(".flow-stepper"));
        Assert.Single(cut.FindAll("input[name=wzo-price]"));
    }

    [Fact]
    public void TypingAPrice_WritesItToTheModel()
    {
        var cut = RenderStep();

        cut.Find("input[name=wzo-price]").Change("150");

        Assert.Equal(150m, _model.Price);
    }

    // #9039 (board EventSeatsBelowBooked) — the line names the booked count, nothing else, and the stepper is described by it.
    [Fact]
    public void SeatsBelowBooked_SaysHowManyAreBooked_AtTheSeats_AndDescribesTheStepper()
    {
        var start = new DateTimeOffset(2026, 10, 16, 16, 0, 0, TimeSpan.Zero);
        var opened = EventWizardModel.FromSlot(
            new SlotEditDto(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), 4, Guid.NewGuid(), "vinyasa", null, "BookingOpen", null, null, Guid.NewGuid()),
            new DateTime(2026, 10, 16, 19, 0, 0), hallCapacity: 20, bookedCount: 3);

        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, opened)
            .Add(x => x.Errors, [WhoError.SeatsBelowBooked])
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

        Assert.Equal("Already 3 booked — capacity cannot be lower", cut.Find("#wzo-seats-err").TextContent.Trim());
        Assert.Equal("wzo-seats-err", cut.Find(".flow-stepper").GetAttribute("aria-describedby"));
        Assert.Empty(RenderStep().FindAll("#wzo-seats-err"));
    }

    [Fact]
    public void TheErrors_RenderWhenRefused()
    {
        var cut = RenderStep(withHall: false, WhoError.SeatsInvalid, WhoError.PriceNegative);

        Assert.Equal(2, cut.FindAll(".wzo-err").Count);
    }

    // #11235 (owner 2026-11-22, #11190) — the fact line is for an ordinary class only: an individual and a masterclass, though priced under an active policy, carry no line. The class is the positive half of the same test.
    [Theory]
    [InlineData(EventType.Class, true)]
    [InlineData(EventType.Individual, false)]
    [InlineData(EventType.Masterclass, false)]
    public void TheTrialFact_IsShownForAnOrdinaryClassOnly(EventType type, bool expected)
    {
        _model.Price = 350;
        _model.Type = type;

        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, OneTeacher)
            .Add(x => x.StudioTrialPolicy, true));

        Assert.Equal(expected, cut.FindAll(".wzo-fact").Count == 1);
    }

    // «Перше заняття безкоштовне» is a studio policy shown as a FACT line, not a switch (owner 2026-10-20). Drawn only while the policy is on AND the class has a
    // price (a trial is a discount on a priced class, #5010). The positive case is in the same test as the absences, so a missing selector cannot pass them.
    [Theory]
    [InlineData(true, 350, true)]    // policy on, priced → the line
    [InlineData(true, 0, false)]     // policy on, free class → nothing to discount
    [InlineData(false, 350, false)]  // no policy → no line
    public void TheTrialFact_IsShownOnlyForAPricedClass_UnderAnActivePolicy(bool policy, int price, bool expected)
    {
        _model.Price = price;

        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, OneTeacher)
            .Add(x => x.StudioTrialPolicy, policy));

        Assert.Equal(expected, cut.FindAll(".wzo-fact").Count == 1);
        if (expected)
        {
            Assert.Contains("First class free", cut.Find(".wzo-fact").TextContent);
            Assert.Empty(cut.FindAll(".wzo-group [role=switch]"));   // a fact, never a switch (the «мало записів» switch below it is its own block, .wzo-mb)
        }
    }

    // #9410 — the fact line says what the studio's policy REALLY is. It used to read «first class free» whatever the studio had chosen.
    [Fact]
    public void TheTrialFact_NamesTheDiscountedPrice_NotFree()
    {
        _model.Price = 350;

        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, OneTeacher)
            .Add(x => x.StudioTrial, new TrialClassPolicyResult(true, TrialPricingMode.Discounted, 25_000)));

        var fact = cut.Find(".wzo-fact").TextContent;
        Assert.Contains("250,00 ₴", fact);
        Assert.DoesNotContain("free", fact, StringComparison.OrdinalIgnoreCase);
    }

    // #9042 — a discounted first class is never offered above the class's own price.
    [Fact]
    public void TheTrialFact_NeverOffersAPriceAboveTheClass()
    {
        _model.Price = 200;

        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, OneTeacher)
            .Add(x => x.StudioTrial, new TrialClassPolicyResult(true, TrialPricingMode.Discounted, 25_000)));

        Assert.Contains("200,00 ₴", cut.Find(".wzo-fact").TextContent);
    }

    [Fact]
    public void TheTrialFact_OfAFreePolicy_StillSaysFree()
    {
        _model.Price = 350;

        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, OneTeacher)
            .Add(x => x.StudioTrial, new TrialClassPolicyResult(true, TrialPricingMode.Free, null)));

        Assert.Contains("First class free", cut.Find(".wzo-fact").TextContent);
    }

    // The sheet's dock is «Назад · Обрати»: the last key is the primary one, and only it changes anything.
    private void ChooseOnTheDock(IRenderedComponent<EventWizardWhoStep> cut)
    {
        var key = Services.GetRequiredService<ShellDockState>().Current!.Keys!.Last();
        Assert.Equal("Choose", key.Label);
        cut.InvokeAsync(() => key.OnClick.InvokeAsync());
    }

    // ── #7431 payment terms of a PERSONAL class (board EventPayTerms, D21-P1/P2) ──

    private IRenderedComponent<EventWizardWhoStep> RenderSelf(params WhoError[] errors)
    {
        _model.SetOrganiser(EventOrganiser.Self);
        _model.Price = 350m;                              // the offer is a discount on a price; the block is drawn only for a priced class
        return RenderStep(false, errors);
    }

    private static IReadOnlyList<AngleSharp.Dom.IElement> Items(IRenderedComponent<EventWizardWhoStep> cut, int group) =>
        [.. cut.FindAll(".seg")[group].QuerySelectorAll(".seg-item")];

    [Fact]
    public void ForAPersonalClass_TheStepOffersWhenItIsPaid_AndTheFirstClassOffer_InTheBoardsOrder()
    {
        var cut = RenderSelf();

        Assert.Equal(["Prepayment", "On site"], Items(cut, 0).Select(i => i.TextContent.Trim()));
        Assert.Equal(["Free", "−50%", "Full price", "Custom"], Items(cut, 1).Select(i => i.TextContent.Trim()));
        Assert.Equal("true", Items(cut, 0)[1].GetAttribute("aria-checked"));       // On site is the default
        Assert.Equal("true", Items(cut, 1)[2].GetAttribute("aria-checked"));       // Full price: no offer
    }

    [Fact]
    public void TheStudiosClass_AsksNeitherOfThem()
    {
        var cut = RenderStep();

        Assert.Empty(cut.FindAll(".seg"));
        Assert.Empty(cut.FindAll(".wzo-disc"));
    }

    [Fact]
    public void ChoosingPrepayment_AndAQuickOffer_WritesThemToTheModel()
    {
        var cut = RenderSelf();

        Items(cut, 0)[0].Click();
        Assert.Equal(Domain.PaymentTiming.Prepay, _model.PayTiming);

        Items(cut, 1)[1].Click();                       // −50%
        Assert.Equal(EventTrial.Half, _model.Trial);

        Items(cut, 1)[0].Click();                       // Free
        Assert.Equal(EventTrial.Free, _model.Trial);
        Assert.Empty(cut.FindAll(".wzo-disc"));         // no field for a quick offer
        Assert.Equal(3, _changes);
    }

    // «Своя» opens the one row of the board: «Знижка на перше заняття» and the number with «%». Typing it writes the model; a refused one shows its message.
    [Fact]
    public void Custom_OpensTheDiscountRow_AndTheTypedNumberReachesTheModel()
    {
        var cut = RenderSelf();

        Items(cut, 1)[3].Click();
        Assert.Contains("First-class discount", cut.Find(".wzo-disc").TextContent);

        cut.Find("input[name=wzo-trial]").Change("30");
        Assert.Equal(30, _model.CustomTrialPercent);
    }

    [Fact]
    public void ACustomOfferWithNoValidPercent_ShowsItsMessage()
    {
        _model.Trial = EventTrial.Custom;
        var cut = RenderSelf(WhoError.TrialPercentInvalid);

        Assert.Contains("1 to 99", cut.Find(".wzo-err").TextContent);
    }

    // The studio's fact line («Перше заняття безкоштовне · діє політика простору») is the STUDIO's; a personal class sets its own offer, so the line is not drawn for it.
    [Fact]
    public void ThePersonalClass_DoesNotShowTheStudiosTrialFact()
    {
        _model.Price = 350m;
        _model.SetOrganiser(EventOrganiser.Self);
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.StudioTrialPolicy, true)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

        Assert.Empty(cut.FindAll(".wzo-fact"));           // the studio's trial fact is not drawn
    }

    // Owner 2026-10-21 (registry items 2, 10, 11).
    [Fact]
    public void ForAPersonalClass_TheLeaderIsAFact_NotAPickRow()
    {
        var cut = RenderSelf();

        Assert.Contains("Leads", cut.Find(".wzs-fact").TextContent);
        Assert.Empty(cut.FindAll(".wzr-row"));
    }

    [Fact]
    public void WithoutAPaymentRail_PrepaymentIsLocked_AndSaysHow()
    {
        _model.SetOrganiser(EventOrganiser.Self);
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.PrepayAvailable, false)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

        var prepay = Items(cut, 0)[0];
        Assert.True(prepay.HasAttribute("disabled"));
        Assert.Equal("Prepayment", prepay.TextContent.Trim());
        Assert.Contains("when payments are connected", cut.Find(".wzo-nochan").TextContent);
        Assert.Equal("/settings?active=teacher-payments", cut.Find(".wzo-nochan a").GetAttribute("href"));
        prepay.Click();
        Assert.Equal(Domain.PaymentTiming.OnSite, _model.PayTiming);
    }

    [Fact]
    public void AFreeClass_DrawsNoFirstClassOffer()
    {
        _model.SetOrganiser(EventOrganiser.Self);
        _model.Price = 0m;
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.PrepayAvailable, true)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

        Assert.Single(cut.FindAll(".seg"));               // when it is paid only
        Assert.Empty(cut.FindAll(".wzo-disc"));
    }

    // #7673 (boards EventPayTermsConfidential, EventPayLockedConfidential) — the leader's switch: only for «особисто», only with the flag on, locked once someone has booked.
    private IRenderedComponent<EventWizardWhoStep> RenderConfidential(bool flagOn, bool self)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            flagOn ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingConfidentialClass) : new OffReleaseFlagGate());
        if (self)
            _model.SetOrganiser(EventOrganiser.Self);

        return Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.PrepayAvailable, true)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));
    }

    [Fact]
    public void TheConfidentialSwitch_IsDrawnOnlyForAPersonalClass_WithTheFlagOn()
    {
        Assert.Single(RenderConfidential(flagOn: true, self: true).FindAll("[data-testid=wzo-confidential]"));
    }

    [Fact]
    public void TheConfidentialSwitch_IsNotDrawn_WithTheFlagOff_OrForAStudiosClass()
    {
        Assert.Empty(RenderConfidential(flagOn: false, self: true).FindAll("[data-testid=wzo-confidential]"));
    }

    [Fact]
    public void TheConfidentialSwitch_IsNotDrawn_ForAStudiosOwnClass()
    {
        Assert.Empty(RenderConfidential(flagOn: true, self: false).FindAll("[data-testid=wzo-confidential]"));
    }

    [Fact]
    public void TappingTheConfidentialSwitch_WritesItToTheModel_AndSaysItToThePage()
    {
        var cut = RenderConfidential(flagOn: true, self: true);

        cut.Find("[data-testid=wzo-confidential] button[role=switch]").Click();

        Assert.True(_model.Confidential);
        Assert.True(_model.ConfidentialForCreate);
        Assert.Equal(1, _changes);
    }

    // #7671 — «Для кого» (boards EventWho, EventWhoAudience, DeskWizAudience).
    private static void Open(IRenderedComponent<EventWizardWhoStep> cut) => cut.Find(".wzau-row").Click();


    [Fact]
    public void TheAudienceRow_SaysNotSet_AndOffersTheFiveNeutralAudiences_AndNoSensitiveOne()
    {
        var cut = RenderStep();

        Assert.Equal("not set", cut.Find(".wzau-value").TextContent);
        Open(cut);
        Assert.Equal(AudienceCatalogue.Neutral.Count, cut.FindAll(".wzau-chip").Count);
    }

    [Fact]
    public void ATapOnAChip_WritesTheModel_AndTheRowNamesIt_AndASecondTapTakesItOff()
    {
        var cut = RenderStep();
        Open(cut);

        cut.Find(".wzau-chip").Click();

        var chosen = Assert.Single(_model.Audiences);
        Assert.Equal(cut.Find(".wzau-chip").TextContent.Trim(), cut.Find(".wzau-value").TextContent);
        Assert.Contains(chosen, _model.AudiencesForSave!);
        cut.Find(".wzau-chip").Click();
        Assert.Empty(_model.Audiences);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void ThePregnantMark_SaysTheClassIsConfidential_OnlyForTheLeadersOwnClass_WithTheFlagOn(bool flagOn, bool self, bool says)
    {
        var cut = RenderConfidential(flagOn, self);
        Open(cut);

        _model.Audiences = ["audience.pregnant"];
        cut.Render();

        Assert.Equal(says, cut.FindAll(".wzau-note").Count == 1);
    }

    [Fact]
    public void ARequestToAStudio_HasNoAudienceRow_AndSendsNone()
    {
        _model.SetRequestedStudio(Guid.NewGuid(), "Studio");

        var cut = RenderStep();

        Assert.Empty(cut.FindAll(".wzau-row"));
        Assert.Null(_model.AudiencesForSave);
    }
}


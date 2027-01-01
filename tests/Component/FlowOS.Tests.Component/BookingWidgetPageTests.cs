// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Embed;
using FlowOS.Web.Embed;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FlowOS.Tests.Component;

// #7250 — the booking widget's framed page against its spec (docs/ui/pages/embed/s/[Slug]/spec.md):
// a step is shown only when it offers a real choice, the studio decides which step comes first, the day
// strip opens on the first day that has a class, the chosen class is handed to the full booking page by
// a real link, and no internal id of a teacher reaches the markup. Assertions key on the invariant
// (English) resx values, as the peer public-page tests do.
public sealed class BookingWidgetPageTests : FlowOSTestContext
{
    private static readonly Guid Olena = Guid.NewGuid();
    private static readonly Guid Marko = Guid.NewGuid();
    private readonly IBookingWidgetClient _client = Substitute.For<IBookingWidgetClient>();
    private readonly IWidgetBookingClient _booking = Substitute.For<IWidgetBookingClient>();
    private readonly IEmbedFrameAncestors _frameAncestors = Substitute.For<IEmbedFrameAncestors>();
    private readonly Bunit.JSRuntimeInvocationHandler _focusTitle;
    private readonly Bunit.JSRuntimeInvocationHandler _events;

    public BookingWidgetPageTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton(_booking);
        Services.AddScoped<EmbedCircuitCulture>();
        Services.AddScoped<FlowOS.Web.Booking.PublicBookingCircuitClientIp>();
        Services.AddSingleton(_frameAncestors);
        _frameAncestors.ForStudioAsync("sintez", Arg.Any<CancellationToken>()).Returns(["https://studio.example"]);
        _focusTitle = JSInterop.SetupVoid("flowosEmbed.focusTitle");
        _focusTitle.SetVoidResult();
        _events = JSInterop.SetupVoid("flowosEmbed.event", _ => true);
        _events.SetVoidResult();
        // A class is bookable in the frame unless a test says otherwise.
        _booking.GetTermsAsync("sintez", Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetSlotTerms(WidgetBookingPath.InFrame, 35000, OffersOnlinePayment: false));
    }

    private static WidgetPhoneProof Proof(bool hasAccount = false) =>
        new("+380671234567", hasAccount, DateTimeOffset.UtcNow.AddMinutes(10));

    // Walks the form to the code step for a number with no account.
    private void ToCodeStep(IRenderedComponent<BookingWidgetPage> cut, string name = "Olha")
    {
        _booking.SubmitPhoneAsync("0671234567", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetPhoneResult(WidgetPhoneStep.NeedName, null, "+380671234567"));
        _booking.SendCodeAsync("+380671234567", name, Arg.Any<CancellationToken>())
            .Returns(new WidgetPhoneResult(WidgetPhoneStep.CodeSent, null, "+380671234567"));
        cut.Find(".bw-class").Click();
        cut.Find("input[name=widget-phone]").Change("0671234567");
        cut.Find("#bw-form").Submit();
        cut.Find("input[name=widget-name]").Change(name);
        cut.Find("#bw-form").Submit();
    }

    // Days are counted from the studio's own "today", which is what the page's day strip starts on.
    private BookingWidgetClass Class(
        string title, int day, int hour, Guid? teacher = null, string? teacherName = null,
        string? discipline = "yoga", long? price = 35000, int booked = 2, int capacity = 12, bool online = false)
    {
        var studioTime = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>();
        var start = studioTime.FromWallClock(studioTime.Today.AddDays(day).AddHours(hour));
        return new BookingWidgetClass(Guid.NewGuid(), title, start, start.AddHours(1), capacity, booked, price,
            teacher, teacherName, null, discipline, Online: online, Individual: false);
    }

    private IRenderedComponent<BookingWidgetPage> RenderPage(
        WidgetFirstStep firstStep, string colour = "#495e30", string ink = WidgetColour.LightInk, params BookingWidgetClass[] classes)
    {
        _client.GetAsync("sintez", Arg.Any<CancellationToken>())
            .Returns(new BookingWidgetView("sintez", "Sintez", colour, ink, firstStep, classes));
        var cut = Render<BookingWidgetPage>(p => p.Add(c => c.Slug, "sintez"));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bw-skeleton")));
        return cut;
    }

    private static string Title(IRenderedComponent<BookingWidgetPage> cut) => cut.Find("#bw-title").TextContent.Trim();

    private static List<string> Rows(IRenderedComponent<BookingWidgetPage> cut) =>
        [.. cut.FindAll(".bw-row .bw-row-name").Select(e => e.TextContent.Trim())];

    [Fact]
    public void NoWidget_IsTheOneUnavailableState()
    {
        _client.GetAsync("sintez", Arg.Any<CancellationToken>()).Returns((BookingWidgetView?)null);

        var cut = Render<BookingWidgetPage>(p => p.Add(c => c.Slug, "sintez"));

        cut.WaitForAssertion(() => Assert.Contains("Service temporarily unavailable", cut.Markup));
        Assert.Empty(cut.FindAll(".bw-row, .bw-class, .bw-confirm"));
    }

    [Fact]
    public void AFailedRead_IsTheSameUnavailableState()
    {
        _client.GetAsync("sintez", Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());

        var cut = Render<BookingWidgetPage>(p => p.Add(c => c.Slug, "sintez"));

        cut.WaitForAssertion(() => Assert.Contains("Service temporarily unavailable", cut.Markup));
    }

    [Fact]
    public void AStudioWithNoOpenClass_SaysSo_AndOffersNothingToPick()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline);

        Assert.Contains("No open classes in the next two weeks.", cut.Markup);
        Assert.Empty(cut.FindAll(".bw-row, .bw-day"));
    }

    [Fact]
    public void OneDisciplineAndOneTeacher_SkipsBothSteps_AndOpensOnTheClasses()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Hatha", 1, 9, Olena, "Olena"));

        Assert.Equal("Classes", Title(cut));
        Assert.Single(cut.FindAll(".bw-class"));
        // Nothing to go back to: both steps were skipped.
        Assert.Empty(cut.FindAll("button.bw-back"));
    }

    [Fact]
    public void DisciplineFirst_ThenOnlyTheTeachersOfThatDiscipline()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
        [
            Class("Hatha", 1, 9, Olena, "Olena", "yoga"),
            Class("Yin", 2, 18, Marko, "Marko", "yoga"),
            Class("Stretch", 1, 19, Marko, "Marko", "stretching"),
        ]);

        Assert.Equal("Discipline", Title(cut));
        Assert.Equal("All classes", Rows(cut)[0]);
        Assert.Equal(3, Rows(cut).Count);

        // «stretching» has one teacher only, so the teacher step is skipped for it.
        cut.FindAll(".bw-row").Single(r => r.TextContent.Contains("1 class")).Click();
        Assert.Equal("Classes", Title(cut));
        Assert.Equal("Stretch", cut.Find(".bw-class-name").TextContent);

        cut.Find("button.bw-back").Click();
        Assert.Equal("Discipline", Title(cut));
        cut.FindAll(".bw-row").Single(r => r.TextContent.Contains("2 classes")).Click();
        Assert.Equal("Teacher", Title(cut));
        Assert.Equal(["Any teacher", "Marko", "Olena"], Rows(cut));
    }

    [Fact]
    public void TeacherFirst_WhenTheStudioChoseIt()
    {
        var cut = RenderPage(WidgetFirstStep.Teacher, classes:
        [
            Class("Hatha", 1, 9, Olena, "Olena", "yoga"),
            Class("Stretch", 1, 19, Marko, "Marko", "stretching"),
        ]);

        Assert.Equal("Teacher", Title(cut));
        Assert.Equal(["Any teacher", "Marko", "Olena"], Rows(cut));
    }

    [Fact]
    public void AClassWithNoTeacher_IsReachableThroughAnyTeacherOnly()
    {
        var cut = RenderPage(WidgetFirstStep.Teacher, classes:
        [
            Class("Hatha", 1, 9, Olena, "Olena"),
            Class("Yin", 1, 11, Marko, "Marko"),
            Class("Open practice", 1, 13),
        ]);

        Assert.Equal(["Any teacher", "Marko", "Olena"], Rows(cut));
        cut.FindAll(".bw-row")[0].Click();

        Assert.Equal(3, cut.FindAll(".bw-class").Count);
    }

    [Fact]
    public void TheDayStrip_HasFourteenDays_OpensOnTheFirstWithAClass_AndDisablesTheRest()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
        [
            Class("Hatha", 2, 9, Olena, "Olena"),
            Class("Evening hatha", 2, 19, Olena, "Olena"),
            Class("Later hatha", 5, 13, Olena, "Olena"),
        ]);

        var days = cut.FindAll(".bw-day");
        Assert.Equal(14, days.Count);
        Assert.Equal(2, days.Count(d => !d.HasAttribute("disabled")));
        Assert.Equal("true", days[2].GetAttribute("aria-pressed"));
        Assert.Equal(["Morning", "Evening"], cut.FindAll(".bw-part").Select(p => p.TextContent));
        Assert.Equal(["Hatha", "Evening hatha"], cut.FindAll(".bw-class-name").Select(n => n.TextContent));

        days[5].Click();

        Assert.Equal(["Afternoon"], cut.FindAll(".bw-part").Select(p => p.TextContent));
        Assert.Equal("Later hatha", cut.Find(".bw-class-name").TextContent);
    }

    // D30-K3 / D30-W1 (#7516, board Widget) — the schedule says whose clock and what it holds, names the first two days, and has no queue key: a full class is not in the list at all.
    [Fact]
    public void TheSchedule_SaysTheStudiosCityAndThatOnlyFreeSeatsAreListed_AndNamesTodayAndTomorrow()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
        [
            Class("Hatha", 0, 20, Olena, "Olena"),
            Class("Evening hatha", 1, 19, Olena, "Olena"),
        ]);

        Assert.Equal("Kyiv · only free seats", cut.Find(".bw-sub").TextContent.Trim());
        var days = cut.FindAll(".bw-day small").Select(d => d.TextContent.Trim()).ToList();
        Assert.Equal(["Today", "Tomorrow"], days.Take(2));
        Assert.DoesNotContain("Today", days.Skip(2));
        Assert.DoesNotContain("queue", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("У чергу", cut.Markup, StringComparison.Ordinal);
    }

    // The read spills into a fifteenth calendar day; the strip has fourteen. A class there must not be
    // counted in a step's rows and then be impossible to choose.
    [Fact]
    public void AClassBeyondTheLastDayOfTheStrip_IsNotCountedAndNotOffered()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
        [
            Class("Hatha", 13, 9, Olena, "Olena", "yoga"),
            Class("Out of range", 14, 1, Marko, "Marko", "stretching"),
        ]);

        // One discipline and one teacher remain, so both steps are skipped and the last day is open.
        Assert.Equal("Classes", Title(cut));
        Assert.Equal("true", cut.FindAll(".bw-day")[13].GetAttribute("aria-pressed"));
        Assert.Equal("Hatha", Assert.Single(cut.FindAll(".bw-class-name")).TextContent);
    }

    [Fact]
    public void AClassRow_ShowsPriceOrFree_AndTheFillAsDotsWithANumber()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
        [
            Class("Paid", 1, 9, Olena, "Olena", price: 35000, booked: 5, capacity: 12),
            Class("Free", 1, 11, Olena, "Olena", price: 0),
            Class("Unpriced", 1, 13, Olena, "Olena", price: null),
        ]);

        var prices = cut.FindAll(".bw-class-price").Select(p => p.TextContent.Trim()).ToList();
        Assert.Contains("350", prices[0]);
        Assert.Equal("Free", prices[1]);
        Assert.Equal(string.Empty, prices[2]);
        Assert.Contains("5", cut.FindAll(".bw-class-fill")[0].TextContent);
        Assert.Contains("12", cut.FindAll(".bw-class-fill")[0].TextContent);
        Assert.Contains("Olena", cut.FindAll(".bw-class-sub")[0].TextContent);
    }

    [Fact]
    public void AClassThatRequiresPrepayment_IsHandedToTheFullBookingPage_ByARealLinkInTheStudiosColour()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        _booking.GetTermsAsync("sintez", hatha.SlotId, Arg.Any<CancellationToken>())
            .Returns(new WidgetSlotTerms(WidgetBookingPath.HandOff, 35000, OffersOnlinePayment: false));
        var cut = RenderPage(WidgetFirstStep.Discipline, "#c08a7a", WidgetColour.DarkInk, hatha);

        cut.Find(".bw-class").Click();

        Assert.Equal("Booking", Title(cut));
        Assert.Equal("Hatha", cut.Find(".bw-chosen").TextContent);
        Assert.Contains("This class is paid online.", cut.Markup);
        // A studio that requires prepayment gets NO in-frame booking: no phone field, no submit key.
        Assert.Empty(cut.FindAll("input, button[type=submit]"));
        var link = cut.Find("a.bw-confirm");
        Assert.Equal($"/s/sintez/book/{hatha.SlotId}?utm_source=widget&utm_medium=flowos", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener", link.GetAttribute("rel"));
        Assert.Equal("#c08a7a", link.QuerySelector("rect")!.GetAttribute("fill"));
        Assert.Contains("bw-confirm--dark-ink", link.ClassList);

        cut.Find("button.bw-back").Click();
        Assert.Equal("Classes", Title(cut));
    }

    [Fact]
    public void AClassSettledAtTheStudio_OpensThePhoneStep_AndOffersOnlinePaymentOnlyWhenTheStudioDoes()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);

        cut.Find(".bw-class").Click();

        Assert.NotEmpty(cut.FindAll("input[name=widget-phone]"));
        Assert.Equal("Next", cut.Find("button.bw-confirm").TextContent.Trim());
        Assert.Contains("Pay at the studio.", cut.Markup);
        Assert.Empty(cut.FindAll("a.bw-link"));

        cut.Find("button.bw-back").Click();
        _booking.GetTermsAsync("sintez", hatha.SlotId, Arg.Any<CancellationToken>())
            .Returns(new WidgetSlotTerms(WidgetBookingPath.InFrame, 35000, OffersOnlinePayment: true));
        cut.Find(".bw-class").Click();

        var payOnline = cut.Find("a.bw-link");
        Assert.Equal($"/s/sintez/book/{hatha.SlotId}?utm_source=widget&utm_medium=flowos", payOnline.GetAttribute("href"));
        Assert.Equal("_blank", payOnline.GetAttribute("target"));
    }

    [Fact]
    public void ANumberWithNoAccount_GivesANameThenACode_AndIsBookedAsAGuest()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetBookingResult(true, null, WidgetSettlement.PayAtStudio, 35000));

        ToCodeStep(cut);
        Assert.Contains("+380671234567", cut.Markup);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("You're booked", cut.Markup));
        Assert.Contains("Pay at the studio — ", cut.Markup);
        Assert.Contains("350", cut.Find(".bw-note").TextContent);
        // Confirmed: nothing to go back to, one ghost key to book another.
        Assert.Empty(cut.FindAll("button.bw-back"));
        Assert.Equal("Book another", cut.Find("button.bw-ghost").TextContent.Trim());
        Assert.Empty(cut.FindAll(".bw-confirm"));
    }

    // DEC-457 — the switch stands with the consent line: on where the visitor's country allows it, and the booking carries what the visitor did with it.
    [Theory]
    [InlineData("UA", false, true, FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis.LeftOn)]
    [InlineData("UA", true, false, null)]
    [InlineData(null, false, false, null)]
    [InlineData(null, true, true, FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis.TurnedOn)]
    public void TheNewsSwitch_StartsByTheCountry_AndTheBookingCarriesWhatTheVisitorDid(
        string? country, bool press, bool on, FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis? carried)
    {
        if (country is not null)
            UseVisitorCountry(country);
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetBookingResult(true, null, WidgetSettlement.PayAtStudio, 35000));

        ToCodeStep(cut);
        if (press)
            cut.Find(".bw-news [role=switch]").Click();
        Assert.Equal(on ? "true" : "false", cut.Find(".bw-news [role=switch]").GetAttribute("aria-checked"));
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("You're booked", cut.Markup));
        _booking.Received(1).BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), carried, Arg.Any<CancellationToken>());
    }

    // Owner ruling 2026-10-10: a number keyed to one account books as that account — no name asked, the
    // code goes out at once, and the confirmed state says what the account's own booking would.
    [Fact]
    public void ANumberWithAnAccount_SkipsTheName_AndTheConfirmedStateNamesTheMembership()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof(hasAccount: true);
        _booking.SubmitPhoneAsync("0671234567", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetPhoneResult(WidgetPhoneStep.CodeSent, null, "+380671234567"));
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, null, Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetBookingResult(true, null, WidgetSettlement.Membership, null));

        cut.Find(".bw-class").Click();
        cut.Find("input[name=widget-phone]").Change("0671234567");
        cut.Find("#bw-form").Submit();

        Assert.Empty(cut.FindAll("input[name=widget-name]"));
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Your membership covers this class.", cut.Markup));
        Assert.DoesNotContain("Pay at the studio", cut.Markup);
    }

    [Fact]
    public void ANumberThatCannotBeTiedToOneAccount_IsHandedOff_WithNoCodeStep_AndCanBeChanged()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        _booking.SubmitPhoneAsync("0671234567", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetPhoneResult(WidgetPhoneStep.HandOff, null, "+380671234567"));

        cut.Find(".bw-class").Click();
        cut.Find("input[name=widget-phone]").Change("0671234567");
        cut.Find("#bw-form").Submit();

        Assert.Contains("tied to a FlowOS account with another way to sign in", cut.Markup);
        Assert.Equal($"/s/sintez/book/{hatha.SlotId}?utm_source=widget&utm_medium=flowos", cut.Find("a.bw-confirm").GetAttribute("href"));
        Assert.Empty(cut.FindAll("input"));

        cut.Find("button.bw-link").Click();
        Assert.NotEmpty(cut.FindAll("input[name=widget-phone]"));
    }

    [Fact]
    public void AWrongCode_StaysOnTheCodeStep_AndSaysWhy()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Hatha", 1, 9, Olena, "Olena"));
        _booking.VerifyAsync("+380671234567", "000000", Arg.Any<CancellationToken>())
            .Returns(new WidgetVerifyResult(null, "auth.phone_otp_incorrect"));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("000000");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#bw-error")));
        Assert.NotEmpty(cut.FindAll("input[name=widget-code]"));
        _booking.DidNotReceive().BookAsync(
            Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<WidgetPhoneProof>(), Arg.Any<string?>(), Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>());
    }

    // DEC-282 item 3 (D28-C1) — the line says how many tries are left; at none the confirm is off until a new code is asked for.
    [Fact]
    public void AWrongCode_SaysHowManyTriesAreLeft()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Hatha", 1, 9, Olena, "Olena"));
        _booking.VerifyAsync("+380671234567", "000000", Arg.Any<CancellationToken>())
            .Returns(new WidgetVerifyResult(null, "auth.phone_otp_incorrect", AttemptsLeft: 2));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("000000");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("Code doesn't match · 2 attempts left", cut.Find("#bw-error").TextContent));
        Assert.False(cut.Find("button.bw-confirm").HasAttribute("disabled"));
    }

    [Fact]
    public void AWrongCode_WithNoTriesLeft_LocksTheConfirm()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Hatha", 1, 9, Olena, "Olena"));
        _booking.VerifyAsync("+380671234567", "000000", Arg.Any<CancellationToken>())
            .Returns(new WidgetVerifyResult(null, "auth.phone_otp_attempts_exceeded", AttemptsLeft: 0));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("000000");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#bw-error")));
        Assert.True(cut.Find("button.bw-confirm").HasAttribute("disabled"));
    }

    // D28-C2 — a code was just sent, so «Надіслати ще раз» counts down; a resend the server refuses as too soon shows the seconds left, not the generic error.
    [Fact]
    public void TheResend_CountsDown_AndATooSoonRefusalShowsTheSecondsLeftNotAnError()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Hatha", 1, 9, Olena, "Olena"));
        ToCodeStep(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcr-timer")));
        Assert.True(cut.Find(".pcr-btn").HasAttribute("disabled"));

        _booking.SendCodeAsync("+380671234567", "Olha", Arg.Any<CancellationToken>())
            .Returns(new WidgetPhoneResult(null, "auth.phone_otp_resend_too_soon", "+380671234567", RetryAfterSeconds: 42));
        cut.InvokeAsync(() => cut.FindComponent<FlowOS.Web.Components.Shared.PhoneCodeResend>().Instance.OnResend.InvokeAsync());

        cut.WaitForAssertion(() => _booking.Received(2).SendCodeAsync("+380671234567", "Olha", Arg.Any<CancellationToken>()));
        Assert.Empty(cut.FindAll("#bw-error"));
        Assert.Equal("in 0:42", cut.Find(".pcr-timer").TextContent);
        Assert.NotEmpty(cut.FindAll("input[name=widget-code]"));
    }

    // A class that closed returns to the class list, re-read — seats are never kept. (A seat that was TAKEN while the form was filled has its own screen, below.)
    [Theory]
    [InlineData("booking.class_already_started", "Booking for this class has closed. Pick another.")]
    public void AClassThatCanNoLongerBeBooked_ReturnsToTheList_ReRead_WithTheReason(string refusal, string message)
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(WidgetBookingResult.Refused(refusal));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("Classes", Title(cut)));
        Assert.Equal(message, cut.Find(".bw-error").TextContent);
        _client.Received(2).GetAsync("sintez", Arg.Any<CancellationToken>());
    }

    // D30-K4 (board WidgetBookTaken): the last seat went while the form was filled — the plate, the way to the queue ON /s as a real link, and the way back to the classes. Not the list with an error above it.
    [Fact]
    public void ALastSeatTakenAfterSending_ShowsThePlate_AndALinkToTheQueueOnTheBookingPage()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(WidgetBookingResult.Refused("booking.class_is_full"));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=widget-taken]")));
        Assert.Contains("The last seat has just been taken", cut.Find("[data-testid=widget-taken]").TextContent);
        var queue = cut.Find("a.bw-confirm");
        Assert.Equal($"/s/sintez/book/{hatha.SlotId}?utm_source=widget&utm_medium=flowos", queue.GetAttribute("href"));
        Assert.Equal("_blank", queue.GetAttribute("target"));
        Assert.Contains("Join the queue on the FlowOS site", queue.TextContent);
        Assert.Empty(cut.FindAll(".bw-error"));
        // No queue key inside the frame: the queue is a page of /s.
        Assert.Empty(cut.FindAll("button.bw-confirm"));

        cut.Find("button.bw-link").Click();
        cut.WaitForAssertion(() => Assert.Equal("Classes", Title(cut)));
    }

    // D30-K1 (board WidgetBook): booking is the consent, said before the key that books, and the line adds that an account can be made AFTER the booking. The legal pages open outside the frame.
    [Fact]
    public void TheFormSaysThatBookingIsTheConsent_AndThatAnAccountCanBeMadeAfter_WithLinksThatLeaveTheFrame()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);

        ToCodeStep(cut);

        var line = cut.Find("[data-testid=widget-consent]");
        Assert.Contains("An FlowOS account can be created after you book.", line.TextContent);
        Assert.Equal(["/terms", "/privacy"], line.QuerySelectorAll("a").Select(a => a.GetAttribute("href")!).ToArray());
        Assert.All(line.QuerySelectorAll("a"), a => Assert.Equal("_blank", a.GetAttribute("target")));
    }

    // D30-K1 / ADR-0024: a frame holds no cookie, so nothing in it can make or sign into an account — no switch, no e-mail field, no «create an account» checkbox on any step of the form.
    [Fact]
    public void NoStepOfTheForm_HasAnAccountSwitch_AnEmailField_OrACheckbox()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);

        cut.Find(".bw-class").Click();
        AssertNoAccountControls(cut);
        _booking.SubmitPhoneAsync("0671234567", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetPhoneResult(WidgetPhoneStep.NeedName, null, "+380671234567"));
        cut.Find("input[name=widget-phone]").Change("0671234567");
        cut.Find("#bw-form").Submit();
        AssertNoAccountControls(cut);
        Assert.NotEmpty(cut.FindAll("input[name=widget-name]"));
    }

    private static void AssertNoAccountControls(IRenderedComponent<BookingWidgetPage> cut)
    {
        // The one switch of the form is «Новини простору» with the consent line (DEC-457); none makes an account.
        Assert.Equal(cut.FindAll(".bw-news [role=switch]").Count, cut.FindAll("[role=switch]").Count);
        Assert.Empty(cut.FindAll("input[type=checkbox]"));
        Assert.Empty(cut.FindAll("input[type=email]"));
        Assert.Empty(cut.FindAll("input[name*=mail i]"));
    }

    // D30-K1 (board WidgetBookDone): the confirmed screen offers the account as a link OUT, after the booking.
    [Fact]
    public void TheConfirmedScreen_OffersTheAccountAsALinkOutOfTheFrame()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetBookingResult(true, null, WidgetSettlement.PayAtStudio, 35000));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("You're booked", cut.Markup));
        var link = cut.Find("[data-testid=widget-create-account]");
        Assert.Equal("/account/sign-in", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("Create an account", link.TextContent.Trim());
        AssertNoAccountControls(cut);
    }

    [Fact]
    public void ARefusalThatLeavesTheClassBookable_StaysOnTheForm()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(WidgetBookingResult.Refused("booking.duplicate_active_booking"));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("You are already booked for this class.", cut.Find("#bw-error").TextContent));
        Assert.Equal("Booking", Title(cut));

        // The code is spent: the form must not ask for it again. A retry books on the proof.
        Assert.Empty(cut.FindAll("input[name=widget-code]"));
        cut.Find("#bw-form").Submit();
        cut.WaitForAssertion(() => _booking.Received(2).BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>()));
        _booking.Received(1).VerifyAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AFailedReadOfTheTerms_ReturnsToTheList_InsteadOfBlankingTheSheet()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        _booking.GetTermsAsync("sintez", hatha.SlotId, Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);

        cut.Find(".bw-class").Click();

        cut.WaitForAssertion(() => Assert.Equal("Classes", Title(cut)));
        Assert.Equal("Something went wrong. Try again.", cut.Find(".bw-error").TextContent);
    }

    // The visitor goes back and picks another class while the first one's terms are still being read:
    // the late answer about the first class must not be applied to the second.
    [Fact]
    public void ALateAnswerAboutOneClass_IsNotAppliedToAnother()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var yin = Class("Yin", 1, 18, Olena, "Olena");
        var slow = new TaskCompletionSource<WidgetSlotTerms>();
        _booking.GetTermsAsync("sintez", hatha.SlotId, Arg.Any<CancellationToken>()).Returns(slow.Task);
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: [hatha, yin]);

        cut.FindAll(".bw-class")[0].Click();
        cut.Find("button.bw-back").Click();
        cut.FindAll(".bw-class")[1].Click();
        cut.InvokeAsync(() => slow.SetResult(new WidgetSlotTerms(WidgetBookingPath.HandOff, 35000, false)));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=widget-phone]")));
        Assert.Equal("Yin", cut.Find(".bw-chosen").TextContent);
        Assert.DoesNotContain("This class is paid online.", cut.Markup);
    }

    [Fact]
    public void AnUnmappedRefusal_GetsTheGenericText_NeverTheRawKey()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(WidgetBookingResult.Refused("booking.some_future_invariant"));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("Something went wrong. Try again.", cut.Find("#bw-error").TextContent));
        Assert.DoesNotContain("booking.some_future_invariant", cut.Markup);
    }

    [Fact]
    public void AClassGoneByTheTimeItIsChosen_ReturnsToTheListWithTheReason()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        _booking.GetTermsAsync("sintez", hatha.SlotId, Arg.Any<CancellationToken>())
            .Returns(new WidgetSlotTerms(WidgetBookingPath.Gone, null, false));
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);

        cut.Find(".bw-class").Click();

        cut.WaitForAssertion(() => Assert.Equal("Classes", Title(cut)));
        Assert.Contains("Booking for this class has closed.", cut.Find(".bw-error").TextContent);
    }

    // A phone proven once in this open widget books the next class without a second code.
    [Fact]
    public void BookingAnotherClass_ReusesTheProvenPhone_AndAsksForNoSecondCode()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var yin = Class("Yin", 1, 18, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: [hatha, yin]);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", Arg.Any<Guid>(), proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetBookingResult(true, null, WidgetSettlement.Free, null));
        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();
        cut.WaitForAssertion(() => Assert.Contains("You're booked", cut.Markup));

        cut.Find("button.bw-ghost").Click();
        cut.WaitForAssertion(() => Assert.Equal("Classes", Title(cut)));
        cut.FindAll(".bw-class")[1].Click();

        Assert.Empty(cut.FindAll("input"));
        Assert.Equal("Book", cut.Find("button.bw-confirm").TextContent.Trim());
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => _booking.Received(1).BookAsync("sintez", yin.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>()));
        _booking.Received(1).VerifyAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    // ADR-0024 §7 — the frame posts to ONE origin, and only one the studio declared. The page renders that
    // origin for embed-frame.js to read; a host that is not on the list gets no marker, and so no messages.
    [Theory]
    [InlineData("https://studio.example", true)]
    [InlineData("https://evil.example", false)]
    [InlineData("https://studio.example.evil.example", false)]
    [InlineData("*", false)]
    [InlineData(null, false)]
    public void TheHostMarker_IsRenderedOnlyForAnOriginTheStudioDeclared(string? host, bool expected)
    {
        _client.GetAsync("sintez", Arg.Any<CancellationToken>())
            .Returns(new BookingWidgetView("sintez", "Sintez", "#495e30", WidgetColour.LightInk, WidgetFirstStep.Discipline, []));
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo(host is null ? "/embed/s/sintez" : $"/embed/s/sintez?host={Uri.EscapeDataString(host)}");

        var cut = Render<BookingWidgetPage>(p => p.Add(c => c.Slug, "sintez"));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bw-skeleton")));

        var markers = cut.FindAll("#bw-host");
        Assert.Equal(expected ? 1 : 0, markers.Count);
        if (expected)
            Assert.Equal(host, markers[0].GetAttribute("data-origin"));
    }

    // The analytics events carry a discipline and a class start, and nothing about the person.
    [Fact]
    public void ChoosingAndBooking_AnnounceTwoEvents_WithNoPersonalData()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetBookingResult(true, null, WidgetSettlement.Free, null));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();
        cut.WaitForAssertion(() => Assert.Contains("You're booked", cut.Markup));

        Assert.Equal(["service_selected", "booking_complete"], _events.Invocations.Select(i => (string)i.Arguments[0]!));
        var payloads = string.Join("|", _events.Invocations.Select(i => System.Text.Json.JsonSerializer.Serialize(i.Arguments[1])));
        Assert.Contains("\"start\":", payloads);
        Assert.DoesNotContain("0671234567", payloads);
        Assert.DoesNotContain("Olha", payloads);
        Assert.DoesNotContain(hatha.SlotId.ToString(), payloads, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Olena.ToString(), payloads, StringComparison.OrdinalIgnoreCase);
    }

    // ADR-0024 §9 — no internal id leaves the origin. The teacher's id is used server-side to filter;
    // what is rendered is a positional key.
    [Fact]
    public void ATeachersId_NeverReachesTheMarkup()
    {
        var cut = RenderPage(WidgetFirstStep.Teacher, classes:
        [
            Class("Hatha", 1, 9, Olena, "Olena", "yoga"),
            Class("Stretch", 1, 19, Marko, "Marko", "stretching"),
        ]);
        Assert.DoesNotContain(Olena.ToString(), cut.Markup, StringComparison.OrdinalIgnoreCase);

        cut.FindAll(".bw-row").Single(r => r.TextContent.Contains("Olena")).Click();

        Assert.DoesNotContain(Olena.ToString(), cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Marko.ToString(), cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // #7256 — the campaign the visitor reached the studio's page with travels into the booking; the studio's
    // site is named as the referrer only when it is on the declared list; nothing else of the URL is read.
    [Theory]
    [InlineData("https://studio.example", "studio.example")]
    [InlineData("https://elsewhere.example", null)]
    public void ABookingInTheFrame_CarriesTheCampaign_AndTheDeclaredSiteOnly(string host, string? expectedReferrer)
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo(
            $"/embed/s/sintez?host={Uri.EscapeDataString(host)}&utm_source=instagram&utm_campaign=blogger_x&utm_id=42&ref=friend");
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        AttributionInfo? recorded = null;
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Do<AttributionInfo?>(a => recorded = a), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetBookingResult(true, null, WidgetSettlement.PayAtStudio, 35000));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("You're booked", cut.Markup));
        Assert.Equal(new AttributionInfo("instagram", null, "blogger_x", null, null, expectedReferrer), recorded);
    }

    // #7263 — a booking that ends on the studio's page must say where it came from too: the hand-off link
    // carries the campaign and the declared site, and never a site the studio did not declare.
    [Theory]
    [InlineData("https://studio.example", "?utm_source=instagram&utm_campaign=blogger_x&fos_ref=studio.example")]
    [InlineData("https://elsewhere.example", "?utm_source=instagram&utm_campaign=blogger_x")]
    public void AHandOff_CarriesTheCampaign_AndTheDeclaredSiteOnly(string host, string expectedQuery)
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo(
            $"/embed/s/sintez?host={Uri.EscapeDataString(host)}&utm_source=instagram&utm_campaign=blogger_x&utm_id=42&ref=friend");
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        _booking.GetTermsAsync("sintez", hatha.SlotId, Arg.Any<CancellationToken>())
            .Returns(new WidgetSlotTerms(WidgetBookingPath.HandOff, 35000, OffersOnlinePayment: false));
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);

        cut.Find(".bw-class").Click();

        Assert.Equal($"/s/sintez/book/{hatha.SlotId}{expectedQuery}", cut.Find("a.bw-confirm").GetAttribute("href"));
    }

    // DEC-341/342 (#7635) — with no campaign of the studio's own, the frame's booking says it came in by the widget.
    [Fact]
    public void ABookingInTheFrame_WithNoCampaignOfTheStudios_IsMarkedAsTheWidget()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: hatha);
        var proof = Proof();
        _booking.VerifyAsync("+380671234567", "123456", Arg.Any<CancellationToken>()).Returns(new WidgetVerifyResult(proof, null));
        _booking.BookAsync("sintez", hatha.SlotId, proof, "Olha", Arg.Any<AttributionInfo?>(), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>())
            .Returns(new WidgetBookingResult(true, null, WidgetSettlement.PayAtStudio, 35000));

        ToCodeStep(cut);
        cut.Find("input[name=widget-code]").Change("123456");
        cut.Find("#bw-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("You're booked", cut.Markup));
        _booking.Received(1).BookAsync("sintez", hatha.SlotId, proof, "Olha", new AttributionInfo("widget", "flowos", null, null, null, null), Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis?>(), Arg.Any<CancellationToken>());
    }

    private void OpenedFrom(string zone) =>
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>()
            .NavigateTo($"/embed/s/sintez?tz={Uri.EscapeDataString(zone)}");

    // #7257 — the studio here is on Kyiv time; Warsaw is one hour behind it all year.
    [Fact]
    public void AVisitorOnAnotherClock_IsToldWhoseClockTheListIsOn_AndTheTimesStayTheStudios()
    {
        OpenedFrom("Europe/Warsaw");

        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Hatha", 1, 9, Olena, "Olena"));

        Assert.StartsWith("Studio time · GMT+", cut.Find(".bw-zone").TextContent.Trim());
        Assert.Equal("09:00", cut.Find(".bw-class-time").TextContent.Trim());
        Assert.DoesNotContain("your time", cut.Find(".bw-class-sub").TextContent);
    }

    [Fact]
    public void AnOnlineClass_AlsoShowsTheVisitorsOwnTime_AnInPersonOneNever()
    {
        OpenedFrom("Europe/Warsaw");

        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
            [Class("Hatha", 1, 9, Olena, "Olena"), Class("Breath", 1, 20, Olena, "Olena", online: true)]);

        var subs = cut.FindAll(".bw-class-sub").Select(e => e.TextContent.Trim()).ToList();
        Assert.DoesNotContain("your time", subs[0]);
        Assert.EndsWith("Online · 19:00 your time", subs[1]);
        Assert.Equal(["09:00", "20:00"], cut.FindAll(".bw-class-time").Select(e => e.TextContent.Trim()));

        cut.FindAll(".bw-class")[1].Click();

        cut.WaitForAssertion(() => Assert.Contains("Your time", cut.Find(".fef").TextContent));
        var when = cut.FindAll(".fef-when").Select(e => e.TextContent).ToList();
        Assert.Contains("20:00", when[0]);
        Assert.Contains("GMT+", when[0]);
        Assert.Contains("19:00", when[1]);
    }

    [Fact]
    public void AnInPersonClass_ChosenFromAnotherClock_NamesTheStudiosOffset_AndAddsNoSecondTime()
    {
        OpenedFrom("Europe/Warsaw");
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Hatha", 1, 9, Olena, "Olena"));

        cut.Find(".bw-class").Click();

        cut.WaitForAssertion(() => Assert.Contains("GMT+", cut.Find(".fef-when").TextContent));
        Assert.Single(cut.FindAll(".fef-when"));
        Assert.DoesNotContain("Your time", cut.Find(".fef").TextContent);
    }

    [Fact]
    public void AnOnlineClassThatFallsOnAnotherDayForTheVisitor_LeadsWithTheirWeekday()
    {
        OpenedFrom("America/New_York");

        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Night", 2, 2, Olena, "Olena", online: true));

        var studioTime = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>();
        var theirDay = studioTime.Today.AddDays(1).ToString("ddd", System.Globalization.CultureInfo.CurrentUICulture);
        Assert.Contains($"{theirDay} ", cut.Find(".bw-class-sub").TextContent);
        Assert.EndsWith("your time", cut.Find(".bw-class-sub").TextContent.Trim());
        Assert.Equal("02:00", cut.Find(".bw-class-time").TextContent.Trim());
    }

    [Theory]
    [InlineData("Europe/Kyiv")]
    [InlineData("Not/AZone")]
    [InlineData("")]
    public void TheStudiosOwnClock_AnUnknownZone_OrNone_ChangesNothing(string zone)
    {
        OpenedFrom(zone);

        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Breath", 1, 20, Olena, "Olena", online: true));

        Assert.Empty(cut.FindAll(".bw-zone"));
        Assert.DoesNotContain("your time", cut.Markup);

        cut.Find(".bw-class").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fef-when")));
        Assert.DoesNotContain("GMT", cut.Find(".fef").TextContent);
    }

    [Fact]
    public void TheFramesLanguage_IsAppliedToTheRender()
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en");
            _client.GetAsync("sintez", Arg.Any<CancellationToken>())
                .Returns(new BookingWidgetView("sintez", "Sintez", "#495e30", WidgetColour.LightInk, WidgetFirstStep.Discipline, []));
            Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/embed/s/sintez?lang=uk");

            var cut = Render<BookingWidgetPage>(p => p.Add(c => c.Slug, "sintez"));

            cut.WaitForAssertion(() => Assert.Contains("Найближчими двома тижнями", cut.Markup));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }
}

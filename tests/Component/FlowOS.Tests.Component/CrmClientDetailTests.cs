using System.Globalization;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// The student card by the board (StudentCard · DeskStudents, #8286 layer 7a). The card carries no management actions of its own beyond the board's: «Змінити» by the
// name. Its keys are the host's, in the dock / the panel foot (ClientDetailTests, #9483).
public sealed class CrmClientDetailTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Visit = new(2026, 3, 3, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DoesNotRenderEditOrInactivateButtons_ForAnActiveClient()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard(status: "Active", isErased: false)));

        Assert.Empty(cut.FindAll(".cc-manage"));
    }

    // #3802 — a client may hold several memberships at one studio. One row per usable membership, the one a booking draws from first; the key sits on the first only.
    [Fact]
    public void RendersOneRowPerUsableMembership_NotJustTheFirst_AndTheKeyOnTheFirstOnly()
    {
        var until = new DateTimeOffset(2026, 11, 2, 0, 0, 0, TimeSpan.Zero);
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false, memberships:
        [
            Membership("Основний", 5, until),
            Membership("Запасний", 2, until.AddDays(30)),
        ])));

        var rows = cut.FindAll("[data-row=membership]");
        Assert.Equal(2, rows.Count);
        Assert.Contains("Основний", rows[0].TextContent);
        Assert.Contains("Запасний", rows[1].TextContent);
        Assert.NotEqual(string.Empty, rows[0].QuerySelector(".cc-row-key")!.TextContent.Trim());
        Assert.Equal(string.Empty, rows[1].QuerySelector(".cc-row-key")!.TextContent.Trim());
    }

    [Fact]
    public void ALimitedMembership_SaysHowManyAreLeft_AndTillWhen()
    {
        InCulture("uk", () =>
        {
            var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false, memberships:
                [Membership("8 занять", 5, new DateTimeOffset(2099, 11, 2, 0, 0, 0, TimeSpan.Zero))])));

            var row = cut.Find("[data-row=membership]");
            Assert.Equal("8 занять · лишилось 5", row.QuerySelector(".cc-row-main")!.TextContent.Trim());
            Assert.Equal("до 2 листопада 2099", row.QuerySelector(".cc-row-sub")!.TextContent.Trim());
        });
    }

    // RemainingVisits is 0 BY CONSTRUCTION for an unlimited membership — «лишилось 0» would read as «no visits left» on a fully usable plan.
    [Fact]
    public void AnUnlimitedMembership_NamesThePlanOnly_NeverZeroLeft()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false, memberships:
            [Membership("Безліміт на місяць", 0, new DateTimeOffset(2099, 11, 2, 0, 0, 0, TimeSpan.Zero), isUnlimited: true)])));

        Assert.Equal("Безліміт на місяць", cut.Find("[data-row=membership] .cc-row-main").TextContent.Trim());
    }

    // The client pays per class: an answer the operator needs, not an absence.
    [Fact]
    public void AClientWithNoMembership_IsPayAsYouGo()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)));

        Assert.Equal("Pay as you go", cut.Find("[data-row=membership] .cc-row-main").TextContent.Trim());
    }

    // «Відвідування» is what the attendance says; a person who never came has NO row — not a zero.
    [Fact]
    public void TheVisitsRow_ShowsTheCountAndTheLastDay_AndIsAbsentForSomeoneWhoNeverCame()
    {
        var with = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", false))
            .Add(c => c.Visits, new ClientVisitSummary(Visit.AddDays(-60), Visit, 41)));
        var without = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)));

        Assert.Equal("41", with.Find("[data-row=visits] .cc-row-main").TextContent.Trim());
        Assert.Contains("last", with.Find("[data-row=visits] .cc-row-sub").TextContent);
        Assert.Empty(without.FindAll("[data-row=visits]"));
    }

    private static readonly Guid NextSlot = Guid.NewGuid();
    private static readonly Guid PlanOnCard = Guid.NewGuid();

    // #13873, board StudentCard: a row with «›» opens what it names.
    [Fact]
    public void TheRowsOfTheCard_OpenTheClassThePaymentsOfThePersonAndThePlan()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Visit));
        var card = MakeCard("Active", false);
        var actor = Guid.NewGuid();
        var facts = new ClientCardFacts(
            new ClientNextClass(NextSlot, Visit.AddDays(3), "Mat Pilates", null),
            new ClientLastPayment(120_000, Visit.AddDays(-4), actor),
            new ClientLearning(PlanOnCard, "Основи віньяси", 4, 6, IsCompleted: false));
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, card).Add(c => c.Facts, facts));

        Assert.Equal($"/me/event/{NextSlot}", cut.Find("a[data-row=next]").GetAttribute("href"));
        Assert.Equal($"/me/feed?group=payments&payer={card.Id}&payer={actor}", cut.Find("a[data-row=payments]").GetAttribute("href"));
        Assert.Equal($"/admin/learning-paths/{PlanOnCard}", cut.Find("a[data-row=learning]").GetAttribute("href"));
        Assert.All(["next", "payments", "learning"], row => Assert.NotNull(cut.Find($"[data-row={row}] svg")));
    }

    // The cell reads one person's payments a year back: an older one would open onto nothing.
    [Fact]
    public void APaymentOlderThanTheCellReads_IsAPlainRow_WithoutTheArrow()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Visit));
        var facts = ClientCardFacts.None with { LastPayment = new ClientLastPayment(120_000, Visit.AddDays(-366)) };
        var row = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)).Add(c => c.Facts, facts)).Find("[data-row=payments]");

        Assert.False(row.HasAttribute("href"));
        Assert.Null(row.QuerySelector("svg"));
    }

    // D25-S3: the rows after «Відвідування» — each only when the person has it; a null part is no row, never a placeholder.
    [Fact]
    public void TheNextPaymentsAndLearningRows_AreDrawnFromTheFacts_AndAbsentWithout()
    {
        var facts = new ClientCardFacts(
            new ClientNextClass(NextSlot, Visit.AddDays(3), "Mat Pilates", "Камерний зал"),
            new ClientLastPayment(120_000, Visit.AddDays(-4)),
            new ClientLearning(PlanOnCard, "Основи віньяси", 4, 6, IsCompleted: false));
        var with = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)).Add(c => c.Facts, facts));
        var without = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)).Add(c => c.Facts, ClientCardFacts.None));

        Assert.Equal("Mat Pilates · Камерний зал", with.Find("[data-row=next] .cc-row-sub").TextContent.Trim());
        Assert.Contains("12:00", with.Find("[data-row=next] .cc-row-main").TextContent);
        Assert.Contains("1", with.Find("[data-row=payments] .cc-row-main").TextContent);
        Assert.Contains("₴", with.Find("[data-row=payments] .cc-row-main").TextContent);
        Assert.Equal("Основи віньяси", with.Find("[data-row=learning] .cc-row-main").TextContent.Trim());
        Assert.Equal("step 4 of 6", with.Find("[data-row=learning] .cc-row-sub").TextContent.Trim());
        Assert.Empty(without.FindAll("[data-row=next]"));
        Assert.Empty(without.FindAll("[data-row=payments]"));
        Assert.Empty(without.FindAll("[data-row=learning]"));
    }

    // D25-S1 / DEC-153: the contact status follows the eyebrow when the person has an account; a person with none gets no status.
    [Fact]
    public void TheEyebrow_CarriesTheContactStatus_OnlyForAPersonWithAnAccount()
    {
        InCulture("uk", () =>
        {
            var disclosed = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)).Add(c => c.Facts, new ClientCardFacts(null, null, null, true)));
            var closed = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)).Add(c => c.Facts, new ClientCardFacts(null, null, null, false)));
            var noAccount = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)).Add(c => c.Facts, ClientCardFacts.None));

            Assert.Equal("Учень · телефон розкрито", disclosed.Find(".cc-eyebrow").TextContent.Trim());
            Assert.Equal("Учень · контакт не розкрито", closed.Find(".cc-eyebrow").TextContent.Trim());
            Assert.Equal("Учень", noAccount.Find(".cc-eyebrow").TextContent.Trim());
        });
    }

    // «Учень · ходить з березня»: the first attended class names the month; no visit, no «з».
    [Fact]
    public void TheEyebrow_NamesTheMonthOfTheFirstVisit_AndIsPlainForSomeoneWhoNeverCame()
    {
        InCulture("uk", () =>
        {
            var since = Render<CrmClientDetail>(p => p
                .Add(c => c.Card, MakeCard("Active", false))
                .Add(c => c.Visits, new ClientVisitSummary(new DateTimeOffset(2020, 3, 3, 10, 0, 0, TimeSpan.Zero), Visit, 41)));
            var plain = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)));

            Assert.Equal("Учень · ходить з березня 2020", since.Find(".cc-eyebrow").TextContent.Trim());
            Assert.Equal("Учень", plain.Find(".cc-eyebrow").TextContent.Trim());
        });
    }

    // D27-S6: how the person came onto the list and the day; an unknown origin is no block (the list leaves its cell empty too).
    [Fact]
    public void TheSourceBlock_SaysHowAndWhen_AndIsAbsentWhenTheOriginIsUnknown()
    {
        InCulture("uk", () =>
        {
            var known = Render<CrmClientDetail>(p => p
                .Add(c => c.Card, MakeCard("Active", false) with { IsLinked = true })
                .Add(c => c.Origin, "Booking")
                .Add(c => c.RelationshipStartedAt, new DateTimeOffset(2020, 3, 3, 10, 0, 0, TimeSpan.Zero)));
            var unknown = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)));

            var block = known.Find("[data-block=source]");
            Assert.Contains("Запис на заняття · 3 березня 2020", block.TextContent);
            Assert.Contains("дані простору, не викладачів", block.TextContent);
            Assert.Empty(unknown.FindAll("[data-block=source]"));
        });
    }

    [Fact]
    public void ThePersonWithNoAccount_GetsNoAccountLineInTheSourceBlock()
    {
        var cut = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", false))
            .Add(c => c.Origin, "Guest"));

        Assert.Empty(cut.FindAll(".cc-source-sub"));
    }

    // DEC-282 item 5 (D28-K9, board DeskStudentCardPhoneUnconfirmed) — a guest who booked without a code: the source block adds that the phone is not confirmed.
    [Fact]
    public void ThePersonWhoBookedWithoutACode_GetsThePhoneUnconfirmedLineInTheSourceBlock()
    {
        InCulture("uk", () =>
        {
            var unconfirmed = Render<CrmClientDetail>(p => p
                .Add(c => c.Card, MakeCard("Active", false, phone: "+380671237611") with { IsPhoneUnconfirmed = true })
                .Add(c => c.Origin, "Guest"));
            var confirmed = Render<CrmClientDetail>(p => p
                .Add(c => c.Card, MakeCard("Active", false, phone: "+380671237611"))
                .Add(c => c.Origin, "Guest"));

            Assert.Equal("телефон не підтверджено", unconfirmed.Find("[data-block=source] [data-fact=phone-unconfirmed]").TextContent.Trim());
            Assert.Empty(confirmed.FindAll("[data-fact=phone-unconfirmed]"));
        });
    }

    [Fact]
    public void TheNote_NamesWhoSeesIt()
    {
        InCulture("uk", () =>
        {
            var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)));

            Assert.Contains("бачать власник і адміністратори", cut.Find(".cc-note-label").TextContent);
        });
    }

    // A status that is not «Активний» is a fact the host needs beside the name; an active person has no line.
    [Theory]
    [InlineData("Active", false)]
    [InlineData("Inactive", true)]
    [InlineData("Blocked", true)]
    public void TheStatusLine_AppearsOnlyForAPersonWhoIsNotActive(string status, bool shown)
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard(status, false)));

        Assert.Equal(shown, cut.FindAll(".cc-status").Count == 1);
    }

    // #7470 (DEC-271, D25-S2/K4) — an e-mail is never shown and never a mailto:, whatever the platform knows about it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheCard_NeverShowsAnEmail_OrAMailtoLink(bool confirmed)
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, isEmailConfirmed: confirmed)));

        Assert.DoesNotContain("maria@example.com", cut.Markup);
        Assert.Empty(cut.FindAll("a[href^='mailto:']"));
        Assert.Empty(cut.FindAll(".cc-section"));
    }

    // D25-S4: the note is the owner's and the administrators'; for anyone else the block is not drawn at all.
    [Fact]
    public void TheNote_IsAbsent_WhenTheViewerIsNotOwnerOrAdministrator()
    {
        var visible = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false)));
        var hidden = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false)).Add(c => c.NoteVisible, false));

        Assert.NotEmpty(visible.FindAll(".cc-note"));
        Assert.Empty(hidden.FindAll(".cc-note"));
    }

    [Fact]
    public void NoTrustDisclaimer()
    {
        InCulture("uk", () =>
        {
            var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false)));

            Assert.DoesNotContain("Довіра приватна", cut.Markup);
        });
    }

    // #6738 — a client with a linked account and a photo shows their face; everyone else keeps the letter circle.
    [Fact]
    public void ALinkedClientWithAPhoto_ShowsTheirFace_NotTheLetterCircle()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard(status: "Active", isErased: false) with { AvatarRef = "faces/maria.png" }));

        Assert.Contains("/media/faces/maria.png", cut.Find(".cc-hero").InnerHtml);
        Assert.Empty(cut.FindAll(".cc-avatar"));
    }

    [Fact]
    public void AClientWithNoPhoto_KeepsTheLetterCircle()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard(status: "Active", isErased: false)));

        Assert.Equal("М", cut.Find(".cc-avatar").TextContent.Trim());
        Assert.DoesNotContain("/media/", cut.Find(".cc-hero").InnerHtml);
    }

    private static MembershipDto Membership(string planName, int remainingVisits, DateTimeOffset validUntil, bool isUnlimited = false) => new(
        Id: Guid.NewGuid(),
        ClientId: Guid.NewGuid(),
        PlanName: planName,
        RemainingVisits: remainingVisits,
        Status: "Active",
        ValidFrom: new DateTimeOffset(new DateTime(2026, 8, 1), TimeSpan.Zero),
        ValidUntil: validUntil,
        IsUnlimited: isUnlimited);

    private static void InCulture(string culture, Action body)
    {
        var original = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = original;
        }
    }

    private static ClientCardModel MakeCard(
        string status, bool isErased, IReadOnlyList<MembershipDto>? memberships = null,
        string? phone = null, bool isEmailConfirmed = false, bool? isPhoneVerified = null,
        bool isTelegramConnected = false, bool isLinked = false) => new(
        Id: Guid.NewGuid(),
        FirstName: "Марія",
        LastName: "К.",
        Email: "maria@example.com",
        Phone: phone,
        Status: status,
        IsErased: isErased,
        IsLinked: isLinked,
        IsEmailConfirmed: isEmailConfirmed,
        IsPhoneVerified: isPhoneVerified,
        IsTelegramConnected: isTelegramConnected,
        PrivateNote: null,
        TotalBookings: 0,
        ConfirmedBookings: 0,
        LastSeenAt: null,
        UsableMemberships: memberships ?? [],
        RecentActivity: []);
}

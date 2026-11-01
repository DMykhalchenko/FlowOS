using System.Globalization;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// The student card by the board (StudentCard · DeskStudents, #8286 layer 7a). The card carries no management actions of its own beyond the board's: «Змінити» by the
// name, the primary pill, and — from the desktop breakpoint — «Ще · Записати на заняття» at its foot (CSS shows it; the dock keeps «Назад · Записати» on a phone).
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

    // D25-S3: the rows after «Відвідування» — each only when the person has it; a null part is no row, never a placeholder.
    [Fact]
    public void TheNextPaymentsAndLearningRows_AreDrawnFromTheFacts_AndAbsentWithout()
    {
        var facts = new ClientCardFacts(
            new ClientNextClass(Visit.AddDays(3), "Mat Pilates", "Камерний зал"),
            new ClientLastPayment(120_000, Visit.AddDays(-4)),
            new ClientLearning("Основи віньяси", 4, 6, IsCompleted: false));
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

    [Fact]
    public void TheNote_NamesWhoSeesIt()
    {
        InCulture("uk", () =>
        {
            var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)));

            Assert.Contains("бачать власник і адміністратори", cut.Find(".cc-note-label").TextContent);
        });
    }

    // «Написати» only where the host wired it — never a dead button (#2067).
    [Fact]
    public void ThePrimaryPill_IsAbsentWithoutADelegate_AndWritesWhenWired()
    {
        var bare = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)));
        Assert.Empty(bare.FindAll(".cc-actions"));

        var called = false;
        var wired = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", false))
            .Add(c => c.OnMessageClick, EventCallback.Factory.Create(this, () => called = true)));
        wired.Find(".cc-pill--primary").Click();
        Assert.True(called);
    }

    // The foot: «Записати на заняття» acts directly; «Ще» opens the other keys INLINE and only the wired ones exist.
    [Fact]
    public void TheFoot_BooksDirectly_AndMoreDisclosesOnlyTheWiredKeys()
    {
        var booked = false;
        var cut = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", false))
            .Add(c => c.OnBookClick, EventCallback.Factory.Create(this, () => booked = true))
            .Add(c => c.OnPaymentClick, EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.OnEnrolClick, EventCallback.Factory.Create(this, () => { })));

        Assert.Empty(cut.FindAll(".cc-more"));
        cut.Find(".cc-foot-key--primary").Click();
        Assert.True(booked);

        cut.FindAll(".cc-foot-key").First(b => !b.ClassList.Contains("cc-foot-key--primary")).Click();
        var keys = cut.FindAll(".cc-more-key").Select(k => k.TextContent.Trim()).ToList();
        Assert.Equal(2, keys.Count);
        Assert.Contains("Record", keys);
        Assert.Contains("Enrol", keys);
        Assert.DoesNotContain("Checkout", keys);
    }

    [Fact]
    public void TheFoot_IsAbsent_WhenNothingIsWired()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", false)));

        Assert.Empty(cut.FindAll(".cc-foot"));
    }

    // #6433 — «Чек» is wired by the host only with an online rail: an unwired callback IS the «no rail» state.
    [Fact]
    public void TheCheckoutKey_InvokesItsCallback_AndIsAbsentWhenNotWired()
    {
        var checkedOut = false;
        var wired = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", false))
            .Add(c => c.OnCheckoutClick, EventCallback.Factory.Create(this, () => checkedOut = true)));
        wired.Find(".cc-foot-key").Click();
        wired.Find(".cc-more-key").Click();
        Assert.True(checkedOut);

        var bare = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", false))
            .Add(c => c.OnBookClick, EventCallback.Factory.Create(this, () => { })));
        Assert.DoesNotContain(bare.FindAll(".cc-foot-key"), k => !k.ClassList.Contains("cc-foot-key--primary"));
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

    // A person with no account (StudentCardNoAccount): the number the space typed itself is the space's own to call.
    [Fact]
    public void APersonWithNoAccount_IsCalledOnTheNumberTheSpaceHolds()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, phone: "+380501234567")));

        Assert.Equal("tel:+380501234567", cut.Find("a[data-action='call']").GetAttribute("href"));
    }

    [Fact]
    public void NoNumber_NoCallKey()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, phone: null)));

        Assert.Empty(cut.FindAll("a[href^='tel:']"));
    }

    // StudentCard vs StudentCardNoContact: for a person with an account the key follows the disclosure, not the number the space holds.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, false)]
    public void APersonWithAnAccount_IsCalledOnlyWhenThePhoneIsDisclosed(bool? disclosed, bool shown)
    {
        var facts = new ClientCardFacts(null, null, null, disclosed);
        var cut = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", isErased: false, phone: "+380501234567", isLinked: true))
            .Add(c => c.Facts, facts));

        Assert.Equal(shown, cut.FindAll("a[href^='tel:']").Count == 1);
    }

    [Fact]
    public void TheCallKey_StandsBesideTheMessageKey_NotInsteadOfIt()
    {
        var cut = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", isErased: false, phone: "+380501234567"))
            .Add(c => c.OnMessageClick, EventCallback.Factory.Create(this, () => { })));

        var actions = cut.Find(".cc-actions");
        Assert.Single(actions.QuerySelectorAll("button.cc-pill--primary"));
        Assert.Single(actions.QuerySelectorAll("a[data-action='call']"));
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

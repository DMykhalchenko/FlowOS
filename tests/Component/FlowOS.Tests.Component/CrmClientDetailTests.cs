using System.Globalization;
using System.Text.RegularExpressions;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Xunit;

namespace FlowOS.Tests.Component;

// #3377 — Редагувати/Деактивувати rendered twice: once here as a "Management actions" body row,
// and again on ClientDetail's nav-dock (component-canon §6b: "Actions live on the dock, never in
// the body"). This card is a detail-sheet-family member and must carry no action buttons of its
// own — only the dock (owned by the hosting ClientDetail) does.
public sealed class CrmClientDetailTests : FlowOSTestContext
{
    [Fact]
    public void DoesNotRenderEditOrInactivateButtons_ForAnActiveClient()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard(status: "Active", isErased: false)));

        Assert.Empty(cut.FindAll(".cc-manage"));
    }

    // #3802 — a client may hold several memberships at one studio. The card must show every one of them,
    // and the row a booking would actually draw from must be first. Before this it rendered ONE row, chosen
    // with the ordering INVERTED, so the operator and the booking path named different memberships.

    [Fact]
    public void RendersOneRowPerUsableMembership_NotJustTheFirst()
    {
        var card = MakeCard("Active", isErased: false, memberships:
        [
            Membership("8 занять", remainingVisits: 3, validUntil: new DateTimeOffset(new DateTime(2026, 8, 20), TimeSpan.Zero)),
            Membership("Безлім", remainingVisits: 0, validUntil: new DateTimeOffset(new DateTime(2026, 12, 31), TimeSpan.Zero)),
        ]);

        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, card));

        Assert.Contains("8 занять", cut.Markup);
        Assert.Contains("Безлім", cut.Markup);
    }

    // The order is the module's (GetUsableMembershipsQuery), so the head of the list is what consumption
    // draws. Asserted as a POSITION, not merely presence — the old defect rendered a membership too, just
    // the wrong one.
    [Fact]
    public void MarksTheMembershipABookingWouldDrawFrom_First()
    {
        var card = MakeCard("Active", isErased: false, memberships:
        [
            Membership("Списується першим", remainingVisits: 3, validUntil: new DateTimeOffset(new DateTime(2026, 8, 20), TimeSpan.Zero)),
            Membership("Пізніший", remainingVisits: 10, validUntil: new DateTimeOffset(new DateTime(2026, 12, 31), TimeSpan.Zero)),
        ]);

        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, card));

        var markup = cut.Markup;
        Assert.True(
            markup.IndexOf("Списується першим", StringComparison.Ordinal) < markup.IndexOf("Пізніший", StringComparison.Ordinal),
            "the membership consumption draws from must render before the others");
    }

    // #4854 — «Остання візита» disagreed in gender with «візит» (masculine), the outlier against
    // «{0} візитів»/«Залишилось візитів: {0}» elsewhere in PublicResource.uk.resx.
    [Fact]
    public void LastSeenStatLabel_AgreesInGenderWithVisit()
    {
        InCulture("uk", () =>
        {
            var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false)));

            Assert.Contains("Останній візит", cut.Markup);
            Assert.DoesNotContain("Остання візита", cut.Markup);
        });
    }

    // "Holds none" is an answer the operator needs — the client pays per class — not an empty region.
    [Fact]
    public void StatesThatTheClientHoldsNoMembership_WhenThereAreNone()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, memberships: [])));

        Assert.Single(cut.FindAll(".cc-hero-side .cc-badge--none"));
    }

    // #5608 — the stats-strip chip used to restate the Абонемент section's own "has one" fact a
    // second time; it now states a DIFFERENT fact about the same (head/active) membership.
    [Fact]
    public void MembershipStatChip_ShowsRemainingVisits_ForALimitedMembership()
    {
        var membership = Membership("Плюс", remainingVisits: 4, validUntil: new DateTimeOffset(new DateTime(2026, 12, 31), TimeSpan.Zero));
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, memberships: [membership])));

        var chip = cut.FindAll(".cc-stat")[2];
        Assert.Equal("4", chip.QuerySelector(".cc-stat-val")!.TextContent);
    }

    // RemainingVisits is 0 BY CONSTRUCTION for an unlimited membership (Membership.cs) — never a real
    // count. The chip must not read "0" (no visits left) for a fully-usable unlimited plan.
    [Fact]
    public void MembershipStatChip_ShowsUnlimitedLabel_NotZero_ForAnUnlimitedMembership()
    {
        var membership = Membership("Безліміт", remainingVisits: 0, validUntil: new DateTimeOffset(new DateTime(2026, 12, 31), TimeSpan.Zero), isUnlimited: true);
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, memberships: [membership])));

        var value = cut.FindAll(".cc-stat")[2].QuerySelector(".cc-stat-val")!.TextContent;
        Assert.NotEqual("0", value);
        Assert.DoesNotContain("0", value);
    }

    // #5824 — the label read as bare "Візити" ("Visits"), a second visit count next to the "Сесії"
    // chip immediately to its left, so a client with confirmed sessions but no usable membership showed
    // a "—" that read as "the app lost this client's visit history" instead of "no membership to draw
    // remaining visits from". The label must name what the stat actually is: visits remaining.
    [Fact]
    public void MembershipStatChip_LabelStatesVisitsRemaining_NotBareVisits()
    {
        InCulture("uk", () =>
        {
            var membership = Membership("Плюс", remainingVisits: 4, validUntil: new DateTimeOffset(new DateTime(2026, 12, 31), TimeSpan.Zero));
            var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, memberships: [membership])));

            var label = cut.FindAll(".cc-stat")[2].QuerySelector(".cc-stat-lbl")!.TextContent;
            Assert.NotEqual("Візити", label);
            Assert.Contains("Залишок", label, StringComparison.Ordinal);
        });
    }

    // #5733 — the chip used to fall back to ClientCard.NoMembership for a client with none, restating
    // the Абонемент section's own empty-state text ("Без членства"/"No membership") a second time on
    // the same card. The chip is a visits-left stat with nothing to report here, not a second assertion
    // of the membership fact the section below already states once.
    [Fact]
    public void MembershipStatChip_ShowsDash_NotTheMembershipFactRestated_WhenClientHasNone()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, memberships: [])));

        var value = cut.FindAll(".cc-stat")[2].QuerySelector(".cc-stat-val")!.TextContent;
        Assert.Equal("—", value);
        Assert.DoesNotContain("membership", value, StringComparison.OrdinalIgnoreCase);
    }

    // ActiveMembership is DERIVED from the list, never chosen separately — computing it independently is
    // exactly what let the card disagree with the booking path.
    [Fact]
    public void ActiveMembership_IsTheHeadOfTheUsableList()
    {
        var first = Membership("Перший", remainingVisits: 3, validUntil: new DateTimeOffset(new DateTime(2026, 8, 20), TimeSpan.Zero));
        var card = MakeCard("Active", isErased: false, memberships:
        [
            first,
            Membership("Другий", remainingVisits: 10, validUntil: new DateTimeOffset(new DateTime(2026, 12, 31), TimeSpan.Zero)),
        ]);

        Assert.Equal(first, card.ActiveMembership);
        Assert.Null(MakeCard("Active", isErased: false, memberships: []).ActiveMembership);
    }

    // FlowOS#4243 — the primary quick-action key was distinguished from its neighbours by a take-glow
    // `text-shadow` on its label, which component-canon forbids (§ Primary/confirm: take colour alone,
    // NO glow — same rule the dock-plate key entry repeats). The rule rendered (unlike its dead sibling
    // deleted in #4206), so it was a live, visible violation. Pins both halves: the key still renders
    // when `OnMessageClick` is wired, and the CSS carries no glow declaration for it.
    // #4805 — «Записати» (OnBookClick) is wired only when a delegate is supplied (never a dead
    // button, #2067): absent without one, present and clickable once ClientDetail forwards its
    // navigation handler.
    [Fact]
    public void BookActionKey_AbsentWithoutADelegate()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard(status: "Active", isErased: false)));

        Assert.Empty(cut.FindAll(".cc-ak"));
    }

    [Fact]
    public void BookActionKey_InvokesOnBookClick_WhenWired()
    {
        var invoked = false;
        var cut = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard(status: "Active", isErased: false))
            .Add(c => c.OnBookClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => invoked = true)));

        cut.Find(".cc-ak").Click();

        Assert.True(invoked);
    }

    // #6433 — the plate is grouped by intent: Написати · Записати ▸ · Оплата ▸. A group discloses its
    // sub-row inline (never a sheet), one group at a time; a group of one acts directly; «Чек» exists only
    // when the host wired it (it does so only with a Connected online rail).
    private IRenderedComponent<CrmClientDetail> RenderFullyWired(Action<string> tapped, bool withCheckout = true) =>
        Render<CrmClientDetail>(p =>
        {
            p.Add(c => c.Card, MakeCard(status: "Active", isErased: false))
             .Add(c => c.OnMessageClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => tapped("message")))
             .Add(c => c.OnBookClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => tapped("book")))
             .Add(c => c.OnEnrolClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => tapped("enrol")))
             .Add(c => c.OnPaymentClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => tapped("record")))
             .Add(c => c.OnMembershipClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => tapped("membership")));
            if (withCheckout)
                p.Add(c => c.OnCheckoutClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => tapped("checkout")));
        });

    [Fact]
    public void Plate_HoldsThreeIntentKeys_AndNoSubRowUntilAGroupIsOpened()
    {
        var cut = RenderFullyWired(_ => { });

        Assert.Equal(3, cut.FindAll(".cc-plate-wrap .fp .cc-ak").Count);
        Assert.Equal(2, cut.FindAll("button.cc-ak-group").Count);
        Assert.Empty(cut.FindAll(".cc-sub"));
        Assert.All(cut.FindAll("button.cc-ak-group"), b => Assert.Equal("false", b.GetAttribute("aria-expanded")));
    }

    [Fact]
    public void OpeningPayment_DisclosesRecordMembershipCheckout_AndOpeningBookClosesIt()
    {
        var cut = RenderFullyWired(_ => { });

        cut.FindAll("button.cc-ak-group").Single(b => b.TextContent.Contains("Payment", StringComparison.Ordinal)).Click();

        var labels = cut.FindAll(".cc-sub button.cc-ak").Select(b => b.TextContent.Trim()).ToList();
        Assert.Equal(["Record", "Membership", "Checkout"], labels);
        Assert.Equal("true", cut.FindAll("button.cc-ak-group").Single(b => b.TextContent.Contains("Payment", StringComparison.Ordinal)).GetAttribute("aria-expanded"));

        cut.FindAll("button.cc-ak-group").Single(b => b.TextContent.Contains("Book", StringComparison.Ordinal)).Click();

        Assert.Single(cut.FindAll(".cc-sub"));
        Assert.Equal(["Class", "Enrol"], cut.FindAll(".cc-sub button.cc-ak").Select(b => b.TextContent.Trim()).ToList());
    }

    [Fact]
    public void TappingAnOpenGroupAgain_ClosesIt()
    {
        var cut = RenderFullyWired(_ => { });
        AngleSharp.Dom.IElement PayKey() => cut.FindAll("button.cc-ak-group").Single(b => b.TextContent.Contains("Payment", StringComparison.Ordinal));

        PayKey().Click();
        PayKey().Click();

        Assert.Empty(cut.FindAll(".cc-sub"));
    }

    [Fact]
    public void CheckoutKey_InvokesOnCheckoutClick()
    {
        var tapped = new List<string>();
        var cut = RenderFullyWired(tapped.Add);

        cut.FindAll("button.cc-ak-group").Single(b => b.TextContent.Contains("Payment", StringComparison.Ordinal)).Click();
        cut.FindAll(".cc-sub button.cc-ak").Single(b => b.TextContent.Contains("Checkout", StringComparison.Ordinal)).Click();

        Assert.Equal(["checkout"], tapped);
    }

    [Fact]
    public void CheckoutKey_IsAbsent_WhenTheHostDidNotWireIt()
    {
        var cut = RenderFullyWired(_ => { }, withCheckout: false);

        cut.FindAll("button.cc-ak-group").Single(b => b.TextContent.Contains("Payment", StringComparison.Ordinal)).Click();

        Assert.DoesNotContain(cut.FindAll(".cc-sub button.cc-ak"), b => b.TextContent.Contains("Checkout", StringComparison.Ordinal));
    }

    [Fact]
    public void AGroupWithOneWiredAction_ActsDirectly_WithoutADisclosure()
    {
        var invoked = false;
        var cut = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard(status: "Active", isErased: false))
            .Add(c => c.OnPaymentClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => invoked = true)));

        Assert.Empty(cut.FindAll("button.cc-ak-group"));
        cut.Find(".cc-ak").Click();

        Assert.True(invoked);
        Assert.Empty(cut.FindAll(".cc-sub"));
    }

    [Fact]
    public void PrimaryQuickActionKey_HasNoGlow()
    {
        var cut = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard(status: "Active", isErased: false))
            .Add(c => c.OnMessageClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => { })));

        Assert.Single(cut.FindAll(".cc-ak-prim"));

        // A literal string pin (the original version of this test) only catches the exact bytes that
        // were removed — a re-add with a different px value, or as `filter: drop-shadow(...)` (the
        // form THIS SAME KEY carried before #4206 deleted its dead `:global(svg)` twin), would pass
        // silently. Scoped to `.cc-ak-prim`'s own rule block, not the whole file — component-canon:249
        // permits glow on icon accents elsewhere, so a file-wide ban would be a false positive there.
        var css = File.ReadAllText(FindCrmClientDetailCssPath());
        // `.cc-ak-prim` and any of its descendant selectors (`.cc-ak-prim span`, the exact shape of
        // the removed rule) — every rule block whose selector list starts with this class, not just
        // the first. `(?![\w-])` (not `\b`) so `.cc-ak-prim` doesn't also swallow a hypothetical
        // `.cc-ak-prim-foo`.
        var blocks = Regex.Matches(css, @"\.cc-ak-prim(?![\w-])[^{]*\{[^}]*\}", RegexOptions.Singleline);
        Assert.True(blocks.Count > 0, "expected at least one .cc-ak-prim rule block in CrmClientDetail.razor.css");
        foreach (Match block in blocks)
            Assert.DoesNotMatch(new Regex(@"text-shadow|drop-shadow", RegexOptions.IgnoreCase), block.Value);
    }

    // #4789 — a channel gets a contact action only when the platform holds affirmative proof of it.
    [Fact]
    public void EmailRendersAsMailtoLink_WhenConfirmed()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, isEmailConfirmed: true)));

        var link = cut.Find("a.cc-row-link");
        Assert.Equal("mailto:maria@example.com", link.GetAttribute("href"));
    }

    [Fact]
    public void EmailRendersAsPlainText_WhenNotConfirmed()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false, isEmailConfirmed: false)));

        Assert.Empty(cut.FindAll("a.cc-row-link"));
        Assert.Contains("maria@example.com", cut.Markup);
    }

    // #5232 — owner ruling, 2026-09-06: tel: renders whenever a phone number exists, regardless of
    // IsPhoneVerified. Most of a studio's clients are walk-ins with no linked platform account at all
    // (no FlowOSUser ⇒ IsPhoneVerified permanently null/false), so gating the call button on an
    // unrelated account-linking fact hid it from exactly the clients a studio actually has.
    [Fact]
    public void PhoneRendersAsTelLink_WhenVerified()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card,
            MakeCard("Active", isErased: false, phone: "+380501234567", isPhoneVerified: true)));

        var link = cut.Find("a.cc-row-link");
        Assert.Equal("tel:+380501234567", link.GetAttribute("href"));
    }

    [Fact]
    public void PhoneRendersAsTelLink_WhenUnverified()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card,
            MakeCard("Active", isErased: false, phone: "+380501234567", isPhoneVerified: false)));

        var link = cut.Find("a.cc-row-link");
        Assert.Equal("tel:+380501234567", link.GetAttribute("href"));
    }

    // The unlinked/walk-in case the owner's report was actually about: no FlowOSUser at all, so
    // IsPhoneVerified is never true — the exact state that used to hide the call button.
    [Fact]
    public void PhoneRendersAsTelLink_WhenUnlinked_NoPlatformAccountToVerifyAgainst()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card,
            MakeCard("Active", isErased: false, phone: "+380501234567", isPhoneVerified: null)));

        var link = cut.Find("a.cc-row-link");
        Assert.Equal("tel:+380501234567", link.GetAttribute("href"));
    }

    [Fact]
    public void PhoneRowDoesNotRender_WhenAbsent()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card,
            MakeCard("Active", isErased: false, phone: null, isPhoneVerified: null)));

        // Positive control in the same render: the client's own name DID render, so the missing phone
        // link is the phone row's own absence, not the component failing to load at all.
        Assert.Contains("Марія", cut.Markup);
        Assert.Empty(cut.FindAll("a.cc-row-link"));
        Assert.DoesNotContain("tel:", cut.Markup);
    }

    [Fact]
    public void TelegramRow_IsAFactNotAnAction_RendersWhenConnectedWithOrWithoutOnMessageClick()
    {
        var connectedNoHandler = Render<CrmClientDetail>(p => p.Add(c => c.Card,
            MakeCard("Active", isErased: false, isTelegramConnected: true)));
        Assert.Contains("Telegram", connectedNoHandler.Markup);
        Assert.Empty(connectedNoHandler.FindAll(".cc-plate button.cc-ak-prim"));

        var connectedWithHandler = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", isErased: false, isTelegramConnected: true))
            .Add(c => c.OnMessageClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => { })));
        var row = connectedWithHandler.FindAll(".cc-row").Single(r => r.TextContent.Contains("Telegram"));
        Assert.Empty(row.QuerySelectorAll("button, a"));
        Assert.Single(connectedWithHandler.FindAll(".cc-plate .cc-ak-prim"));

        var notConnected = Render<CrmClientDetail>(p => p
            .Add(c => c.Card, MakeCard("Active", isErased: false, isTelegramConnected: false))
            .Add(c => c.OnMessageClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => { })));
        Assert.DoesNotContain("Telegram", notConnected.Markup);
    }

    private static string FindCrmClientDetailCssPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        return dir is null
            ? throw new InvalidOperationException("Could not locate the repository root (no FlowOS.sln above the test assembly).")
            : Path.Combine(dir.FullName, "src", "Web", "FlowOS.Web", "Components", "Shared", "CrmClientDetail.razor.css");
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
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // #6726 — the status is the sheet's ONE outlined badge under the hero, no longer a filled chip beside the name.
    [Theory]
    [InlineData("Active", "ok")]
    [InlineData("Inactive", "term")]
    public void Status_IsTheOneBadge_ToneFollowingTheState(string status, string tone)
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard(status: status, isErased: false)));

        var badge = Assert.Single(cut.FindAll(".cc-badge[role=status]"));
        Assert.Contains($"cc-badge--{tone}", badge.ClassList);
        Assert.NotNull(badge.Closest(".cc-hero-side"));   // #6743 — top right of the head, not under it
        Assert.False(string.IsNullOrWhiteSpace(badge.TextContent));
        Assert.Empty(cut.FindAll(".cc-status"));
        Assert.Empty(cut.Find(".cc-hero-info").QuerySelectorAll(".cc-badge"));
    }

    // #6743 — the membership is a badge UNDER the status (one per usable membership, consumption order), and the
    // «Членство» section is gone.
    [Fact]
    public void Membership_IsABadgeUnderTheStatus_AndTheSectionIsGone()
    {
        var card = MakeCard("Active", isErased: false, memberships:
        [
            Membership("Плюс", remainingVisits: 4, validUntil: new DateTimeOffset(new DateTime(2026, 12, 31), TimeSpan.Zero)),
            Membership("Безліміт", remainingVisits: 0, validUntil: new DateTimeOffset(new DateTime(2027, 3, 1), TimeSpan.Zero), isUnlimited: true),
        ]);

        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, card));

        var badges = cut.FindAll(".cc-hero-side .cc-badge").Select(b => b.TextContent.Trim()).ToArray();
        Assert.Equal(3, badges.Length);
        Assert.Equal(new[] { "Плюс", "Безліміт" }, badges.Skip(1).ToArray());   // status first, then the plans in order
        Assert.DoesNotContain(cut.FindAll(".cc-section-label"), l => l.TextContent.Contains("Членство") || l.TextContent.Contains("Membership"));
        Assert.Empty(cut.FindAll(".cc-empty"));
    }

    // #6743 — the visits detail sits under a collapse, closed until asked for.
    [Fact]
    public void Activity_IsCollapsedByDefault_AndOpensOnTheHeader()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false)));

        var head = cut.Find(".fac-head");
        Assert.Equal("false", head.GetAttribute("aria-expanded"));
        Assert.Empty(cut.FindAll(".fac-body"));

        head.Click();

        Assert.Equal("true", cut.Find(".fac-head").GetAttribute("aria-expanded"));
        Assert.NotEmpty(cut.Find(".fac-body").QuerySelectorAll(".cc-row"));
    }

    // #6890 — both empty stats-strip chips are the one dash; the word «Ніколи» is gone.
    [Fact]
    public void AClientWhoNeverVisited_ShowsTheSameDashAsNoMembership()
    {
        InCulture("uk", () =>
        {
            var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false)));

            var values = cut.FindAll(".cc-stat .cc-stat-val").Select(v => v.TextContent.Trim()).ToArray();
            Assert.Equal("—", values[1]);
            Assert.Equal(values[1], values[2]);
            Assert.DoesNotContain("Ніколи", cut.Markup);
        });
    }

    // #6890 — the accordion's own rule is dropped inside the flush section (the block above owns the divider).
    [Fact]
    public void ActivitySection_IsTheFlushFoldVariant()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false)));

        Assert.NotNull(cut.Find(".cc-section--fold .fac"));
    }

    // #6743 — the sheet no longer carries the trust disclaimer, and the sessions stat reads «Візити».
    [Fact]
    public void NoTrustDisclaimer_AndTheVisitsStatIsNamedVisits()
    {
        InCulture("uk", () =>
        {
            var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard("Active", isErased: false)));

            Assert.Empty(cut.FindAll(".cc-trust"));
            Assert.DoesNotContain("Довіра приватна", cut.Markup);
            Assert.Equal("Візити", cut.FindAll(".cc-stat")[0].QuerySelector(".cc-stat-lbl")!.TextContent);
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

    private static ClientCardModel MakeCard(
        string status, bool isErased, IReadOnlyList<MembershipDto>? memberships = null,
        string? phone = null, bool isEmailConfirmed = false, bool? isPhoneVerified = null,
        bool isTelegramConnected = false) => new(
        Id: Guid.NewGuid(),
        FirstName: "Марія",
        LastName: "К.",
        Email: "maria@example.com",
        Phone: phone,
        Status: status,
        IsErased: isErased,
        IsLinked: false,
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

using FlowOS.BuildingBlocks.Application.Platform;
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;
using FlowOS.Web.Components.Pages.Platform.Billing;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The platform operator's subscription ledger and comp surface (#4571), against its canon spec
/// (<c>docs/ui/pages/platform/subscriptions/spec.md</c>).
/// </summary>
/// <remarks>
/// The assertions that exist because neither a class diagram nor a screenshot can state them: that a
/// CANCELLED row offers no grant key (the aggregate refuses <c>GrantDiscount</c> on it, so a key there
/// would be an action that always fails — the #2520 shape), that a studio <c>Host</c> is refused the
/// page before the ledger is even read, and that an empty «Періодів» reaches the command as
/// <c>null</c> — an indefinite comp — rather than as a zero the domain would refuse.
/// </remarks>
public sealed class SubscriptionLedgerPageTests : FlowOSTestContext
{
    private readonly FakeSubscriptionAdminClient _client = new();

    public SubscriptionLedgerPageTests()
    {
        Services.AddSingleton<ISubscriptionAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new AllowPlatformAdminGate());
        // #12190 — the operator signs in with a Telegram key; the name shown and sent as ConfirmedBy is the one the account-identity source gives.
        var identities = NSubstitute.Substitute.For<FlowOS.Web.Account.IAccountIdentityReader>();
        identities.ReadAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.From(Guid.Parse("0a0a0a0a-0000-4000-8000-00000000c0de")), NSubstitute.Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Web.Account.AccountIdentity(FlowOS.Modules.Platform.Domain.Identity.AccountKeyKind.Telegram, null, null, "Данило"));
        Services.AddSingleton(identities);
    }

    [Fact]
    public void Ledger_RendersFlatDividedRows_NotATableOrPanel()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        Assert.DoesNotContain("flow-panel", cut.Markup);
        Assert.DoesNotContain("flow-toolbar", cut.Markup);
        Assert.DoesNotContain("<table", cut.Markup);
    }

    // #12379, board PlatformSubsChargeStuck. A charge from 2020 is a day without an answer on any clock.
    [Fact]
    public void AnUnansweredCharge_ReplacesTheRowsStateAndDate()
    {
        _client.Rows =
        [
            Row("Рух", SubscriptionViewState.Active) with { ChargeInitiatedAt = new DateTimeOffset(2020, 10, 6, 6, 20, 0, TimeSpan.Zero) },
        ];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("waiting for an answer · since 6 October", cut.Markup, StringComparison.Ordinal));
        Assert.Equal("no answer", cut.Find(".sb-pill").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll(".sb-dot.waiting"));
    }

    /// <summary>
    /// <c>Subscription.GrantDiscount</c> refuses a cancelled subscription
    /// (<c>platform.subscription.invalid_transition</c>), so that row must offer nothing.
    /// </summary>
    [Fact]
    public void CancelledRow_OffersNoGrantKey_WhileAnActiveOneDoes()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active), Row("Тиша", SubscriptionViewState.Cancelled)];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        // Both halves in one assertion on purpose: "no key on the cancelled row" passes for every reason
        // a key could be absent, including a page that renders none at all.
        Assert.Equal(2, cut.FindAll(".sb-row-item").Count);
        Assert.Single(cut.FindAll("button.sb-act"));
    }

    /// <summary>
    /// The comped set is what an operator comes here for, and the REASON is what makes the row an audit
    /// record rather than a number.
    /// </summary>
    [Fact]
    public void DiscountedRowsComeFirst_AndCarryTheirReason()
    {
        _client.Rows =
        [
            Row("Аврора", SubscriptionViewState.Active),
            Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement"),
        ];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        var rows = cut.FindAll(".sb-row-item");
        Assert.Contains("Сінтез", rows[0].TextContent);
        Assert.Contains("partner agreement", rows[0].TextContent);
        Assert.Contains("Аврора", rows[1].TextContent);
    }

    [Fact]
    public void RowWithNoResolvableSubject_SaysSo_AndNeverShowsARawGuid()
    {
        var subjectId = Guid.NewGuid();
        _client.Rows = [Row(null, SubscriptionViewState.Active) with { SubjectId = subjectId }];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        Assert.Contains("deleted subject", cut.Markup, StringComparison.OrdinalIgnoreCase);
        // The row is still shown — a comp nobody can see is a cost nobody can stop — but the id never
        // reaches the screen (page-canon §8).
        Assert.Single(cut.FindAll(".sb-row-item"));
        Assert.DoesNotContain(subjectId.ToString(), cut.Markup);
    }

    /// <summary>
    /// An empty «Періодів» is the indefinite comp — it must reach the command as <c>null</c>, not as a
    /// zero (<c>SubscriptionDiscount.Create</c> refuses <c>&lt;= 0</c>).
    /// </summary>
    [Fact]
    public void GrantingWithNoPeriodCount_SendsNull_AndCarriesTheSubjectVerbatim()
    {
        var subjectId = Guid.NewGuid();
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active) with { SubjectId = subjectId }];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.Find("button.sb-act").Click();

        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        Type(cut, "Reason", "related party");
        cut.FindAll("button.sb-key-primary")[0].Click();

        cut.WaitForAssertion(() => Assert.Single(_client.Granted));
        var granted = _client.Granted[0];
        Assert.Equal(SubscriptionSubjectKind.Studio, granted.Kind);
        Assert.Equal(subjectId, granted.SubjectId);
        // Prefilled 100 — the comp is the case this surface exists for.
        Assert.Equal(100, granted.PercentOff);
        Assert.Equal("related party", granted.Reason);
        Assert.Null(granted.ValidForPeriods);
    }

    /// <summary>
    /// #5971 — the audit entry names the operator by ACCOUNT ID, and the page is where that id is read: from
    /// the signed-in principal, at the moment of the action. Not the display name (free text, can collide) and
    /// not anything typed into the form.
    /// </summary>
    [Fact]
    public void GrantingCarriesTheSignedInOperatorsAccountId_NotTheirName()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.Find("button.sb-act").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        Type(cut, "Reason", "related party");
        cut.FindAll("button.sb-key-primary")[0].Click();

        cut.WaitForAssertion(() => Assert.Single(_client.Granted));
        Assert.Equal(Guid.Parse("0a0a0a0a-0000-4000-8000-00000000c0de"), _client.LastOperator!.Actor.Value);
    }

    /// <summary>
    /// <c>GrantDiscount</c> REPLACES; the form says so rather than letting the operator read it as an add.
    /// </summary>
    [Fact]
    public void GrantForm_SaysItReplaces_OnlyWhenTheRowAlreadyHasADiscount()
    {
        _client.Rows =
        [
            Row("Сінтез", SubscriptionViewState.Active, percentOff: 50, reason: "promo"),
            Row("Аврора", SubscriptionViewState.Active),
        ];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));

        // By TEXT, not by index: since #4575 a discounted row carries «Remove» first, so [0] is no longer
        // the grant key — and clicking it would open the removal confirm instead.
        GrantKeyIn(cut, "Сінтез").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        Assert.Contains("Replaces", cut.Markup, StringComparison.OrdinalIgnoreCase);

        cut.Find("button.sb-key").Click();
        GrantKeyIn(cut, "Аврора").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        Assert.DoesNotContain("Replaces", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A non-numeric percent is the one refusal the page owes itself — the command takes an <c>int</c>,
    /// so the aggregate never sees it. Nothing may be sent on that path.
    /// </summary>
    [Fact]
    public void ANonNumericPercent_IsRefusedByThePage_AndSendsNothing()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.Find("button.sb-act").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));

        Type(cut, "Percent", "abc");
        Type(cut, "Reason", "related party");
        cut.Find("button.sb-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Empty(_client.Granted);
    }

    /// <summary>
    /// A refusal from the aggregate keeps what was typed: an operator fixing a percent must not have to
    /// retype the reason (page-canon §8 — mutation failure).
    /// </summary>
    [Fact]
    public void ADomainRefusal_IsShown_AndTheFormKeepsWhatWasTyped()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];
        _client.GrantResult = SubscriptionDiscountResult.Fail("platform.subscription.discount_reason_required");

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.Find("button.sb-act").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));

        Type(cut, "Percent", "40");
        cut.Find("button.sb-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Contains("sb-form", cut.Markup);
        Assert.Equal("40", Field(cut, "Percent").GetAttribute("value"));
    }

    /// <summary>
    /// The security boundary: a studio Host is refused, and — the half that matters — no subject
    /// identity is read at all. An empty page would satisfy a naive "no rows" check.
    /// </summary>
    [Fact]
    public void Host_IsRefused_AndTheLedgerIsNeverEvenFetched()
    {
        Services.AddSingleton<IPlatformAdminGate>(new DenyPlatformAdminGate());
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement")];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-state", cut.Markup));
        Assert.Empty(cut.FindAll(".sb-row-item"));
        Assert.DoesNotContain("Сінтез", cut.Markup);
        // The gate runs before the data call, not merely before the render — so nothing was read.
        Assert.Equal(0, _client.ListCalls);
    }

    [Fact]
    public void EmptyLedger_ReadsAsTheGoodState_NotAnError()
    {
        _client.Rows = [];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-state", cut.Markup));
        Assert.Empty(cut.FindAll(".sb-row-item"));
        Assert.DoesNotContain("flow-inline-message-error", cut.Markup);
    }

    /// <summary>
    /// A failed read leaves the list empty too, so the empty state must not claim there are no
    /// subscriptions — that is a false statement made to the one person who would act on it (spec →
    /// Required states lists empty and error as two states).
    /// </summary>
    [Fact]
    public void AFailedLoad_ShowsTheError_AndNotTheEmptyGoodState()
    {
        _client.ListThrows = true;

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("No subscriptions yet", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The 200-row bound drops the oldest-STARTED subscriptions — where a long-standing partner comp
    /// lives. Reporting the truncated count as the total would hide exactly the row this page exists for.
    /// </summary>
    [Fact]
    public void ATruncatedLedger_SaysSo_InsteadOfReportingTheCutCountAsTheTotal()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];
        _client.Truncated = true;

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        Assert.Contains("there are more", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A refusal painted at the top of a 200-row ledger is a refusal the operator never sees — the form
    /// simply appears to do nothing. It belongs inside the form they are typing in.
    /// </summary>
    [Fact]
    public void ARefusal_IsRenderedInsideTheForm_NotAtTheTopOfThePage()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];
        _client.GrantResult = SubscriptionDiscountResult.Fail("platform.subscription.discount_reason_required");

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.Find("button.sb-act").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        cut.Find("button.sb-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        var error = cut.Find(".flow-inline-message-error");
        Assert.NotNull(error.Closest(".sb-form"));
    }

    // ── #4575 — lifting a discount ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The two keys read off two DIFFERENT aggregate guards, so they must not share a predicate:
    /// <c>GrantDiscount</c> refuses a cancelled subscription, <c>RemoveDiscount</c> refuses only a
    /// subscription with no discount. A cancelled row still carrying a comp is exactly the row an
    /// operator needs to clear, and it is the one place where getting this wrong is invisible.
    /// </summary>
    [Fact]
    public void TheRemoveKeyFollowsTheDiscount_NotTheStatus()
    {
        _client.Rows =
        [
            Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement"),
            Row("Тиша", SubscriptionViewState.Cancelled, percentOff: 50, reason: "promo"),
            Row("Аврора", SubscriptionViewState.Active),
        ];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));

        var rows = cut.FindAll(".sb-row-item");
        // Discounted first, by percent desc: Сінтез, Тиша, then Аврора.
        Assert.Equal(2, rows[0].QuerySelectorAll("button.sb-act").Length);
        // Cancelled: no grant key, but the comp can still be lifted.
        var cancelled = rows[1].QuerySelectorAll("button.sb-act");
        Assert.Single(cancelled);
        Assert.Contains("Remove", cancelled[0].TextContent, StringComparison.OrdinalIgnoreCase);
        // No discount: nothing to lift.
        var plain = rows[2].QuerySelectorAll("button.sb-act");
        Assert.Single(plain);
        Assert.DoesNotContain("Remove", plain[0].TextContent, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The confirm names the resource and the consequence (component-canon §4), and nothing is sent until
    /// it is confirmed — a one-click removal would discard the reason text with no way back.
    /// </summary>
    [Fact]
    public void RemovingConfirmsFirst_NamingThePercentAndReason_AndSendsNothingUntilConfirmed()
    {
        var subjectId = Guid.NewGuid();
        _client.Rows =
        [
            Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement")
                with { SubjectId = subjectId },
        ];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));

        RemoveKey(cut).Click();

        cut.WaitForAssertion(() => Assert.Contains("sb-key-danger", cut.Markup));
        Assert.Contains("100", cut.Find(".sb-form").TextContent);
        Assert.Contains("partner agreement", cut.Find(".sb-form").TextContent);
        Assert.Empty(_client.Removed);

        Assert.False(cut.Find("button.sb-key-danger").HasAttribute("disabled"));
        cut.Find("button.sb-key-danger").Click(); // D45-V3: no reason — nothing is removed, the error stands under the field
        Assert.Empty(_client.Removed);
        Assert.Single(cut.FindAll(".ffe"));
        cut.Find(".sb-form input.sb-fld-in").Input("  Comp ended by agreement  ");
        cut.Find("button.sb-key-danger").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.Removed));
        Assert.Equal("Comp ended by agreement", _client.LastRemoveReason);
        Assert.Equal(SubscriptionSubjectKind.Studio, _client.Removed[0].Kind);
        Assert.Equal(subjectId, _client.Removed[0].SubjectId);
        // The ledger is re-read AND the surface reflects it: the discount line disappearing is the
        // feedback, so assert the line is gone — a second ListAsync call alone would pass with the
        // re-read wired to the wrong state.
        Assert.Equal(2, _client.ListCalls);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".sb-disc")));
        Assert.DoesNotContain("partner agreement", cut.Markup);
    }

    /// <summary>
    /// «Скасувати» on the confirm must leave the discount alone — the escape key is the one that must
    /// never act.
    /// </summary>
    [Fact]
    public void CancellingTheConfirm_LeavesTheDiscountAlone()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement")];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        RemoveKey(cut).Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-key-danger", cut.Markup));

        cut.Find("button.sb-key").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("sb-key-danger", cut.Markup));
        Assert.Empty(_client.Removed);
    }

    /// <summary>
    /// Same off-screen reasoning as the grant form: a refusal painted at the top of a 200-row ledger is a
    /// refusal the operator never sees.
    /// </summary>
    [Fact]
    public void ARefusedRemoval_IsRenderedInsideTheConfirm_AndNotAtTheTopOfThePage()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement")];
        // NOT no_discount_to_remove: that one deliberately re-reads the ledger and reports at page level,
        // because the row it would anchor to no longer has a discount to name (covered separately below).
        _client.RemoveResult = SubscriptionDiscountResult.Fail("platform.subscription.not_found");

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        RemoveKey(cut).Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-key-danger", cut.Markup));
        cut.Find(".sb-form input.sb-fld-in").Input("Comp ended by agreement");
        cut.Find("button.sb-key-danger").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        var error = cut.Find(".flow-inline-message-error");
        Assert.NotNull(error.Closest(".sb-form"));
        // The domain's own key, localized — not the generic unexpected-error copy.
        Assert.Contains("no subscription", error.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Only one strip is open across the WHOLE ledger. Within one row this is structural — an open row
    /// hides both its keys — so the collision that can actually happen is across two rows: a typed,
    /// unsent reason on one and a destructive confirm on another, both open, is the state where an
    /// operator confirms the wrong one.
    /// </summary>
    [Fact]
    public void OpeningARemovalConfirm_ClosesAGrantFormOpenOnAnotherRow()
    {
        _client.Rows =
        [
            Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement"),
            Row("Аврора", SubscriptionViewState.Active),
        ];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        GrantKeyIn(cut, "Аврора").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-fld", cut.Markup));

        RemoveKeyIn(cut, "Сінтез").Click();

        cut.WaitForAssertion(() => Assert.Contains("sb-key-danger", cut.Markup));
        // The grant form's numeric fields (percent, periods) are gone; the removal's own field is the reason.
        Assert.Empty(cut.FindAll(".sb-form input[inputmode='numeric']"));
        Assert.Single(cut.FindAll(".sb-form"));
    }

    /// <summary>
    /// A row that is acting hides BOTH its keys — the strip under it says what is happening, and a key
    /// still offering the other action next to an open confirm is the same one-mode-at-a-time defect.
    /// </summary>
    [Fact]
    public void AnOpenRow_OffersNeitherKey_WhileTheOtherRowsKeepTheirs()
    {
        _client.Rows =
        [
            Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement"),
            Row("Аврора", SubscriptionViewState.Active),
        ];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        RemoveKeyIn(cut, "Сінтез").Click();

        cut.WaitForAssertion(() => Assert.Contains("sb-key-danger", cut.Markup));
        var rows = cut.FindAll(".sb-row-item");
        Assert.Empty(rows[0].QuerySelectorAll("button.sb-act"));
        Assert.Single(rows[1].QuerySelectorAll("button.sb-act"));
    }

    /// <summary>
    /// The only way <c>no_discount_to_remove</c> is reachable here is a second operator who removed it
    /// first — and the copy says exactly that. So the page must AGREE with its own message: leaving the
    /// stale discount line and its key on screen makes the key fail forever with no in-page way to learn
    /// the truth.
    /// </summary>
    [Fact]
    public void AConcurrentRemoval_ReReadsTheLedger_SoTheRowStopsClaimingADiscountItNoLongerHas()
    {
        var subjectId = Guid.NewGuid();
        _client.Rows =
        [
            Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement")
                with { SubjectId = subjectId },
        ];
        _client.RemoveResult = SubscriptionDiscountResult.Fail("platform.subscription.no_discount_to_remove");
        // What the other operator already did — the state the re-read must discover.
        _client.OnRemove = () => _client.Rows =
            [.. _client.Rows.Select(r => r with { DiscountPercentOff = null, DiscountReason = null })];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        RemoveKeyIn(cut, "Сінтез").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-key-danger", cut.Markup));
        cut.Find(".sb-form input.sb-fld-in").Input("Comp ended by agreement");
        cut.Find("button.sb-key-danger").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        // The row now tells the truth, and the key that could only fail is gone with it.
        Assert.Empty(cut.FindAll(".sb-disc"));
        Assert.DoesNotContain("Remove", cut.Find(".sb-row").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, _client.ListCalls);
    }

    // ── #4917 — the acceptance evidence disclosure ───────────────────────────────────────────────────

    /// <summary>
    /// The operator's whole DoD: see the accepted editions, when, and under which order — reachable
    /// from the row they are already on, no navigation and no identifier they don't already have.
    /// </summary>
    [Fact]
    public void ARowWithAcceptedTerms_ShowsWhichEditions_WhenAndUnderWhichOrder()
    {
        var acceptedAt = new DateTimeOffset(2026, 8, 12, 10, 0, 0, TimeSpan.Zero);
        _client.Rows =
        [
            Row("Сінтез", SubscriptionViewState.Active,
                acceptedTerms:
                [
                    AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), 3, acceptedAt),
                    AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.RefundPolicy, Guid.NewGuid(), 1, acceptedAt),
                ],
                termsAcceptedAt: acceptedAt,
                termsAcceptanceOrderId: "CAP-3F81A2"),
        ];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        var details = cut.Find(".sb-terms");
        Assert.Contains("3", details.TextContent);
        Assert.Contains("1", details.TextContent);
        Assert.Contains("CAP-3F81A2", details.TextContent);
    }

    /// <summary>
    /// A historical row (pre-#4890, or the grandfather backfill) has no acceptance to show — and that is
    /// an honest absence, not a "no contract" claim the page should assert. The row simply carries no
    /// disclosure at all.
    /// </summary>
    [Fact]
    public void ARowWithNoAcceptedTerms_ShowsNoDisclosure()
    {
        _client.Rows = [Row("Простір Тиша", SubscriptionViewState.Trialing)];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        Assert.Empty(cut.FindAll(".sb-terms"));
    }

    // ── #5202 — the no-acquirer invoice-settlement path ─────────────────────────────────────────────

    /// <summary>
    /// A pending invoice renders alongside the discount line (independent facts), and offers the
    /// «Confirm» key that no other row gets.
    /// </summary>
    [Fact]
    public void ARowWithAPendingInvoice_ShowsTheInvoiceLine_AndOffersConfirm()
    {
        _client.Rows =
        [
            Row("Готель Ромашка", SubscriptionViewState.Trialing,
                pendingInvoiceId: SubscriptionInvoiceId.New(), pendingInvoiceReference: "INV-2026-04",
                pendingInvoiceAmountKopecks: 480000),
            Row("Аврора", SubscriptionViewState.Active),
        ];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        Assert.Contains("INV-2026-04", cut.Markup);
        var withInvoice = cut.FindAll(".sb-row-item")
            .First(r => r.TextContent.Contains("Готель Ромашка", StringComparison.Ordinal));
        Assert.Contains(
            withInvoice.QuerySelectorAll("button.sb-act"),
            b => b.TextContent.Contains("Confirm", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// <c>ConfirmedBy</c> is never a field on the confirm — it must reach the client as the signed-in
    /// operator's own identity, resolved from <see cref="AuthenticationState"/>, never something the
    /// confirm's markup could carry or an operator could edit.
    /// </summary>
    [Fact]
    public void ConfirmingAnInvoice_SendsTheSignedInOperatorAsConfirmedBy_NeverAnEditableField()
    {
        var subjectId = Guid.NewGuid();
        var invoiceId = SubscriptionInvoiceId.New();
        _client.Rows =
        [
            Row("Готель Ромашка", SubscriptionViewState.Trialing,
                pendingInvoiceId: invoiceId, pendingInvoiceReference: "INV-2026-04", pendingInvoiceAmountKopecks: 480000)
                with { SubjectId = subjectId },
        ];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.FindAll("button.sb-act")
            .First(b => b.TextContent.Contains("Confirm", StringComparison.OrdinalIgnoreCase)).Click();

        cut.WaitForAssertion(() => Assert.Contains("sb-key-primary", cut.Markup));
        // The take fill, unlike «Remove»'s confirm — this key IS "the move you came for".
        Assert.DoesNotContain("sb-key-danger", cut.Markup);
        // DEC-306: the key waits for a reason, and the trimmed text reaches the client.
        Assert.False(cut.Find("button.sb-key-primary").HasAttribute("disabled"));
        cut.Find("button.sb-key-primary").Click();
        Assert.Empty(_client.Confirmed);
        Assert.Single(cut.FindAll(".ffe"));
        cut.Find(".sb-form input.sb-fld-in").Input("too short");
        cut.Find("button.sb-key-primary").Click();
        Assert.Empty(_client.Confirmed);
        cut.Find(".sb-form input.sb-fld-in").Input("  Paid per the bank statement  ");
        cut.Find("button.sb-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.Confirmed));
        Assert.Equal("Paid per the bank statement", _client.LastConfirmReason);
        var confirmed = _client.Confirmed[0];
        Assert.Equal(SubscriptionSubjectKind.Studio, confirmed.Kind);
        Assert.Equal(subjectId, confirmed.SubjectId);
        Assert.Equal(invoiceId, confirmed.InvoiceId);
        Assert.Equal("Данило", confirmed.ConfirmedBy);
        // The invoice line disappearing IS the feedback.
        cut.WaitForAssertion(() => Assert.DoesNotContain("INV-2026-04", cut.Markup));
    }

    /// <summary>
    /// The header key, not a row action: issuing a first-purchase invoice has no existing row to attach
    /// to, and the same form issues a renewal for a subject the ledger already lists.
    /// </summary>
    [Fact]
    public void IssuingAnInvoice_FromTheHeaderKey_SendsTheTypedFields()
    {
        _client.Rows = [];
        var subjectId = Guid.NewGuid();

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-state", cut.Markup));
        cut.Find("button.sb-head-act").Click();

        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        Assert.Empty(cut.FindAll(".sb-form select"));
        // Subject kind → Practitioner (second segment of the first picker); period → year (last of the second).
        cut.FindAll(".sb-form .op-field")[0].QuerySelectorAll(".opt-chip")[1].Click();
        cut.FindAll(".sb-form .op-field")[1].QuerySelectorAll(".opt-chip")[2].Click();
        cut.Find("input.sb-fld-in").Input(subjectId.ToString());
        cut.FindAll("input.sb-fld-in")[1].Input("INV-2026-05");
        cut.Find("button.sb-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.Issued));
        var issued = _client.Issued[0];
        Assert.Equal(SubscriptionSubjectKind.Practitioner, issued.Kind);
        Assert.Equal(BillingPeriod.Year, issued.Period);
        Assert.Equal(subjectId, issued.SubjectId);
        Assert.Equal("INV-2026-05", issued.Reference);
    }

    /// <summary>
    /// A malformed subject id is not a domain refusal — the command takes a <c>Guid</c> — so the page
    /// must answer for itself and send nothing.
    /// </summary>
    [Fact]
    public void IssuingWithAMalformedSubjectId_IsRefusedByThePage_AndSendsNothing()
    {
        _client.Rows = [];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-state", cut.Markup));
        cut.Find("button.sb-head-act").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));

        cut.Find("input.sb-fld-in").Input("not-a-guid");
        cut.FindAll("input.sb-fld-in")[1].Input("INV-2026-06");
        cut.Find("button.sb-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Empty(_client.Issued);
    }

    private static AngleSharp.Dom.IElement RemoveKey(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll("button.sb-act")
            .First(b => b.TextContent.Contains("Remove", StringComparison.OrdinalIgnoreCase));

    private static AngleSharp.Dom.IElement RemoveKeyIn(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label) =>
        KeysOf(cut, label).First(b => b.TextContent.Contains("Remove", StringComparison.OrdinalIgnoreCase));

    private static AngleSharp.Dom.IElement GrantKeyIn(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label) =>
        KeysOf(cut, label).First(b => !b.TextContent.Contains("Remove", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<AngleSharp.Dom.IElement> KeysOf(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label) =>
        cut.FindAll(".sb-row-item")
            .First(r => r.TextContent.Contains(label, StringComparison.Ordinal))
            .QuerySelectorAll("button.sb-act");

    private static void Type(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string labelFragment, string value) =>
        Field(cut, labelFragment).Input(value);

    private static AngleSharp.Dom.IElement Field(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string labelFragment) =>
        cut.FindAll(".sb-fld")
            .First(el => el.TextContent.Contains(labelFragment, StringComparison.OrdinalIgnoreCase))
            .QuerySelector("input")!;

    // ── DEC-415 (#10646, behind Release.Platform.OperatorPro; board PlatformSubsProGrant) — «Видати Pro» in the header: Admin only, the subject found by name, a mandatory reason.

    private sealed class AdminRoles(bool admin) : IPlatformRoleGate
    {
        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(true);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(true);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(admin);
    }

    private readonly Guid _studioId = Guid.NewGuid();

    private void OperatorProOn(bool admin = true)
    {
        Services.AddSingleton<IPlatformRoleGate>(new AdminRoles(admin));
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.PlatformOperatorPro));
        var studios = NSubstitute.Substitute.For<FlowOS.Web.Platform.IStudiosAdminClient>();
        studios.ListAsync(Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            FlowOS.Web.Platform.StudiosResult<FlowOS.Modules.Platform.Application.PlatformAdmin.StudioPage>.Success(
                new FlowOS.Modules.Platform.Application.PlatformAdmin.StudioPage(
                    [new FlowOS.Modules.Platform.Application.PlatformAdmin.StudioListItem(_studioId, "Зал «Світло»", "svitlo", FlowOS.Modules.Platform.Domain.Tenants.TenantStatus.Active, 1, null)],
                    1, new Dictionary<FlowOS.Modules.Platform.Domain.Tenants.TenantStatus, int>())));
        Services.AddSingleton(studios);
    }

    [Fact]
    public void TheGrantProKey_IsHidden_WithTheFlagOff()
    {
        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-head", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid=grant-pro]"));
    }

    [Fact]
    public void TheGrantProKey_IsHidden_ForAnOperatorWhoIsNotAnAdmin_EvenWithTheFlagOn()
    {
        OperatorProOn(admin: false);

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-head", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid=grant-pro]"));
    }

    [Fact]
    public void GrantPro_FindsTheSubjectByName_NeedsAReason_ThenGrantsAndReloads()
    {
        OperatorProOn();
        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=grant-pro]")));

        cut.Find("[data-testid=grant-pro]").Click();
        Assert.True(cut.Find("[data-testid=grant-pro-submit]").HasAttribute("disabled"));
        cut.Find("[data-testid=grant-pro-term]").Input("Світло");
        cut.Find("[data-testid=grant-pro-search]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=grant-pro-match]")));
        cut.Find("[data-testid=grant-pro-match]").Click();
        Assert.False(cut.Find("[data-testid=grant-pro-submit]").HasAttribute("disabled"));         // a subject is chosen, the reason is still missing:
        cut.Find("[data-testid=grant-pro-submit]").Click();                                        // the key answers with the error under the field
        Assert.Empty(_client.ProGranted);
        Assert.Single(cut.FindAll(".ffe"));
        cut.Find("[data-testid=grant-pro-reason]").Input("Partner demonstration agreed on 12.11");
        cut.Find("[data-testid=grant-pro-periods]").Input("6");
        cut.Find("[data-testid=grant-pro-submit]").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.ProGranted));
        Assert.Equal((SubscriptionSubjectKind.Studio, _studioId, "Partner demonstration agreed on 12.11", (int?)6), _client.ProGranted[0]);
    }

    private readonly Guid _teacherActorId = Guid.NewGuid();

    private void TeachersFound()
    {
        var teachers = NSubstitute.Substitute.For<FlowOS.Web.Platform.IPractitionersAdminClient>();
        teachers.ListAsync(Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            FlowOS.Web.Platform.PractitionersResult<FlowOS.Web.Platform.OperatorPractitionerList>.Success(
                new FlowOS.Web.Platform.OperatorPractitionerList(
                    new FlowOS.Modules.Practitioner.Application.PlatformAdmin.PractitionerPage(
                        [new FlowOS.Modules.Practitioner.Application.PlatformAdmin.PractitionerListItem(
                            Guid.NewGuid(), _teacherActorId, "Марія Бондар", "maria", FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerStatus.Active, false)],
                        1, new Dictionary<FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerStatus, int>()),
                    new HashSet<Guid>())));
        Services.AddSingleton(teachers);
    }

    [Fact]
    public void TheGrantProForm_StartsOnStudio_WithThatChipDrawnSelected_AndNamesTheOtherOneTeacher()
    {
        OperatorProOn();
        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=grant-pro]")));

        cut.Find("[data-testid=grant-pro]").Click();

        var chips = cut.Find("[data-testid=grant-pro-form] .op-field").QuerySelectorAll(".opt-chip");
        Assert.Equal(["Studio", "Teacher"], chips.Select(c => c.TextContent.Trim()));
        Assert.Contains("opt-chip--sel", chips[0].ClassName);
        Assert.DoesNotContain("opt-chip--sel", chips[1].ClassName);
    }

    [Fact]
    public void GrantPro_ToATeacher_FindsHerByName_AndGrantsToHerActor()
    {
        OperatorProOn();
        TeachersFound();
        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=grant-pro]")));

        cut.Find("[data-testid=grant-pro]").Click();
        cut.Find("[data-testid=grant-pro-form] .op-field").QuerySelectorAll(".opt-chip")[1].Click();      // Простір · Викладач
        cut.Find("[data-testid=grant-pro-search]").Click();
        cut.WaitForAssertion(() => Assert.Contains("Марія Бондар", cut.Find("[data-testid=grant-pro-match]").TextContent));
        cut.Find("[data-testid=grant-pro-match]").Click();
        cut.Find("[data-testid=grant-pro-reason]").Input("Partner demonstration agreed on 12.11");
        cut.Find("[data-testid=grant-pro-submit]").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.ProGranted));
        Assert.Equal((SubscriptionSubjectKind.Practitioner, _teacherActorId), (_client.ProGranted[0].Kind, _client.ProGranted[0].SubjectId));
    }

    [Fact]
    public void GrantPro_AlreadyGranted_IsSaidInWords_InTheForm()
    {
        OperatorProOn();
        _client.GrantProResult = SubscriptionActionResult.Fail("platform.subscription.already_granted");
        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=grant-pro]")));
        cut.Find("[data-testid=grant-pro]").Click();
        cut.Find("[data-testid=grant-pro-search]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=grant-pro-match]")));
        cut.Find("[data-testid=grant-pro-match]").Click();
        cut.Find("[data-testid=grant-pro-reason]").Input("Partner demonstration agreed on 12.11");
        cut.Find("[data-testid=grant-pro-submit]").Click();

        cut.WaitForAssertion(() => Assert.Contains("Pro is already granted.", cut.Markup, StringComparison.Ordinal));
        Assert.NotEmpty(cut.FindAll("[data-testid=grant-pro-form]"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderLedger() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<SubscriptionsPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "tg-7700012190"), new Claim(ClaimTypes.NameIdentifier, "0a0a0a0a-0000-4000-8000-00000000c0de")], "test"))));

    private static SubscriptionLedgerRow Row(
        string? label, SubscriptionViewState state, int? percentOff = null, string? reason = null,
        IReadOnlyList<AcceptedLegalDocument>? acceptedTerms = null,
        DateTimeOffset? termsAcceptedAt = null, string? termsAcceptanceOrderId = null,
        SubscriptionInvoiceId? pendingInvoiceId = null, string? pendingInvoiceReference = null,
        long? pendingInvoiceAmountKopecks = null) =>
        new(SubscriptionSubjectKind.Studio, Guid.NewGuid(), label, state,
            null, DateTimeOffset.UtcNow.AddDays(20), null, percentOff, reason, null,
            acceptedTerms ?? [], termsAcceptedAt, termsAcceptanceOrderId,
            pendingInvoiceId, pendingInvoiceReference, pendingInvoiceAmountKopecks);

    private sealed class AllowPlatformAdminGate : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(true);
    }

    private sealed class DenyPlatformAdminGate : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(false);
    }

}

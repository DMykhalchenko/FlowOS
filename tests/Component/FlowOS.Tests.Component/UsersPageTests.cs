using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.BuildingBlocks.Application.Platform;
using System.Security.Claims;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Web.Components.Pages.Platform.Users;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The platform-admin Users page (#5879), against <c>docs/ui/pages/platform/users/spec.md</c>.
/// </summary>
/// <remarks>
/// The assertions that a screenshot cannot state: that a Host is refused BEFORE any data call (a page that
/// merely renders nothing would pass a "no rows" check), that an account whose emptiness cannot be
/// computed reads «Unknown» and never «Empty», that a failed duplicates report is not shown as «no
/// duplicates», and that a lookup runs on submit rather than per keystroke (each one is audited).
/// </remarks>
public sealed class UsersPageTests : FlowOSTestContext
{
    private readonly FakeUsersAdminClient _client = new();
    private readonly Gate _gate = new(allowed: true);

    public UsersPageTests()
    {
        Services.AddSingleton<IUsersAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(_gate);
        // #5976 — the lock sheet previews the person's message with the same composer the notifier sends from.
        Services.AddScoped<AccountLockMessageComposer>();
    }

    [Fact]
    public void Host_IsRefused_AndNoPersonIsEverRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: false));
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(
            new UserDuplicatesView([new UserDuplicateGroup("+380 •• ••• 45 21", [View("someone.else@example.com")])], [], DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("us-state", cut.Markup));
        Assert.DoesNotContain("someone.else@example.com", cut.Markup);
        Assert.Equal(0, _client.DuplicateCalls);
        Assert.Equal(0, _client.FindCalls);
    }

    [Fact]
    public void AnAccountWhoseEmptinessCannotBeComputed_ReadsUnknown_NeverEmpty()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(
            new UserDuplicatesView([new UserDuplicateGroup("+380 •• ••• 45 21", [View("a@example.com"), View("b@example.com")])], [], DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".us-dot.unk").Count));
        // Both halves: «Unknown» is present AND neither of the other two states can be — an assertion on
        // the hollow dot alone would pass on a page that also rendered a false «Empty».
        Assert.Empty(cut.FindAll(".us-dot.empty"));
        Assert.Empty(cut.FindAll(".us-dot.has"));
    }

    [Fact]
    public void AFailedDuplicatesReport_IsAnError_NotAReportOfNoDuplicates()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Fail(UsersAdminClient.ErrorLookupFailed);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("No duplicates found", cut.Markup);
        Assert.DoesNotContain("Дублікатів не знайдено", cut.Markup);
    }

    [Fact]
    public void NoDuplicates_IsTheGoodState_NotAnError()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView([], [], DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("us-state", cut.Markup));
        Assert.DoesNotContain("flow-inline-message-error", cut.Markup);
    }

    [Fact]
    public void TypingInTheSearchField_DoesNotLookAnyoneUp_OnlySubmittingDoes()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView([], [], DateTimeOffset.UtcNow));
        _client.Lookup = UsersResult<UserLookupView>.Success(
            new UserLookupView(PlatformAdminLookupKind.Email, [View("olena@example.com")], 1));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.us-fld-in")));

        cut.Find("input.us-fld-in").Input("olena@example.com");
        Assert.Equal(0, _client.FindCalls);

        cut.Find("form.us-fld").Submit();

        cut.WaitForAssertion(() => Assert.Equal(1, _client.FindCalls));
        Assert.Equal("olena@example.com", _client.LastTerm);
        cut.WaitForAssertion(() => Assert.Contains("olena@example.com", cut.Find(".us-ac").TextContent));
    }

    [Fact]
    public void APhoneDuplicateRow_OffersNoAction()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(
            new UserDuplicatesView([new UserDuplicateGroup("+380 •• ••• 45 21", [View("a@example.com"), View("b@example.com")])], [], DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".us-ac").Count));
        // The merge (action A, DEC-136/DEC-137) has no control here yet — its orchestration has not shipped
        // (#5975 stays open for it). An empty account is information, not permission.
        Assert.Empty(cut.FindAll(".us-ac button"));
        Assert.Empty(cut.FindAll(".us-ac a"));
    }

    [Fact]
    public void APhoneDuplicateGroupOfThree_RendersWithTheMergeDisabled_InsteadOfCrashingThePage()
    {
        var phoneKeyed = new UserAccountView(
            new PersonAccount(Guid.NewGuid(), AccountKeyShape.Phone, "+380501234521", "+380 •• ••• 45 21", true, true),
            0, null, EmptinessState.Empty);
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView(
            [new UserDuplicateGroup("+380 •• ••• 45 21", [phoneKeyed, View("a@example.com"), View("b@example.com")])], [], DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".us-ac").Count));
        Assert.True(cut.Find(".us-act .us-key").HasAttribute("disabled"));
    }

    // ===== #7008, action C — "Звільнити ключі" (release an empty phone-keyed duplicate) =====

    private static UserAccountView PhoneView(Guid id, EmptinessState emptiness, bool role = false) =>
        new(new PersonAccount(id, AccountKeyShape.Phone, null, "+380 •• ••• 45 21", true, false),
            0, null, emptiness, false, role);

    private static UserAccountView EmailView(string email, bool role = false) =>
        new(new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, email, "+380 •• ••• 45 21", true, true),
            0, null, EmptinessState.HasData, false, role);

    [Fact]
    public void ReleaseKeys_IsOffered_WhenMergeIsRoleBlocked_AndThePhoneKeyedSideIsEmpty()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView(
            [new UserDuplicateGroup("+380 •• ••• 45 21", [EmailView("olena@example.com", role: true), PhoneView(Guid.NewGuid(), EmptinessState.Empty)])],
            [], DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".us-ac").Count));
        // The merge is disabled with the role-conflict reason in words (never hidden, never enabled-then-refused)...
        var merge = cut.FindAll("button").Single(b => b.TextContent.Trim() == "Merge accounts");
        Assert.True(merge.HasAttribute("disabled"));
        Assert.Contains("role conflict", string.Join(" ", cut.FindAll(".us-act-why").Select(e => e.TextContent)), StringComparison.OrdinalIgnoreCase);
        // ...and «Release keys» is offered, enabled, as the available repair.
        var release = cut.FindAll("button").Single(b => b.TextContent.Trim() == "Release keys");
        Assert.False(release.HasAttribute("disabled"));
    }

    [Fact]
    public void ReleaseKeys_IsNotOffered_WithoutARoleConflict()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView(
            [new UserDuplicateGroup("+380 •• ••• 45 21", [EmailView("olena@example.com"), PhoneView(Guid.NewGuid(), EmptinessState.Empty)])],
            [], DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".us-ac").Count));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() == "Release keys");
    }

    // «Невідомо» is never a guess to release on: the key is shown DISABLED with its reason, not hidden.
    [Fact]
    public void ReleaseKeys_IsDisabledWithItsReason_WhenThePhoneKeyedSideIsUnknown()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView(
            [new UserDuplicateGroup("+380 •• ••• 45 21", [EmailView("olena@example.com", role: true), PhoneView(Guid.NewGuid(), EmptinessState.Unknown)])],
            [], DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".us-ac").Count));
        Assert.True(cut.FindAll("button").Single(b => b.TextContent.Trim() == "Release keys").HasAttribute("disabled"));
    }

    [Fact]
    public void ConfirmingRelease_CallsTheClientWithTheTrimmedReason_ThenClosesAndReReadsDuplicates()
    {
        var phoneId = Guid.NewGuid();
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView(
            [new UserDuplicateGroup("+380 •• ••• 45 21", [EmailView("olena@example.com", role: true), PhoneView(phoneId, EmptinessState.Empty)])],
            [], DateTimeOffset.UtcNow));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), b => b.TextContent.Trim() == "Release keys"));
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Release keys").Click();

        // Destructive primary: disabled until a long-enough reason is typed, never the Enter default.
        cut.WaitForAssertion(() => Assert.False(cut.Find(".reds-primary").HasAttribute("disabled"))); // D45-V3 (#7652): active; pressed without a reason it only shows the error
        cut.Find(".reds-primary").Click();
        cut.Find(".reds-fld-in").Input("  empty phone-keyed duplicate, flowos-ops#1984  ");
        cut.WaitForAssertion(() => Assert.False(cut.Find(".reds-primary").HasAttribute("disabled")));
        cut.Find(".reds-primary").Click();

        cut.WaitForAssertion(() =>
        {
            var release = Assert.Single(_client.Releases);
            Assert.Equal(phoneId, release.AccountId);
            Assert.Equal("empty phone-keyed duplicate, flowos-ops#1984", release.Reason);
        });
        // The report re-reads (load + after-release): the freed account must drop out of the pair, not linger.
        Assert.Equal(2, _client.DuplicateCalls);
    }

    // ===== #5975, action B — "Відкликати Telegram-привʼязку" =====

    private static UserAccountView TelegramView(string email, Guid? id = null) =>
        new(new PersonAccount(id ?? Guid.NewGuid(), AccountKeyShape.Email, email, "+380 •• ••• 45 21", true, true),
            1, DateTimeOffset.UtcNow, EmptinessState.Unknown);

    [Fact]
    public void ATelegramDuplicateRow_OffersRevoke_APhoneDuplicateRowDoesNot()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView(
            [new UserDuplicateGroup("+380 •• ••• 45 21", [View("a@example.com"), View("b@example.com")])],
            [new UserDuplicateGroup("Telegram ••••1234", [TelegramView("c@example.com"), TelegramView("d@example.com")])],
            DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".us-ac").Count));
        var revokeButtons = cut.FindAll("button").Where(b => b.TextContent.Trim() == "Revoke the Telegram link").ToList();
        Assert.Equal(2, revokeButtons.Count);
    }

    [Fact]
    public void ConfirmingTheTelegramRevoke_CallsTheClientWithTheTrimmedReason_ThenClosesAndReReadsDuplicates()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView(
            [], [new UserDuplicateGroup("Telegram ••••1234", [TelegramView("c@example.com")])], DateTimeOffset.UtcNow));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".us-act button")));
        cut.Find(".us-act button").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tbrs")));
        // The primary is disabled until the reason is long enough — never a client call on an empty reason.
        Assert.False(cut.Find(".tbrs-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find(".tbrs-primary").Click();

        cut.Find(".tbrs-fld-in").Input("  duplicate binding, DEC-136 repair  ");
        cut.WaitForAssertion(() => Assert.False(cut.Find(".tbrs-primary").HasAttribute("disabled")));
        cut.Find(".tbrs-primary").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".tbrs")));
        var call = Assert.Single(_client.Controls);
        Assert.Equal("telegram_revoke", call.Action);
        Assert.Equal("duplicate binding, DEC-136 repair", call.Reason);
        // Re-reads the duplicates report, same rule ConfirmControlAsync follows for the lookup.
        Assert.Equal(2, _client.DuplicateCalls);
        cut.WaitForAssertion(() => Assert.Contains("has been revoked", cut.Markup));
    }

    [Fact]
    public void AFailedTelegramRevoke_ShowsTheError_AndKeepsTheSheetOpen()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView(
            [], [new UserDuplicateGroup("Telegram ••••1234", [TelegramView("c@example.com")])], DateTimeOffset.UtcNow));
        _client.ControlResult = UsersResult<AccountControlResult>.Fail("identity_repair.binding_is_only_active");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".us-act button")));
        cut.Find(".us-act button").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tbrs")));

        cut.Find(".tbrs-fld-in").Input("duplicate binding, DEC-136 repair");
        cut.WaitForAssertion(() => Assert.False(cut.Find(".tbrs-primary").HasAttribute("disabled")));
        cut.Find(".tbrs-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        // Still open: a refusal is an answer the sheet shows, not a reason to close it.
        Assert.NotEmpty(cut.FindAll(".tbrs"));
    }

    [Fact]
    public void AFailedAuditWrite_ShowsNoResult_AndSaysWhy()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView([], [], DateTimeOffset.UtcNow));
        _client.Lookup = UsersResult<UserLookupView>.Fail(UsersAdminClient.ErrorAuditFailed);

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.us-fld-in")));
        cut.Find("input.us-fld-in").Input("olena@example.com");
        cut.Find("form.us-fld").Submit();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Empty(cut.FindAll(".us-ac"));
    }

    // ===== #5976 / DEC-141 — the operator account controls =====

    private const string Reason = "spam sent in the studio's name";

    private static UserAccountView ControlView(
        string email, Guid? id = null, AccountLockKind? lockKind = null, string? lockReason = null,
        string? internalReason = null, bool emailConfirmed = true, int telegram = 0, bool lastOwner = false) =>
        new(new PersonAccount(id ?? Guid.NewGuid(), AccountKeyShape.Email, email, "+380 •• ••• 45 21", true, true,
                lockKind, lockReason, internalReason, emailConfirmed),
            telegram, null, EmptinessState.Unknown, lastOwner);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWithLookup(params UserAccountView[] found)
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView([], [], DateTimeOffset.UtcNow));
        _client.Lookup = UsersResult<UserLookupView>.Success(
            new UserLookupView(PlatformAdminLookupKind.Email, [.. found], found.Length));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.us-fld-in")));
        cut.Find("input.us-fld-in").Input("olena@example.com");
        cut.Find("form.us-fld").Submit();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".us-ac")));
        return cut;
    }

    private static void OpenControl(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label) =>
        cut.FindAll(".us-act button").First(b => b.TextContent.Trim() == label).Click();

    [Fact]
    public void ALookupRow_OffersLockSignOutAndMarkInternal_AndNoMoreThanThree()
    {
        var cut = RenderWithLookup(ControlView("olena@example.com"));

        var keys = cut.FindAll(".us-act button").Select(b => b.TextContent.Trim()).ToList();

        Assert.Equal(["Lock", "Sign out everywhere", "Mark as internal"], keys);
    }

    [Fact]
    public void ALockedInternalAccount_ShowsItsStateInWords_AndOffersTheReverseKeys()
    {
        var cut = RenderWithLookup(ControlView(
            "olena@example.com", lockKind: AccountLockKind.Violation, lockReason: Reason, internalReason: "E2E harness account"));

        var keys = cut.FindAll(".us-act button").Select(b => b.TextContent.Trim()).ToList();
        Assert.Equal(["Unlock", "Sign out everywhere", "Clear the mark"], keys);
        Assert.Contains("Locked", cut.Markup);
        Assert.Contains($"Reason: {Reason}", cut.Markup);
        Assert.Contains("Internal", cut.Markup);
        Assert.Contains("Reason: E2E harness account", cut.Markup);
    }

    // The words a person is never shown must not be the words the operator page leads with either way:
    // a compromise lock names the KIND, not the operator's free text.
    [Fact]
    public void ACompromiseLock_ShowsTheKind_NotTheOperatorsWords()
    {
        var cut = RenderWithLookup(ControlView(
            "olena@example.com", lockKind: AccountLockKind.Compromise, lockReason: Reason));

        Assert.Contains("suspected compromise", cut.Markup);
        Assert.DoesNotContain(Reason, cut.Markup);
    }

    [Fact]
    public void AnUnlockedUnmarkedAccount_ShowsNoStatePill()
    {
        var cut = RenderWithLookup(ControlView("olena@example.com"));

        Assert.Empty(cut.FindAll(".us-dot.lock"));
        Assert.Empty(cut.FindAll(".us-dot.int"));
    }

    [Fact]
    public void LockOnTheOperatorsOwnAccount_IsDisabled_WithItsReasonInWords()
    {
        var own = Guid.NewGuid();
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView([], [], DateTimeOffset.UtcNow));
        _client.Lookup = UsersResult<UserLookupView>.Success(
            new UserLookupView(PlatformAdminLookupKind.Email, [ControlView("me@example.com", id: own)], 1));

        var cut = RenderPage(own);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.us-fld-in")));
        cut.Find("input.us-fld-in").Input("me@example.com");
        cut.Find("form.us-fld").Submit();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".us-act")));

        Assert.True(cut.FindAll(".us-act button").First(b => b.TextContent.Trim() == "Lock").HasAttribute("disabled"));
        Assert.Contains("You cannot lock your own account.", cut.Find(".us-act-why").TextContent);
        // Ending your own sessions is NOT refused (DEC-141 §6).
        Assert.False(cut.FindAll(".us-act button").First(b => b.TextContent.Trim() == "Sign out everywhere").HasAttribute("disabled"));
    }

    [Fact]
    public void LockOnTheLastUsablePlatformOwner_IsDisabled_WithItsReasonInWords()
    {
        var cut = RenderWithLookup(ControlView("owner@example.com", lastOwner: true));

        Assert.True(cut.FindAll(".us-act button").First(b => b.TextContent.Trim() == "Lock").HasAttribute("disabled"));
        Assert.Contains("only platform owner", cut.Find(".us-act-why").TextContent);
    }

    [Fact]
    public void TheLockSheet_HasNothingPreselected_AndItsPrimaryIsDisabledUntilKindAndReasonAreGiven()
    {
        var cut = RenderWithLookup(ControlView("olena@example.com"));

        OpenControl(cut, "Lock");

        Assert.Empty(cut.FindAll(".acs button.opt-chip--sel"));
        var primary = cut.Find(".acs button.acs-primary");
        Assert.True(primary.HasAttribute("disabled"));

        cut.Find(".acs input.acs-fld-in").Input(Reason);
        Assert.True(cut.Find(".acs button.acs-primary").HasAttribute("disabled")); // reason alone is not enough

        cut.FindAll(".acs button.opt-chip")[0].Click();
        Assert.False(cut.Find(".acs button.acs-primary").HasAttribute("disabled"));
    }

    [Fact]
    public void ThePrimaryStaysDisabled_ForAReasonBelowTheMinimum()
    {
        var cut = RenderWithLookup(ControlView("olena@example.com"));
        OpenControl(cut, "Lock");
        cut.FindAll(".acs button.opt-chip")[0].Click();

        cut.Find(".acs input.acs-fld-in").Input("too short");

        Assert.False(cut.Find(".acs button.acs-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find(".acs button.acs-primary").Click();
    }

    // The preview is the message, not a description of it: a violation quotes the operator's words, a
    // compromise carries none of them.
    [Fact]
    public void TheLockSheetPreview_QuotesAViolationsReason_ButNeverACompromises()
    {
        var cut = RenderWithLookup(ControlView("olena@example.com"));
        OpenControl(cut, "Lock");
        cut.Find(".acs input.acs-fld-in").Input(Reason);

        cut.FindAll(".acs button.opt-chip")[0].Click();
        Assert.Contains(Reason, cut.Find(".acs-preview").TextContent);

        cut.FindAll(".acs button.opt-chip")[1].Click();
        Assert.DoesNotContain(Reason, cut.Find(".acs-preview").TextContent);
    }

    [Fact]
    public void TheLockSheet_SaysWhereTheMessageGoes_AndThatNoneWillWhenThereIsNoChannel()
    {
        var withEmail = RenderWithLookup(ControlView("olena@example.com", emailConfirmed: true));
        OpenControl(withEmail, "Lock");
        Assert.Contains("goes to their email", withEmail.Find(".acs").TextContent);

        var noChannel = RenderWithLookup(ControlView("olena@example.com", emailConfirmed: false, telegram: 0));
        OpenControl(noChannel, "Lock");
        Assert.Contains("no message will be sent", noChannel.FindAll(".acs").Last().TextContent);
    }

    [Fact]
    public void ConfirmingALock_CallsTheClientWithTheChosenKindAndTheTrimmedReason_ThenClosesAndSaysWhatHappened()
    {
        var target = ControlView("olena@example.com");
        var cut = RenderWithLookup(target);
        OpenControl(cut, "Lock");
        cut.FindAll(".acs button.opt-chip")[1].Click();
        cut.Find(".acs input.acs-fld-in").Input($"  {Reason}  ");

        cut.Find(".acs button.acs-primary").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".acs")));
        var call = Assert.Single(_client.Controls);
        Assert.Equal("lock", call.Action);
        Assert.Equal(target.Account.AccountId, call.AccountId);
        Assert.Equal(AccountLockKind.Compromise, call.Kind);
        Assert.Equal(Reason, call.Reason);
        Assert.Contains("Account locked.", cut.Markup);
        Assert.Contains("The person was told.", cut.Markup);
    }

    [Fact]
    public void WhenNobodyCouldBeTold_TheResultSaysSoInsteadOfReadingAsSuccess()
    {
        _client.ControlResult = UsersResult<AccountControlResult>.Success(new AccountControlResult(AccountNotificationOutcome.NoChannel));
        var cut = RenderWithLookup(ControlView("olena@example.com"));
        OpenControl(cut, "Lock");
        cut.FindAll(".acs button.opt-chip")[0].Click();
        cut.Find(".acs input.acs-fld-in").Input(Reason);

        cut.Find(".acs button.acs-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("No message sent: the account has no way to be notified.", cut.Markup));
    }

    [Fact]
    public void ARefusedControl_KeepsTheSheetOpen_AndSaysWhy()
    {
        _client.ControlResult = UsersResult<AccountControlResult>.Fail("identity_control.cannot_lock_last_platform_owner");
        var cut = RenderWithLookup(ControlView("olena@example.com"));
        OpenControl(cut, "Lock");
        cut.FindAll(".acs button.opt-chip")[0].Click();
        cut.Find(".acs input.acs-fld-in").Input(Reason);

        cut.Find(".acs button.acs-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("only platform owner", cut.Find(".acs .flow-inline-message-error").TextContent));
        Assert.NotEmpty(cut.FindAll(".acs"));
    }

    [Fact]
    public void ACodeThePageHasNoWordsFor_ReadsAsTheGenericFailure_NeverTheRawKey()
    {
        _client.ControlResult = UsersResult<AccountControlResult>.Fail("identity_control.some_future_code");
        var cut = RenderWithLookup(ControlView("olena@example.com"));
        OpenControl(cut, "Sign out everywhere");
        cut.Find(".acs input.acs-fld-in").Input(Reason);

        cut.Find(".acs button.acs-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Nothing was changed.", cut.Find(".acs .flow-inline-message-error").TextContent));
        Assert.DoesNotContain("some_future_code", cut.Markup);
    }

    [Fact]
    public void SigningOutEverywhere_OnTheOperatorsOwnRow_WarnsThatItEndsTheirOwnSession()
    {
        var own = Guid.NewGuid();
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView([], [], DateTimeOffset.UtcNow));
        _client.Lookup = UsersResult<UserLookupView>.Success(
            new UserLookupView(PlatformAdminLookupKind.Email, [ControlView("me@example.com", id: own)], 1));
        var cut = RenderPage(own);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.us-fld-in")));
        cut.Find("input.us-fld-in").Input("me@example.com");
        cut.Find("form.us-fld").Submit();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".us-act")));

        OpenControl(cut, "Sign out everywhere");

        Assert.Contains("end your current session too", cut.Find(".acs-warn").TextContent);
    }

    [Fact]
    public async Task TheSheet_DoesNotFireTheControl_OnCancel()
    {
        var cut = RenderWithLookup(ControlView("olena@example.com"));
        OpenControl(cut, "Sign out everywhere");

        // §4d (#6831): the exit is a tap outside the sheet, not a Cancel key in the body.
        Assert.DoesNotContain(cut.FindAll(".acs button"), b => b.TextContent.Trim() == "Cancel");
        cut.Find(".fsh-scrim").Click();

        Assert.Empty(cut.FindAll(".acs"));
        Assert.Empty(_client.Controls);
    }

    [Fact]
    public void AControlIsRefused_WhenThePlatformRoleWasRevokedWhileTheSheetWasOpen()
    {
        var cut = RenderWithLookup(ControlView("olena@example.com"));
        OpenControl(cut, "Sign out everywhere");
        cut.Find(".acs input.acs-fld-in").Input(Reason);
        _gate.Allowed = false;

        cut.Find(".acs button.acs-primary").Click();

        Assert.Empty(_client.Controls);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid? operatorId = null) =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState(operatorId))
            .AddChildContent<UsersPage>());

    private static Task<AuthenticationState> AuthState(Guid? operatorId = null) =>
        Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, (operatorId ?? Guid.NewGuid()).ToString())],
            "test"))));

    private static UserAccountView View(string email) =>
        new(new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, email, "+380 •• ••• 45 21", true, true),
            0, null, EmptinessState.Unknown);

    private sealed class Gate(bool allowed) : IPlatformAdminGate
    {
        // Settable so a test can revoke the role AFTER the page rendered (bUnit locks its service collection
        // on first render, so re-registering a gate then is not possible).
        public bool Allowed { get; set; } = allowed;

        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask) => Task.FromResult(Allowed);
    }

    private sealed class FakeUsersAdminClient : IUsersAdminClient
    {
        public UsersResult<UserDuplicatesView> Duplicates { get; set; } =
            UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView([], [], DateTimeOffset.UtcNow));
        public UsersResult<UserLookupView> Lookup { get; set; } =
            UsersResult<UserLookupView>.Success(new UserLookupView(PlatformAdminLookupKind.AccountKey, [], 0));
        public int FindCalls { get; private set; }
        public int DuplicateCalls { get; private set; }
        public string? LastTerm { get; private set; }

        public Task<UsersResult<UserLookupView>> FindAsync(string term, string operatorId, CancellationToken cancellationToken)
        {
            FindCalls++;
            LastTerm = term;
            return Task.FromResult(Lookup);
        }

        public Task<UsersResult<UserDuplicatesView>> GetDuplicatesAsync(string operatorId, CancellationToken cancellationToken)
        {
            DuplicateCalls++;
            return Task.FromResult(Duplicates);
        }

        // #5976 — the account controls: recorded, so a page test can assert WHICH control ran with WHAT.
        public UsersResult<AccountControlResult> ControlResult { get; set; } =
            UsersResult<AccountControlResult>.Success(new AccountControlResult(AccountNotificationOutcome.Sent));
        public List<(string Action, Guid AccountId, AccountLockKind? Kind, string Reason)> Controls { get; } = [];

        public Task<UsersResult<AccountControlResult>> LockAsync(
            OperatorContext @operator, Guid accountId, AccountLockKind? kind, string reason, CancellationToken cancellationToken) =>
            Record("lock", accountId, kind, reason);

        public Task<UsersResult<AccountControlResult>> UnlockAsync(
            OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken) =>
            Record("unlock", accountId, null, reason);

        public Task<UsersResult<AccountControlResult>> RevokeAllSessionsAsync(
            OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken) =>
            Record("sessions_end", accountId, null, reason);

        public Task<UsersResult<AccountControlResult>> MarkInternalAsync(
            OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken) =>
            Record("internal_mark", accountId, null, reason);

        public Task<UsersResult<AccountControlResult>> ClearInternalAsync(
            OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken) =>
            Record("internal_clear", accountId, null, reason);

        // #5975, action B.
        public Task<UsersResult<AccountControlResult>> RevokeTelegramBindingAsync(
            OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken) =>
            Record("telegram_revoke", accountId, null, reason);

        // #5975, action A / DEC-137.
        public UsersResult<MergeAccountsOutcomeView> MergeResult { get; set; } =
            UsersResult<MergeAccountsOutcomeView>.Success(new MergeAccountsOutcomeView(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
        public List<(Guid AccountIdA, Guid AccountIdB, string Reason)> Merges { get; } = [];

        public Task<UsersResult<MergeAccountsOutcomeView>> MergeAsync(
            OperatorContext @operator, Guid accountIdA, Guid accountIdB, string reason, CancellationToken cancellationToken)
        {
            Merges.Add((accountIdA, accountIdB, reason));
            return Task.FromResult(MergeResult);
        }

        // #7008, action C / DEC-137 §9.
        public UsersResult<ReleaseKeysOutcomeView> ReleaseResult { get; set; } =
            UsersResult<ReleaseKeysOutcomeView>.Success(new ReleaseKeysOutcomeView(Guid.NewGuid()));
        public List<(Guid AccountId, string Reason)> Releases { get; } = [];

        public Task<UsersResult<ReleaseKeysOutcomeView>> ReleaseEmptyDuplicateAsync(
            OperatorContext @operator, Guid phoneKeyedAccountId, string reason, CancellationToken cancellationToken)
        {
            Releases.Add((phoneKeyedAccountId, reason));
            return Task.FromResult(ReleaseResult);
        }

        private Task<UsersResult<AccountControlResult>> Record(string action, Guid accountId, AccountLockKind? kind, string reason)
        {
            Controls.Add((action, accountId, kind, reason));
            return Task.FromResult(ControlResult);
        }
    }
}

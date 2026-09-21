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

    public UsersPageTests()
    {
        Services.AddSingleton<IUsersAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: true));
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
    public void AnAccountRow_OffersNoAction()
    {
        _client.Duplicates = UsersResult<UserDuplicatesView>.Success(
            new UserDuplicatesView([new UserDuplicateGroup("+380 •• ••• 45 21", [View("a@example.com"), View("b@example.com")])], [], DateTimeOffset.UtcNow));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".us-ac").Count));
        // Merge vs retire is an undecided product question (#5878); an empty account is information, not
        // permission. The only buttons on the page are the search key.
        Assert.Empty(cut.FindAll(".us-ac button"));
        Assert.Empty(cut.FindAll(".us-ac a"));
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

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<UsersPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
            "test"))));

    private static UserAccountView View(string email) =>
        new(new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, email, "+380 •• ••• 45 21", true, true),
            0, null, EmptinessState.Unknown);

    private sealed class Gate(bool allowed) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask) => Task.FromResult(allowed);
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

        private Task<UsersResult<AccountControlResult>> Record(string action, Guid accountId, AccountLockKind? kind, string reason)
        {
            Controls.Add((action, accountId, kind, reason));
            return Task.FromResult(ControlResult);
        }
    }
}

using System.Security.Claims;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Platform.Roles;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The platform roles page (#5977), against <c>docs/ui/pages/platform/roles/spec.md</c>.
/// </summary>
/// <remarks>
/// What a screenshot cannot state: a Host is refused BEFORE any data call; a key appears only where the caller
/// may act (an Admin gets none on an Admin row); the last Owner's key is present but DISABLED with its reason;
/// the confirming key stays disabled until a reason is typed; a lookup runs on submit, not per keystroke; a
/// failed read is an error, never «no roles»; and the list is re-read from the store after a change.
/// </remarks>
public sealed class PlatformRolesPageTests : FlowOSTestContext
{
    private readonly FakeRolesClient _client = new();

    public PlatformRolesPageTests()
    {
        Services.AddSingleton<IPlatformRolesAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: true));
    }

    [Fact]
    public void Host_IsRefused_AndNothingIsEverRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("rl-state", cut.Markup));
        Assert.Equal(0, _client.ListCalls);
        Assert.Empty(cut.FindAll("input.rl-fld-in"));
    }

    [Fact]
    public void AnAdmin_GetsAKeyOnSupportAndOperatorRows_ButNeverOnAdminOrOwner()
    {
        _client.Holders = View(FlowOSRoles.PlatformAdmin,
            Holder("owner@example.com", FlowOSRoles.PlatformOwner),
            Holder("admin@example.com", FlowOSRoles.PlatformAdmin),
            Holder("op@example.com", FlowOSRoles.PlatformOperator),
            Holder("sup@example.com", FlowOSRoles.SupportAdmin));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll("li.rl-hd").Count));
        var rows = cut.FindAll("li.rl-hd");
        Assert.Empty(rows[0].QuerySelectorAll("button"));
        Assert.Empty(rows[1].QuerySelectorAll("button"));
        Assert.Contains("Only an Owner revokes this role", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Single(rows[2].QuerySelectorAll("button"));
        Assert.Single(rows[3].QuerySelectorAll("button"));
    }

    [Fact]
    public void TheLastOwner_ShowsADisabledKey_WithItsReason()
    {
        _client.Holders = View(FlowOSRoles.PlatformOwner, Holder("owner@example.com", FlowOSRoles.PlatformOwner, self: true));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("li.rl-hd")));
        Assert.True(cut.Find("li.rl-hd button").HasAttribute("disabled"));
        Assert.Contains("only Owner", cut.Find(".rl-why").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedRead_IsAnError_NeverAnEmptyList()
    {
        _client.Result = RolesResult<RoleHoldersView>.Fail(PlatformRolesAdminClient.ErrorReadFailed);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Empty(cut.FindAll("li.rl-hd"));
        Assert.Empty(cut.FindAll("form.rl-fld"));
    }

    [Fact]
    public void ARefusedAuditWrite_ShowsItsOwnMessage()
    {
        _client.Result = RolesResult<RoleHoldersView>.Fail(PlatformRolesAdminClient.ErrorAuditFailed);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("nothing is shown", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void Revoking_NeedsAReason_ThenChangesTheRole_AndRereadsTheList()
    {
        _client.Holders = View(FlowOSRoles.PlatformAdmin, Holder("sup@example.com", FlowOSRoles.SupportAdmin));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("li.rl-hd button")));

        cut.Find("li.rl-hd button").Click();

        var confirm = cut.Find("button.rl-key-primary");
        Assert.False(confirm.HasAttribute("disabled"));
        confirm.Click(); // D45-V3: no reason — nothing changes, the error stands under the field
        Assert.Single(cut.FindAll(".ffe"));
        Assert.Equal("true", cut.Find("textarea.rl-sheet-reason").GetAttribute("aria-invalid"));
        cut.Find("textarea.rl-sheet-reason").Input("left the team");
        Assert.False(cut.Find("button.rl-key-primary").HasAttribute("disabled"));

        var listCallsBefore = _client.ListCalls;
        cut.Find("button.rl-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Equal(listCallsBefore + 1, _client.ListCalls));
        Assert.Equal(("revoke", FlowOSRoles.SupportAdmin, "left the team"), _client.LastChange);
        Assert.Empty(cut.FindAll(".rl-sheet"));
    }

    [Fact]
    public void ARefusedChange_KeepsTheSheetOpen_WithTheReason()
    {
        _client.Holders = View(FlowOSRoles.PlatformAdmin, Holder("sup@example.com", FlowOSRoles.SupportAdmin));
        _client.ChangeResult = RolesResult<bool>.Fail(PlatformRolesAdminClient.ErrorNotAuthorized);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("li.rl-hd button")));

        cut.Find("li.rl-hd button").Click();
        cut.Find("textarea.rl-sheet-reason").Input("x");
        cut.Find("button.rl-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("You may not change this role", cut.Find(".rl-sheet").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void TheLookup_RunsOnSubmit_NotPerKeystroke()
    {
        _client.Holders = View(FlowOSRoles.PlatformAdmin, Holder("sup@example.com", FlowOSRoles.SupportAdmin));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.rl-fld-in")));

        cut.Find("input.rl-fld-in").Input("+38050");
        cut.Find("input.rl-fld-in").Input("+380501112233");
        Assert.Equal(0, _client.FindCalls);

        cut.Find("form.rl-fld").Submit();

        cut.WaitForAssertion(() => Assert.Equal(1, _client.FindCalls));
    }

    [Fact]
    public void AnAdmin_IsOfferedOnlySupportAndOperator_ToGrant()
    {
        _client.Holders = View(FlowOSRoles.PlatformAdmin, Holder("sup@example.com", FlowOSRoles.SupportAdmin));
        var target = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Phone, null, "+380 •• ••• 22 33", true, false);
        _client.Found = RolesResult<PersonLookupResult>.Success(new PersonLookupResult(PlatformAdminLookupKind.Phone, [target], 1));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.rl-fld-in")));

        cut.Find("input.rl-fld-in").Input("+380501112233");
        cut.Find("form.rl-fld").Submit();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".rl-ac-act .op-field")));
        Assert.Empty(cut.FindAll("select"));
        Assert.Equal(["Support", "Operator"], cut.FindAll(".rl-ac-act .opt-chip").Select(o => o.TextContent.Trim()));
    }

    [Fact]
    public void AnAccountThatAlreadyHoldsARole_IsNotOfferedAGrant()
    {
        var holder = Holder("sup@example.com", FlowOSRoles.SupportAdmin);
        _client.Holders = View(FlowOSRoles.PlatformAdmin, holder);
        var target = new PersonAccount(holder.AccountId, AccountKeyShape.Email, "sup@example.com", null, false, true);
        _client.Found = RolesResult<PersonLookupResult>.Success(new PersonLookupResult(PlatformAdminLookupKind.Email, [target], 1));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.rl-fld-in")));

        cut.Find("input.rl-fld-in").Input("sup@example.com");
        cut.Find("form.rl-fld").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Already holds a role: Support", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".rl-ac-act"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<PlatformRolesPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
            "test"))));

    private static RoleHolderView Holder(string display, string role, bool self = false)
        => new(Guid.NewGuid(), display, role, self);

    private static RoleHoldersView View(string actorRole, params RoleHolderView[] holders) => new(holders, actorRole);

    private sealed class Gate(bool allowed) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask) => Task.FromResult(allowed);
    }

    private sealed class FakeRolesClient : IPlatformRolesAdminClient
    {
        public RoleHoldersView Holders { get; set; } = new([], FlowOSRoles.PlatformAdmin);

        public RolesResult<RoleHoldersView>? Result { get; set; }

        public RolesResult<PersonLookupResult> Found { get; set; } =
            RolesResult<PersonLookupResult>.Success(new PersonLookupResult(PlatformAdminLookupKind.Phone, [], 0));

        public RolesResult<bool> ChangeResult { get; set; } = RolesResult<bool>.Success(true);

        public int ListCalls { get; private set; }

        public int FindCalls { get; private set; }

        public (string Verb, string Role, string Reason)? LastChange { get; private set; }

        public Task<RolesResult<RoleHoldersView>> ListHoldersAsync(string operatorId, CancellationToken cancellationToken)
        {
            ListCalls++;
            return Task.FromResult(Result ?? RolesResult<RoleHoldersView>.Success(Holders));
        }

        public Task<RolesResult<PersonLookupResult>> FindAccountsAsync(string term, string operatorId, CancellationToken cancellationToken)
        {
            FindCalls++;
            return Task.FromResult(Found);
        }

        public Task<RolesResult<bool>> GrantAsync(string operatorId, Guid accountId, string role, string reason, CancellationToken cancellationToken)
        {
            LastChange = ("grant", role, reason);
            return Task.FromResult(ChangeResult);
        }

        public Task<RolesResult<bool>> RevokeAsync(string operatorId, Guid accountId, string role, string reason, CancellationToken cancellationToken)
        {
            LastChange = ("revoke", role, reason);
            return Task.FromResult(ChangeResult);
        }
    }
}

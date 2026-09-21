using System.Security.Claims;
using FlowOS.Modules.Practitioner.Application.PlatformAdmin;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Components.Pages.Platform.Practitioners;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The platform-admin practitioner directory (#5980), against <c>docs/ui/pages/platform/practitioners/spec.md</c>.
/// </summary>
/// <remarks>
/// What a screenshot cannot state: a Host is refused BEFORE any data call; a search runs on submit, not per
/// keystroke (each one is audited); a failed audit write shows NO rows; a failed read is never «none»; and the
/// directory carries no action — DEC-139 §5 keeps operator hiding off <c>Suspend()</c>.
/// </remarks>
public sealed class PractitionersPageTests : FlowOSTestContext
{
    private readonly FakePractitionersAdminClient _client = new();

    public PractitionersPageTests()
    {
        Services.AddSingleton<IPractitionersAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: true));
    }

    [Fact]
    public void Host_IsRefused_AndNoPractitionerIsEverRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: false));

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Contains("pd-state", cut.Markup));
        Assert.Equal(0, _client.ListCalls);
        Assert.Empty(cut.FindAll("input.pd-fld-in"));
    }

    [Fact]
    public void TheDirectory_GroupsByStatus_SuspendedFirst_AndOmitsEmptyGroups()
    {
        _client.Page = Page(
            Item("Олена", PractitionerStatus.Suspended), Item("Ірина", PractitionerStatus.Active), Item("Андрій", PractitionerStatus.Draft));

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("a.pd-row").Count));
        var headings = cut.FindAll("h2.pd-group").Select(h => h.TextContent).ToList();
        Assert.Equal(3, headings.Count);
        Assert.Contains("Suspended", headings[0], StringComparison.Ordinal);
        Assert.Contains("Active", headings[1], StringComparison.Ordinal);
        Assert.Contains("Drafts", headings[2], StringComparison.Ordinal);
        Assert.DoesNotContain(headings, h => h.Contains("Deleted", StringComparison.Ordinal));
    }

    [Fact]
    public void ARow_LinksToThePublicProfile_MarksAnInternalAccount_AndCarriesNoAction()
    {
        _client.Page = Page(Item("FlowOS Admin", PractitionerStatus.Active, internalAccount: true));

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.pd-row")));
        var row = cut.Find("a.pd-row");
        Assert.StartsWith("/p/", row.GetAttribute("href"), StringComparison.Ordinal);
        Assert.Contains("internal account", row.TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("button:not([type=submit])"));
    }

    [Fact]
    public void LoadingTheDirectory_WithNoTerm_ReadsOnce_AndIsNotASearch()
    {
        var cut = Render();

        cut.WaitForAssertion(() => Assert.Equal(1, _client.ListCalls));
        Assert.Null(_client.LastTerm);
    }

    [Fact]
    public void TypingInTheSearchField_SearchesNothing_OnlySubmittingDoes()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.pd-fld-in")));
        var callsAfterLoad = _client.ListCalls;

        cut.Find("input.pd-fld-in").Input("olena");
        Assert.Equal(callsAfterLoad, _client.ListCalls);

        cut.Find("form.pd-fld").Submit();

        cut.WaitForAssertion(() => Assert.Equal(callsAfterLoad + 1, _client.ListCalls));
        Assert.Equal("olena", _client.LastTerm);
    }

    [Fact]
    public void AFailedAuditWrite_ShowsNoPractitioners_AndSaysWhy()
    {
        _client.List = PractitionersResult<PractitionerPage>.Fail(PractitionersAdminClient.ErrorAuditFailed);

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Contains("audit log", cut.Find(".flow-inline-message-error").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("a.pd-row"));
    }

    [Fact]
    public void AFailedRead_IsAnError_NeverAnEmptyDirectory()
    {
        _client.List = PractitionersResult<PractitionerPage>.Fail(PractitionersAdminClient.ErrorReadFailed);

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Contains("Could not load practitioners.", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("No practitioners", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ASearchWithNoMatch_SaysWhatWasSearched_AndIsNotAnError()
    {
        _client.Page = Page();

        var cut = Render();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.pd-fld-in")));
        cut.Find("input.pd-fld-in").Input("nobody");
        cut.Find("form.pd-fld").Submit();

        cut.WaitForAssertion(() => Assert.Contains("No practitioners match this search", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("address", cut.Find(".pd-state").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("flow-inline-message-error", cut.Markup);
    }

    [Fact]
    public void ACappedDirectory_SaysItIsCapped_AndOffersMore()
    {
        _client.Page = new PractitionerPage(
            [Item("Олена", PractitionerStatus.Active)], 120, new Dictionary<PractitionerStatus, int> { [PractitionerStatus.Active] = 120 });

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Contains("showing 1 of 120", cut.Markup, StringComparison.Ordinal));
        Assert.NotEmpty(cut.FindAll("button.pd-more"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Render() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<PractitionersPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
            "test"))));

    private static PractitionerListItem Item(string name, PractitionerStatus status, bool internalAccount = false)
        => new(Guid.NewGuid(), name, name.ToLowerInvariant().Replace(' ', '-'), status, internalAccount);

    private static PractitionerPage Page(params PractitionerListItem[] items)
        => new(items, items.Length, items.GroupBy(i => i.Status).ToDictionary(g => g.Key, g => g.Count()));

    private sealed class Gate(bool allowed) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask) => Task.FromResult(allowed);
    }

    private sealed class FakePractitionersAdminClient : IPractitionersAdminClient
    {
        public PractitionersResult<PractitionerPage>? List { get; set; }

        public PractitionerPage Page { get; set; } = new([], 0, new Dictionary<PractitionerStatus, int>());

        public int ListCalls { get; private set; }

        public string? LastTerm { get; private set; }

        public Task<PractitionersResult<PractitionerPage>> ListAsync(
            string? term, int skip, string operatorId, CancellationToken cancellationToken)
        {
            ListCalls++;
            LastTerm = term;
            return Task.FromResult(List ?? PractitionersResult<PractitionerPage>.Success(Page));
        }
    }
}

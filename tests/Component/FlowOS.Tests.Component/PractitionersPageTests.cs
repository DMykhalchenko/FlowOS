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
/// keystroke (each one is audited); a failed audit write shows NO rows; a failed read is never «none»; and the one
/// action a row carries is the catalogue hide (#6043) — DEC-139 §5 keeps operator hiding off <c>Suspend()</c>. The hide
/// needs a reason before it can be confirmed, is said to be recorded and NOT yet in force, and a failed change is never
/// shown as done.
/// </remarks>
public sealed class PractitionersPageTests : FlowOSTestContext
{
    private readonly FakePractitionersAdminClient _client = new();

    public PractitionersPageTests()
    {
        Services.AddSingleton<IPractitionersAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: true));
        Services.AddSingleton<FlowOS.Web.Security.IPlatformRoleGate>(_roles);
    }

    private readonly Roles _roles = new();

    // #13552 (D37-T1, DEC-425) — the key beside the hide key; the reason and the message reach the client as typed.
    [Fact]
    public void AnOperator_WritesToTheTeacher_WithAReason()
    {
        _client.Page = Page(Item("Андрій", PractitionerStatus.Active));
        var cut = Render();

        cut.WaitForElement("button.pd-write").Click();
        cut.Find("#sw-reason").Input("Фото не його, просимо замінити");
        cut.Find("#sw-text").Input("Добрий день!");
        cut.Find("button.sw-primary").Click();

        var sent = Assert.Single(_client.Written);
        Assert.Equal(("Добрий день!", "Фото не його, просимо замінити"), (sent.Text, sent.Reason));
        Assert.Equal(_client.Page.Items[0].ActorId, sent.ActorId);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#sw-reason")));
    }

    [Fact]
    public void WithoutTheOperatorRole_OrForADeletedProfile_ThereIsNoWriteKey()
    {
        _client.Page = Page(Item("Андрій", PractitionerStatus.Active), Item("Був", PractitionerStatus.Deleted));
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.pd-write")));

        _roles.Operator = false;
        var support = Render();
        support.WaitForAssertion(() => Assert.Equal(2, support.FindAll("a.pd-row").Count));
        Assert.Empty(support.FindAll("button.pd-write"));
    }

    private sealed class Roles : FlowOS.Web.Security.IPlatformRoleGate
    {
        public bool Operator { get; set; } = true;

        public Task<bool> IsAtLeastSupportAsync(System.Security.Claims.ClaimsPrincipal user) => Task.FromResult(true);

        public Task<bool> IsAtLeastOperatorAsync(System.Security.Claims.ClaimsPrincipal user) => Task.FromResult(Operator);

        public Task<bool> IsAtLeastAdminAsync(System.Security.Claims.ClaimsPrincipal user) => Task.FromResult(false);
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
    public void TheDirectory_GroupsByStatus_ActiveFirst_AndOmitsEmptyGroups()
    {
        _client.Page = Page(
            Item("Ірина", PractitionerStatus.Active), Item("Андрій", PractitionerStatus.Draft));

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("a.pd-row").Count));
        var headings = cut.FindAll("h2.pd-group").Select(h => h.TextContent).ToList();
        Assert.Equal(2, headings.Count);
        Assert.Contains("Active", headings[0], StringComparison.Ordinal);
        Assert.Contains("Drafts", headings[1], StringComparison.Ordinal);
        Assert.DoesNotContain(headings, h => h.Contains("Deleted", StringComparison.Ordinal));
        Assert.DoesNotContain(headings, h => h.Contains("Suspended", StringComparison.Ordinal));
    }

    [Fact]
    public void ARow_LinksToThePublicProfile_MarksAnInternalAccount_AndItsKeyIsASiblingOfTheLink()
    {
        _client.Page = Page(Item("FlowOS Admin", PractitionerStatus.Active, internalAccount: true));

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.pd-row")));
        var row = cut.Find("a.pd-row");
        Assert.StartsWith("/p/", row.GetAttribute("href"), StringComparison.Ordinal);
        Assert.Contains("internal account", row.TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("a.pd-row button"));
        Assert.Single(cut.FindAll("li.pd-row-item > button.pd-act"));
    }

    [Fact]
    public void AHiddenRow_KeepsItsStatusPill_AddsAHiddenPill_AndCarriesNoNoteThatTheHideIsNotInForce()
    {
        var hidden = Item("Ірина", PractitionerStatus.Active);
        _client.Page = Page(hidden, Item("Олена", PractitionerStatus.Active));
        _client.Hidden = [hidden.ActorId];

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("li.pd-row-item").Count));
        var row = cut.FindAll("li.pd-row-item")[0];
        Assert.Contains("Active", row.QuerySelector("a.pd-row")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Hidden from catalogue", row.QuerySelector("a.pd-row")!.TextContent, StringComparison.Ordinal);
        // #9975 — the hide is in force on every public surface now (the catalogue, its search, the sitemap, the public schedules), so neither row says it is «recorded, not yet in force».
        Assert.Null(row.QuerySelector("p.pd-fact"));
        Assert.Contains("Restore to catalogue", row.QuerySelector("button.pd-act")!.TextContent, StringComparison.Ordinal);
        Assert.Null(cut.FindAll("li.pd-row-item")[1].QuerySelector("p.pd-fact"));
        Assert.Contains("1 hidden from the catalogue", cut.Find("p.pd-sub").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Hiding_NeedsAReason_BeforeItCanBeConfirmed_AndThenHidesThatPractitioner()
    {
        var target = Item("Ірина", PractitionerStatus.Active);
        _client.Page = Page(target);
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.pd-act")));

        cut.Find("button.pd-act").Click();

        Assert.False(cut.Find("button.chs-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.chs-primary").Click();
        cut.Find("input.chs-fld-in").Input("short");
        Assert.False(cut.Find("button.chs-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.chs-primary").Click();
        cut.Find("input.chs-fld-in").Input("wrongly public profile");
        Assert.False(cut.Find("button.chs-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.chs-primary").Click();
        cut.FindAll("input.chs-fld-in")[1].Input("The photo is not yours. Add your own.");
        Assert.False(cut.Find("button.chs-primary").HasAttribute("disabled"));

        cut.Find("button.chs-primary").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".chs")));
        var call = Assert.Single(_client.Changes);
        Assert.Equal((target.ActorId, "wrongly public profile", true), (call.ActorId, call.Reason, call.Hide));
        Assert.Equal("The photo is not yours. Add your own.", Assert.Single(_client.DisplayReasons));
        Assert.Contains("Restore to catalogue", cut.Find("button.pd-act").TextContent, StringComparison.Ordinal);
        Assert.Contains("Hidden from the catalogue: Ірина", cut.Find("p.pd-done").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AHideThatFails_IsNeverShownAsDone_AndKeepsTheSheetOpen()
    {
        _client.Page = Page(Item("Ірина", PractitionerStatus.Active));
        _client.Change = PractitionersResult<bool>.Fail(PractitionersAdminClient.ErrorChangeFailed);
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.pd-act")));
        cut.Find("button.pd-act").Click();
        cut.Find("input.chs-fld-in").Input("wrongly public profile");
        cut.FindAll("input.chs-fld-in")[1].Input("The photo is not yours. Add your own.");

        cut.Find("button.chs-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Nothing was changed", cut.Find(".chs").TextContent, StringComparison.Ordinal));
        Assert.Contains("Hide from catalogue", cut.Find("button.pd-act").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("p.pd-done"));
    }

    // Someone else hid the person first: the row is brought in line and the sheet CLOSES. Leaving it open would
    // flip it to «restore» under a reason typed for «hide».
    [Fact]
    public void AHideRefusedAsAlreadyHidden_ClosesTheSheet_AndShowsTheRowAsHidden()
    {
        _client.Page = Page(Item("Ірина", PractitionerStatus.Active));
        _client.Change = PractitionersResult<bool>.Fail("hiding.catalogue_already_hidden");
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.pd-act")));
        cut.Find("button.pd-act").Click();
        cut.Find("input.chs-fld-in").Input("wrongly public profile");
        cut.FindAll("input.chs-fld-in")[1].Input("The photo is not yours. Add your own.");

        cut.Find("button.chs-primary").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".chs")));
        Assert.Contains("Restore to catalogue", cut.Find("button.pd-act").TextContent, StringComparison.Ordinal);
        Assert.Contains("already hidden", cut.Find("p.pd-done").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHideSheet_CarriesNoNoteThatTheHideIsOnlyRecorded_BecauseItIsInForce()
    {
        _client.Page = Page(Item("Ірина", PractitionerStatus.Active));
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.pd-act")));

        cut.Find("button.pd-act").Click();

        // The sheet still opens with its reason field (the control), and says nothing of «recorded, not yet in force» (#9975).
        Assert.NotNull(cut.Find(".chs").QuerySelector("textarea, input"));
        Assert.DoesNotContain("in force", cut.Find(".chs").TextContent, StringComparison.OrdinalIgnoreCase);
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
        _client.List = PractitionersResult<OperatorPractitionerList>.Fail(PractitionersAdminClient.ErrorAuditFailed);

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Contains("audit log", cut.Find(".flow-inline-message-error").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("a.pd-row"));
    }

    [Fact]
    public void AFailedRead_IsAnError_NeverAnEmptyDirectory()
    {
        _client.List = PractitionersResult<OperatorPractitionerList>.Fail(PractitionersAdminClient.ErrorReadFailed);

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
        => new(Guid.NewGuid(), Guid.NewGuid(), name, name.ToLowerInvariant().Replace(' ', '-'), status, internalAccount);

    // D49-D7a (#9546, boards PlatformTeachersOwn / PlatformTeachersTakeDown) — an own discipline of a teacher can be taken down, with a reason.
    private static PractitionerListItem WithOwn(string name, params string[] own)
        => Item(name, PractitionerStatus.Active) with { OwnDisciplines = [.. own.Select(o => new OperatorOwnDiscipline(o, "movement-body"))] };

    [Fact]
    public void ARowWithOwnDisciplines_ListsThemWithATakeDownKey_AndARowWithoutNoneDoesNot()
    {
        _client.Page = Page(WithOwn("Андрій", "Акройога для пар", "Гончарство"), Item("Ірина", PractitionerStatus.Active));

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("li.pd-row-item").Count));
        Assert.Equal(2, cut.FindAll("button.pd-own-key").Count);
        Assert.Contains("Акройога для пар", cut.FindAll("button.pd-own-key")[0].TextContent);
        Assert.Empty(cut.FindAll("li.pd-row-item")[1].QuerySelectorAll("button.pd-own-key"));
    }

    [Fact]
    public void TheTakeDown_NeedsAReasonOfTenCharacters_ThenCallsTheClient_AndTheKeyLeavesTheRow()
    {
        var teacher = WithOwn("Андрій", "Акройога для пар", "Гончарство");
        _client.Page = Page(teacher);
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("button.pd-own-key").Count));

        cut.FindAll("button.pd-own-key")[0].Click();
        Assert.False(cut.Find("button.ots-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ots-primary").Click();
        cut.Find("input.ots-fld-in").Input("коротко");
        Assert.False(cut.Find("button.ots-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ots-primary").Click();
        cut.Find("input.ots-fld-in").Input("Назва — реклама з телефоном");
        Assert.False(cut.Find("button.ots-primary").HasAttribute("disabled"));
        cut.Find("button.ots-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.pd-own-key")));
        var call = Assert.Single(_client.TakeDowns);
        Assert.Equal((teacher.Id, "Акройога для пар", "Назва — реклама з телефоном"), call);
        Assert.Empty(cut.FindAll("button.ots-primary"));
        Assert.Contains("Гончарство", cut.Find("button.pd-own-key").TextContent);
    }

    [Fact]
    public void ARefusedTakeDown_KeepsTheSheetOpen_WithTheReason_AndTheRowAsItWas()
    {
        _client.Page = Page(WithOwn("Андрій", "Акройога для пар"));
        _client.Change = PractitionersResult<bool>.Fail("practitioner.discipline_not_own");
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.pd-own-key")));

        cut.Find("button.pd-own-key").Click();
        cut.Find("input.ots-fld-in").Input("Назва — реклама з телефоном");
        cut.Find("button.ots-primary").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ots .flow-inline-message-error")));
        Assert.Single(cut.FindAll("button.pd-own-key"));
    }

    private static PractitionerPage Page(params PractitionerListItem[] items)
        => new(items, items.Length, items.GroupBy(i => i.Status).ToDictionary(g => g.Key, g => g.Count()));

    private sealed class Gate(bool allowed) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask) => Task.FromResult(allowed);
    }

    private sealed class FakePractitionersAdminClient : IPractitionersAdminClient
    {
        public PractitionersResult<OperatorPractitionerList>? List { get; set; }

        public PractitionerPage Page { get; set; } = new([], 0, new Dictionary<PractitionerStatus, int>());

        public HashSet<Guid> Hidden { get; set; } = [];

        public PractitionersResult<bool> Change { get; set; } = PractitionersResult<bool>.Success(true);

        public List<(Guid ActorId, string Reason, bool Hide)> Changes { get; } = [];
        public List<string> DisplayReasons { get; } = [];

        public int ListCalls { get; private set; }

        public string? LastTerm { get; private set; }

        public Task<PractitionersResult<OperatorPractitionerList>> ListAsync(
            string? term, int skip, string operatorId, CancellationToken cancellationToken)
        {
            ListCalls++;
            LastTerm = term;
            return Task.FromResult(List ?? PractitionersResult<OperatorPractitionerList>.Success(new OperatorPractitionerList(Page, Hidden)));
        }

        public Task<PractitionersResult<bool>> HideFromCatalogueAsync(Guid actorId, string reason, string displayReason, string operatorId, CancellationToken cancellationToken)
        {
            DisplayReasons.Add(displayReason);
            Changes.Add((actorId, reason, true));
            return Task.FromResult(Change);
        }

        public Task<PractitionersResult<bool>> RestoreToCatalogueAsync(Guid actorId, string reason, string operatorId, CancellationToken cancellationToken)
        {
            Changes.Add((actorId, reason, false));
            return Task.FromResult(Change);
        }

        public List<(Guid ActorId, string Text, string Reason)> Written { get; } = [];

        public Task<PractitionersResult<Guid>> WriteAsync(Guid actorId, string text, string reason, string operatorId, CancellationToken cancellationToken)
        {
            Written.Add((actorId, text, reason));
            return Task.FromResult(PractitionersResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<string?> GetOperatorFirstNameAsync(string operatorId, CancellationToken cancellationToken) => Task.FromResult<string?>("Данило");

        public List<(Guid ProfileId, string Discipline, string Reason)> TakeDowns { get; } = [];

        public Task<PractitionersResult<bool>> TakeDownOwnDisciplineAsync(Guid profileId, string disciplineName, string reason, string operatorId, CancellationToken cancellationToken)
        {
            TakeDowns.Add((profileId, disciplineName, reason));
            return Task.FromResult(Change);
        }
    }
}

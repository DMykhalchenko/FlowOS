using System.Security.Claims;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Privacy;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #3855 — canon: docs/ui/pages/data-deletion/spec.md. The page has two states decided by ?code, and the
// unknown-code case is a normal outcome rather than an error — a signed callback naming no local account
// still mints a code on purpose, so that "already deleted" and "never existed" read identically and the
// callback cannot be used as an account-existence oracle.
public sealed class DataDeletionPageTests : FlowOSTestContext
{
    [Fact]
    public void WithoutACode_ShowsInstructionsForBothRoutesIn_AndNoStatusBlock()
    {
        WireUp(null);

        var cut = Render<DataDeletionPage>();

        Assert.Empty(cut.FindAll(".dd-status"));
        Assert.Single(cut.FindAll(".dd-how"));

        // The Facebook-only route is the whole reason this page is anonymous: without it the instruction
        // is "open your account settings", which that person cannot do.
        Assert.Contains("Facebook", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Single(cut.FindAll("a[href='/privacy']"));
    }

    [Fact]
    public void WithACodeForAnOpenRequest_ReportsItRecorded()
    {
        var requestId = Guid.NewGuid();
        WireUp(new PrivacyRequestStatusDto("AccountDeletion", "Requested", DateTimeOffset.UtcNow));
        Navigate(requestId);

        var cut = Render<DataDeletionPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".dd-note--ok"));
            Assert.Empty(cut.FindAll(".dd-note--error"));
        });
    }

    [Fact]
    public void WithAnUnknownCode_SaysSoPlainly_AndIsNotAnErrorState()
    {
        WireUp(null);
        Navigate(Guid.NewGuid());

        var cut = Render<DataDeletionPage>();

        cut.WaitForAssertion(() =>
        {
            // A neutral note, not the error tone: an unresolvable code is the expected outcome for a large
            // share of real callbacks, and dressing it as a failure would tell the reader something false.
            Assert.Single(cut.FindAll(".dd-note"));
            Assert.Empty(cut.FindAll(".dd-note--error"));
            Assert.Empty(cut.FindAll(".dd-note--ok"));
        });
    }

    // A code that is not a Guid is a typo, and must land on the same honest answer rather than throwing.
    [Fact]
    public void WithACodeThatIsNotAGuid_FallsBackToTheSameHonestAnswer()
    {
        WireUp(null);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/data-deletion?code=not-a-guid");

        var cut = Render<DataDeletionPage>();

        Assert.Single(cut.FindAll(".dd-note"));
        Assert.Empty(cut.FindAll(".dd-note--error"));
    }

    // The instructions stay on screen in every state — someone who cannot read their status still needs
    // to know how to ask.
    [Fact]
    public void TheInstructionsSurviveEveryStatusState()
    {
        WireUp(null);
        Navigate(Guid.NewGuid());

        var cut = Render<DataDeletionPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dd-how")));
    }

    // #9309 — board DataDeletion. The page is anonymous by design (DEC-325 K-D1), so a visitor reads the same two
    // lists and gets the door where a signed-in person gets the two keys.
    [Fact]
    public void ShowsWhatIsDeletedAndWhatStays_AsTheBoardsTwoLists()
    {
        var cut = RenderAs(null, new FakeClient(null));

        Assert.Equal("Delete your account", cut.Find("h1").TextContent.Trim());
        Assert.Equal(["What we delete", "What stays — without your name"], cut.FindAll(".dd-kicker").Select(k => k.TextContent.Trim()));
        var lists = cut.FindAll(".dd-items");
        Assert.Equal(3, lists[0].QuerySelectorAll(".dd-item").Length);
        Assert.Equal(2, lists[1].QuerySelectorAll(".dd-item").Length);
        Assert.Single(cut.FindAll(".dd-offer"));
    }

    [Fact]
    public void AVisitor_GetsTheDoor_NotTheKeys()
    {
        var cut = RenderAs(null, new FakeClient(null));

        Assert.Equal("/account/sign-in?ReturnUrl=%2Fdata-deletion", cut.Find(".dd-keys a.dd-key--primary").GetAttribute("href"));
        Assert.Empty(cut.FindAll(".dd-keys button"));
        // The Facebook-only route stays reachable for the person who cannot sign in.
        Assert.Single(cut.FindAll(".dd-how"));
    }

    [Fact]
    public void ASignedInPerson_GetsBothKeys_AndNoDoor()
    {
        var cut = RenderAs(Guid.NewGuid(), new FakeClient(null));

        Assert.Equal(
            ["Send the deletion request", "Get a copy of my data"],
            cut.FindAll(".dd-keys button.dd-key").Select(b => b.TextContent.Trim()));
        Assert.Empty(cut.FindAll(".dd-keys a"));
    }

    [Fact]
    public async Task TheDeleteKey_AsksFirst_AndOnlyTheConfirmationSendsTheRequest()
    {
        var actor = Guid.NewGuid();
        var client = new FakeClient(null);
        var cut = RenderAs(actor, client);

        await cut.InvokeAsync(() => cut.Find(".dd-key--danger").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dd-confirm--danger")));
        Assert.Null(client.DeletionActor);

        await cut.InvokeAsync(() => cut.Find(".dd-confirm--danger .dd-key--danger").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dd-note--ok")));
        Assert.Equal(actor, client.DeletionActor);
        Assert.Null(client.ExportActor);
    }

    [Fact]
    public async Task TheCopyKey_SendsTheExportRequest_NotTheDeletion()
    {
        var actor = Guid.NewGuid();
        var client = new FakeClient(null);
        var cut = RenderAs(actor, client);

        await cut.InvokeAsync(() => cut.FindAll(".dd-keys button.dd-key")[1].Click());
        await cut.InvokeAsync(() => cut.Find(".dd-confirm .dd-key--primary").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dd-note--ok")));
        Assert.Equal(actor, client.ExportActor);
        Assert.Null(client.DeletionActor);
    }

    [Fact]
    public async Task ARequestAlreadyPending_SaysSo_AndIsNotShownAsSent()
    {
        var client = new FakeClient(null) { DeletionResult = PrivacyRequestResult.Fail("privacy.request_already_pending") };
        var cut = RenderAs(Guid.NewGuid(), client);

        await cut.InvokeAsync(() => cut.Find(".dd-key--danger").Click());
        await cut.InvokeAsync(() => cut.Find(".dd-confirm--danger .dd-key--danger").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dd-note--error")));
        Assert.Empty(cut.FindAll(".dd-note--ok"));
    }

    // DEC-326 (#7594, board DataDeletionStatus): the person's own open deletion request is steps, with «Скасувати запит» only until a space is told.
    private static PrivacyRequestDto Mine(params PrivacyRequestStepView[] steps) =>
        new(Guid.NewGuid(), "AccountDeletion", "Requested", TimeProvider.System.GetUtcNow().AddDays(-3), null, steps);

    [Fact]
    public void AnOpenDeletion_ShowsTheFourSteps_TheTerm_AndTheCancelKey_WhileNoSpaceIsTold()
    {
        var request = Mine(new PrivacyRequestStepView("Confirmed", TimeProvider.System.GetUtcNow(), 1, 1));
        var cut = RenderAs(Guid.NewGuid(), new FakeClient(null) { Mine = [request] });

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".dd-step").Count));
        Assert.Equal(2, cut.FindAll(".dd-step--done").Count);
        Assert.Contains("Cancel the request", cut.Find(".dd-req .dd-key").TextContent);
        // One request is open: a second deletion is not offered.
        Assert.Empty(cut.FindAll(".dd-key--danger"));
    }

    [Fact]
    public void OnceTheSpacesAreNotified_TheCountIsShown_AndTheCancelKeyIsGone()
    {
        var now = TimeProvider.System.GetUtcNow();
        var request = Mine(
            new PrivacyRequestStepView("Confirmed", now, 1, 1),
            new PrivacyRequestStepView("Found", now, 1, 1),
            new PrivacyRequestStepView("SpacesNotified", now, 2, 3));
        var cut = RenderAs(Guid.NewGuid(), new FakeClient(null) { Mine = [request] });

        cut.WaitForAssertion(() => Assert.Contains("Spaces notified — 2 of 3", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".dd-req button.dd-key"));
    }

    [Fact]
    public async Task TappingCancel_AsksForThatRequest_ForThatPerson()
    {
        var actor = Guid.NewGuid();
        var request = Mine();
        var client = new FakeClient(null) { Mine = [request] };
        var cut = RenderAs(actor, client);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dd-req .dd-key")));

        await cut.InvokeAsync(() => cut.Find(".dd-req .dd-key").Click());

        Assert.Equal([request.Id], client.Cancelled);
    }

    [Fact]
    public void AVisitor_SeesNoRequestOfTheirOwn()
    {
        var cut = RenderAs(null, new FakeClient(null) { Mine = [Mine()] });

        Assert.Empty(cut.FindAll(".dd-req"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAs(Guid? actor, FakeClient client)
    {
        Services.AddSingleton<IPrivacyRequestClient>(client);
        var identity = actor is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity([new Claim("platform_actor_id", actor.Value.ToString())], "test");
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<DataDeletionPage>());
    }

    private void Navigate(Guid code)
        => Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/data-deletion?code={code:N}");

    private void WireUp(PrivacyRequestStatusDto? status)
        => Services.AddSingleton<IPrivacyRequestClient>(new FakeClient(status));

    private sealed class FakeClient(PrivacyRequestStatusDto? status) : IPrivacyRequestClient
    {
        public Task<PrivacyRequestStatusDto?> FindRequestByIdAsync(Guid requestId, CancellationToken ct)
            => Task.FromResult(status);

        public Task<MyDataExportDto?> GetMyDataExportAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult<MyDataExportDto?>(null);

        public IReadOnlyList<PrivacyRequestDto> Mine { get; set; } = [];
        public List<Guid> Cancelled { get; } = [];
        public PrivacyRequestResult CancelResult { get; set; } = PrivacyRequestResult.Ok();

        public Task<IReadOnlyList<PrivacyRequestDto>> GetMyRequestsAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult(Mine);

        public Task<PrivacyRequestResult> CancelRequestAsync(Guid actorId, Guid requestId, CancellationToken ct)
        {
            Cancelled.Add(requestId);
            return Task.FromResult(CancelResult);
        }

        public Guid? ExportActor { get; private set; }
        public Guid? DeletionActor { get; private set; }
        public PrivacyRequestResult ExportResult { get; set; } = PrivacyRequestResult.Ok();
        public PrivacyRequestResult DeletionResult { get; set; } = PrivacyRequestResult.Ok();

        public Task<PrivacyRequestResult> RequestDataCorrectionAsync(Guid actorId, string description, CancellationToken ct) => Task.FromResult(PrivacyRequestResult.Ok());

        public Task<PrivacyRequestResult> RequestDataExportAsync(Guid actorId, CancellationToken ct)
        {
            ExportActor = actorId;
            return Task.FromResult(ExportResult);
        }

        public Task<PrivacyRequestResult> RequestAccountDeletionAsync(Guid actorId, CancellationToken ct)
        {
            DeletionActor = actorId;
            return Task.FromResult(DeletionResult);
        }
    }
}

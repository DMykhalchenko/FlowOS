using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.BuildingBlocks.Application.Platform;
using System.Security.Claims;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Web.Components.Pages.Platform.Privacy;
using FlowOS.Web.Privacy;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The operator queue for GDPR requests (#3860), against its canon spec
/// (<c>docs/ui/pages/platform/privacy-requests/spec.md</c>).
/// </summary>
/// <remarks>
/// Three of these assertions exist because neither a class diagram nor a screenshot can state them: that
/// a RESOLVED row offers no action (the aggregate refuses a second resolution, so offering one would be
/// an action that always fails — the #2520 shape), that a Host is refused the page entirely rather than
/// shown an empty one, and that pending rows come OLDEST first because this queue is driven by a
/// deadline rather than by recency.
/// </remarks>
public sealed class PrivacyRequestQueuePageTests : FlowOSTestContext
{
    private readonly FakePrivacyRequestAdminClient _client = new();
    private const string SecretToken = "tok-do-not-render";

    public PrivacyRequestQueuePageTests()
    {
        Services.AddSingleton<IPrivacyRequestAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new AllowPlatformAdminGate());
    }

    [Fact]
    public void Queue_RendersFlatDividedRows_NotATableOrPanel()
    {
        _client.Queue = [Pending("AccountDeletion", 5, "olena@example.com")];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        Assert.DoesNotContain("flow-panel", cut.Markup);
        Assert.DoesNotContain("flow-toolbar", cut.Markup);
        Assert.DoesNotContain("<table", cut.Markup);
    }

    /// <summary>
    /// Terminal is terminal. <c>PrivacyRequest.Complete/Reject</c> refuse a second resolution
    /// (<c>privacy.request_already_resolved</c>), so a resolved row must offer nothing.
    /// </summary>
    [Fact]
    public void ResolvedRow_OffersNoAction_WhileAPendingOneDoes()
    {
        _client.Queue = [Pending("DataExport", 3, "open@example.com"), Resolved("Completed", "done@example.com")];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        // Both halves in one assertion on purpose: "no button on the resolved row" passes for every
        // reason a button could be absent, including a page that renders none at all.
        Assert.Equal(2, cut.FindAll(".pq-row-item").Count);
        Assert.Single(cut.FindAll("button.pq-act"));
    }

    [Fact]
    public void PendingRows_ComeOldestFirst_BecauseTheQueueIsDrivenByADeadline()
    {
        // The client returns them in queue order; the page must not re-sort them into recency order.
        _client.Queue =
        [
            Pending("AccountDeletion", 40, "oldest@example.com"),
            Pending("DataExport", 3, "newest@example.com"),
        ];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        var rows = cut.FindAll(".pq-row-item");
        Assert.Contains("o•••@example.com", rows[0].TextContent);
        Assert.Contains("n•••@example.com", rows[1].TextContent);
    }

    /// <summary>
    /// A request older than the GDPR one-month deadline is marked overdue — by a word, not by colour
    /// alone, so the state survives a reader who cannot distinguish the dot.
    /// </summary>
    [Fact]
    public void OverdueRow_IsMarkedByAWord_NotOnlyByItsDot()
    {
        _client.Queue = [Pending("AccountDeletion", 40, "late@example.com")];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        Assert.Single(cut.FindAll(".pq-dot.late"));
        Assert.Contains("Overdue", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RowWithNoSurvivingAccount_SaysSo_AndNeverShowsARawGuid()
    {
        var actorId = Guid.NewGuid();
        _client.Queue = [new PrivacyRequestQueueItem(
            Guid.NewGuid(), actorId, null, "AccountDeletion", "Requested",
            DateTimeOffset.UtcNow.AddDays(-5), null, null, null, null)];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        Assert.Contains("account deleted", cut.Markup, StringComparison.OrdinalIgnoreCase);
        // The row is still shown — an account already gone from under an open request is precisely the
        // one an operator must not lose track of — but the id is never put on screen.
        Assert.Single(cut.FindAll(".pq-row-item"));
        Assert.DoesNotContain(actorId.ToString(), cut.Markup);
    }

    /// <summary>
    /// #3921 — completing an AccountDeletion row whose account is already gone (delete-then-resolve)
    /// cannot reach the subject: the address is captured when PrivacyRequestCompleted is HANDLED,
    /// strictly after the operator resolves. The resolve form warns before the click rather than letting
    /// the confirmation fail silently.
    /// </summary>
    [Fact]
    public void ResolveForm_WarnsBeforeCompleting_WhenTheAccountIsAlreadyGone()
    {
        var row = new PrivacyRequestQueueItem(
            Guid.NewGuid(), Guid.NewGuid(), null, "AccountDeletion", "Requested",
            DateTimeOffset.UtcNow.AddDays(-5), null, null, null, null);
        _client.Queue = [row];

        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        cut.Find("button.pq-act").Click();

        cut.WaitForAssertion(() => Assert.Contains("pq-form", cut.Markup));
        Assert.Contains("cannot tell the subject", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The warning is narrow to the one case it names: a surviving account must not show it — an
    /// over-broad warning trains operators to ignore it.
    /// </summary>
    [Fact]
    public void ResolveForm_DoesNotWarn_WhenTheAccountSurvives()
    {
        _client.Queue = [Pending("AccountDeletion", 5, "olena@example.com")];

        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        cut.Find("button.pq-act").Click();

        cut.WaitForAssertion(() => Assert.Contains("pq-form", cut.Markup));
        Assert.DoesNotContain("cannot tell the subject", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A DataExport request deletes nothing, so an account already gone by other means is not this
    /// ruling's case — the warning must not fire for it.
    /// </summary>
    [Fact]
    public void ResolveForm_DoesNotWarn_ForADataExportRequest_EvenWithNoSurvivingAccount()
    {
        var row = new PrivacyRequestQueueItem(
            Guid.NewGuid(), Guid.NewGuid(), null, "DataExport", "Requested",
            DateTimeOffset.UtcNow.AddDays(-5), null, null, null, null);
        _client.Queue = [row];

        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        cut.Find("button.pq-act").Click();

        cut.WaitForAssertion(() => Assert.Contains("pq-form", cut.Markup));
        Assert.DoesNotContain("cannot tell the subject", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// #4533 — the domain refuses <c>Complete()</c> on a DataExport row without an artefact reference, so
    /// the resolve form must ask for one; an AccountDeletion completion needs no such field.
    /// </summary>
    [Fact]
    public void ResolveForm_ShowsTheArtifactField_ForADataExportRow()
    {
        _client.Queue = [Pending("DataExport", 3, "open@example.com")];

        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        cut.Find("button.pq-act").Click();

        cut.WaitForAssertion(() => Assert.Contains("pq-form", cut.Markup));
        Assert.Single(cut.FindAll(".pq-fld"), el => el.TextContent.Contains("delivered", StringComparison.OrdinalIgnoreCase));
    }

    // #10541 (DEC-303 item 1) — a correction is a row of its own kind, resolved through the same form with no artifact field.
    [Fact]
    public void ACorrectionRow_IsNamedCorrection_AndItsResolveFormAsksForNoArtifact()
    {
        _client.Queue = [Pending("DataCorrection", 3, "fix@example.com")];

        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        Assert.Contains("Correction", cut.Markup);
        Assert.DoesNotContain("Data export", cut.Markup);
        cut.Find("button.pq-act").Click();

        cut.WaitForAssertion(() => Assert.Contains("pq-form", cut.Markup));
        Assert.DoesNotContain("delivered", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ResolveForm_DoesNotShowTheArtifactField_ForAnAccountDeletionRow()
    {
        _client.Queue = [Pending("AccountDeletion", 3, "other@example.com")];

        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.Contains("pq-row", cut.Markup));
        cut.Find("button.pq-act").Click();

        cut.WaitForAssertion(() => Assert.Contains("pq-form", cut.Markup));
        Assert.DoesNotContain("delivered", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A closed DataExport row shows where the export landed, the same way it shows the resolution note
    /// — the audit trail this whole slice exists to keep.
    /// </summary>
    [Fact]
    public void ClosedDataExportRow_ShowsTheArtifactReference()
    {
        _client.Queue = [Resolved("Completed", "done@example.com")];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("https://export.example.com/abc123", cut.Markup));
    }

    /// <summary>
    /// The security boundary: a studio Host is refused, and — the half that matters — is shown no
    /// subject identity at all. An empty page would satisfy a naive "no rows" check.
    /// </summary>
    [Fact]
    public void Host_IsRefused_AndTheQueueIsNeverEvenFetched()
    {
        Services.AddSingleton<IPlatformAdminGate>(new DenyPlatformAdminGate());
        _client.Queue = [Pending("AccountDeletion", 5, "someone.else@example.com")];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("pq-state", cut.Markup));
        Assert.Empty(cut.FindAll(".pq-row-item"));
        Assert.DoesNotContain("someone.else@example.com", cut.Markup);
        // The gate runs before the data call, not merely before the render — so nothing was read.
        Assert.Equal(0, _client.QueueCalls);
        Assert.Equal(0, _client.PackageCalls);
    }

    [Fact]
    public void EmptyQueue_ReadsAsTheGoodState_NotAnError()
    {
        _client.Queue = [];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("pq-state", cut.Markup));
        Assert.Empty(cut.FindAll(".pq-row-item"));
        Assert.DoesNotContain("flow-inline-message-error", cut.Markup);
    }

    /// <summary>
    /// #5986 — attention (failed / stalled, request still open) is its own group and comes first; the
    /// row says which by a WORD, not only by its dot.
    /// </summary>
    [Fact]
    public void Packages_ListNeedsAttentionFirst_AndNameTheStateInWords()
    {
        _client.Queue = [Pending("DataExport", 3, "open@example.com")];
        _client.Packages =
        [
            Package("Delivered", "done@example.com", attention: false, linkUses: 1),
            Package("Failed", "broken@example.com", attention: true, reason: "privacy.export_assembly_failed"),
            Package("Built", "stuck@example.com", attention: true, stalled: true),
        ];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("Needs attention", cut.Markup));
        var text = cut.Markup;
        Assert.True(text.IndexOf("b•••@example.com", StringComparison.Ordinal) < text.IndexOf("d•••@example.com", StringComparison.Ordinal));
        Assert.Contains("Failed", text);
        Assert.Contains("Stalled", text);
        Assert.Contains("The archive could not be assembled.", text);
        Assert.Contains("link used 1 of 5", text);
        Assert.Equal(2, cut.FindAll(".pq-row-item .pq-dot.late").Count);
    }

    /// <summary>
    /// The link is a credential to a full personal dossier: a use COUNT is shown, the token, the delivery
    /// link and the artefact key are not — they are not even on the item the page receives.
    /// </summary>
    [Fact]
    public void Packages_NeverRenderTheTokenOrAnArtifactKey()
    {
        _client.Queue = [Pending("DataExport", 3, "open@example.com")];
        _client.Packages = [Package("Delivered", "done@example.com", attention: false, linkUses: 2)];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("link used 2 of 5", cut.Markup));
        Assert.DoesNotContain(SecretToken, cut.Markup);
        Assert.DoesNotContain("privacy-exports/", cut.Markup);
        Assert.DoesNotContain(typeof(DataExportPackageOperatorItem).GetProperties(),
            p => p.Name is "Token" or "DeliveryLink" or "ArtifactRef" or "ArtifactReference");
    }

    /// <summary>A failed READ is not an empty list: unknown is not zero, and the request rows above stay usable.</summary>
    [Fact]
    public void PackageReadFailure_IsItsOwnError_NotAnEmptyList_AndTheQueueSurvives()
    {
        _client.Queue = [Pending("DataExport", 3, "open@example.com")];
        _client.PackagesThrow = true;

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("Could not load export packages.", cut.Markup));
        Assert.DoesNotContain("No export packages", cut.Markup);
        Assert.Contains("o•••@example.com", cut.Markup);
    }

    // D37-G3: the queue has no reveal, so no address on it is ever in full — the rows, the packages, nowhere in the markup.
    [Fact]
    public void NoAddressIsShownInFull_OnARequestRowOrAPackageRow()
    {
        _client.Queue = [Pending("DataExport", 3, "open@example.com")];
        _client.Packages = [Package("Delivered", "done@example.com", attention: false, linkUses: 1)];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("d•••@example.com", cut.Markup));
        Assert.Contains("o•••@example.com", cut.Markup);
        Assert.DoesNotContain("open@example.com", cut.Markup);
        Assert.DoesNotContain("done@example.com", cut.Markup);
    }

    // The raw error key of a package that could not be sent is a sentence, never the key itself.
    [Fact]
    public void AMissingDeliveryOrigin_ReadsAsASentence_NotAsTheRawKey()
    {
        _client.Queue = [Pending("DataExport", 3, "open@example.com")];
        _client.Packages = [Package("Failed", "broken@example.com", attention: true, reason: "privacy.export_no_delivery_origin")];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("No delivery address is configured", cut.Markup));
        Assert.DoesNotContain("privacy.export_no_delivery_origin", cut.Markup);
    }

    [Fact]
    public void TheCard_ShowsTheOldestOpenRequest_AndPickingARowMovesIt()
    {
        _client.Queue =
        [
            Pending("AccountDeletion", 40, "oldest@example.com"),
            Pending("DataExport", 3, "newest@example.com"),
        ];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pq-row-item").Count));
        Assert.Equal("o•••@example.com", cut.Find(".plc .plc-title").TextContent);
        Assert.Contains("pq-row-on", cut.FindAll(".pq-row")[0].ClassName);

        cut.FindAll(".pq-row")[1].Click();

        Assert.Equal("n•••@example.com", cut.Find(".plc .plc-title").TextContent);
        Assert.Contains("pls--picked", cut.Find(".pls").ClassName);
    }

    [Fact]
    public void TheResolveForm_LivesInTheCard_AndPickingAnotherRowClosesIt()
    {
        _client.Queue = [Pending("DataExport", 3, "open@example.com"), Pending("AccountDeletion", 5, "other@example.com")];
        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pq-row-item").Count));

        cut.Find(".plc .pq-act").Click();

        Assert.NotEmpty(cut.FindAll(".plc .pq-form"));
        Assert.Empty(cut.FindAll(".pq-row-item .pq-form"));

        cut.FindAll(".pq-row")[1].Click();

        Assert.Empty(cut.FindAll(".pq-form"));
    }

    [Fact]
    public void AClosedRequest_ShowsItsNoteInTheCard_AndOffersNoAction()
    {
        _client.Queue = [Resolved("Completed", "done@example.com")];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".plc")));
        Assert.Empty(cut.FindAll(".plc .pq-act"));
        Assert.Empty(cut.FindAll(".plc .pq-dock"));
    }

    [Fact]
    public void NoPackages_WithARequestOnTheQueue_SaysSo()
    {
        _client.Queue = [Pending("DataExport", 3, "open@example.com")];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("No export packages", cut.Markup));
    }

    [Fact]
    public void EmptyQueueAndNoPackages_OmitsThePackageSection()
    {
        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Contains("pq-state", cut.Markup));
        Assert.DoesNotContain("Export packages", cut.Markup);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderQueue() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<PrivacyRequestsPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, "0a0a0a0a-0000-4000-8000-00000000c0de")], "test"))));

    private static DataExportPackageOperatorItem Package(
        string status, string email, bool attention, bool stalled = false, string? reason = null, int? linkUses = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), email, status, stalled, attention,
            DateTimeOffset.UtcNow.AddDays(-3),
            status is "Built" or "Delivered" or "Failed" ? DateTimeOffset.UtcNow.AddDays(-3) : null,
            status == "Delivered" ? DateTimeOffset.UtcNow.AddDays(-2) : null,
            reason, linkUses, linkUses is null ? null : 5);

    private static PrivacyRequestQueueItem Pending(string kind, int ageDays, string email) =>
        new(Guid.NewGuid(), Guid.NewGuid(), email, kind, "Requested",
            DateTimeOffset.UtcNow.AddDays(-ageDays), null, null, null, null);

    private static PrivacyRequestQueueItem Resolved(string status, string email) =>
        new(Guid.NewGuid(), Guid.NewGuid(), email, "DataExport", status,
            DateTimeOffset.UtcNow.AddDays(-20), "danylo@example.com", DateTimeOffset.UtcNow.AddDays(-2), "erased",
            "https://export.example.com/abc123");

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

    // DEC-303 (#7556, board PlatformPrivacy): a deletion is steps, and the execution opens only after all of them.
    private static PrivacyRequestQueueItem DeletionWithSteps(params string[] done) => new(
        Guid.NewGuid(), Guid.NewGuid(), "olena@example.com", "AccountDeletion", "Requested",
        TimeProvider.System.GetUtcNow().AddDays(-5), null, null, null, null,
        [.. done.Select(k => new PrivacyRequestStepItem(k, "op@x.test", TimeProvider.System.GetUtcNow(), 1, 1))]);

    [Fact]
    public void ADeletionWithNoStepDone_OffersOnlyTheFirstStep_AndTheExecutionIsClosed()
    {
        _client.Queue = [DeletionWithSteps()];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pq-step").Count));
        Assert.Single(cut.FindAll("button.pq-step-do"));
        Assert.True(cut.Find("button.pq-key-danger").HasAttribute("disabled"));
    }

    [Fact]
    public void TappingAStep_AsksForThatStep_WithTheOperator()
    {
        var row = DeletionWithSteps();
        _client.Queue = [row];
        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.pq-step-do")));

        cut.Find(".pq-reason-in").Input("the reason for the audit");
        cut.Find("button.pq-step-do").Click();

        cut.WaitForAssertion(() => Assert.Equal([(row.Id, PrivacyRequestStepKind.Confirmed, 0, 0)], _client.Advanced));
    }

    [Fact]
    public void WithEveryStepDone_TheExecutionOpens_AndItAsksForTheLastStep()
    {
        var row = DeletionWithSteps("Confirmed", "Found", "SpacesNotified");
        _client.Queue = [row];
        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.pq-key-danger")));
        Assert.Empty(cut.FindAll("button.pq-step-do"));
        // Even with every step done the execution needs the reason (DEC-306): the key is active, and pressed without one it shows the error and asks for nothing.
        Assert.False(cut.Find("button.pq-key-danger").HasAttribute("disabled"));
        cut.Find("button.pq-key-danger").Click();
        Assert.Empty(_client.Advanced);
        Assert.Single(cut.FindAll(".ffe"));
        cut.Find(".pq-reason-in").Input("the reason for the audit");
        Assert.False(cut.Find("button.pq-key-danger").HasAttribute("disabled"));

        cut.Find(".pq-reason-in").Input("the reason for the audit");
        cut.Find("button.pq-key-danger").Click();

        cut.WaitForAssertion(() => Assert.Equal([(row.Id, PrivacyRequestStepKind.Executed, 0, 0)], _client.Advanced));
    }

    [Fact]
    public void RemindingTheSpaces_AsksForTheReason_ThenSendsIt()
    {
        var row = DeletionWithSteps("Confirmed", "Found");
        _client.Queue = [row];
        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.pq-remind")));

        cut.Find("button.pq-remind").Click();
        Assert.Empty(_client.Reminders);

        cut.Find(".pq-reason-in").Input("the reason for the audit");
        cut.Find("button.pq-remind").Click();

        cut.WaitForAssertion(() => Assert.Equal([(row.Id, "the reason for the audit")], _client.Reminders));
    }

    [Fact]
    public void ARemindedDeletion_HoldsTheKeyUntilTomorrow_AndSaysSo()
    {
        _client.Queue = [DeletionWithSteps("Confirmed", "Found") with { SpacesRemindedAtUtc = TimeProvider.System.GetUtcNow() }];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.True(cut.Find("button.pq-remind").HasAttribute("disabled")));
        Assert.Contains("Reminded today · again tomorrow", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("reminded today · owners and administrators", cut.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Confirmed")]
    [InlineData("Confirmed", "Found", "SpacesNotified")]
    public void TheReminderKey_StandsOnlyBetweenFoundAndTheSpacesStep(params string[] done)
    {
        _client.Queue = [DeletionWithSteps(done)];

        var cut = RenderQueue();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pq-step")));
        Assert.Empty(cut.FindAll("button.pq-remind"));
    }

    [Fact]
    public void TheResolveFormOfADeletion_HasNoCompleteKey_OnlyRefusal()
    {
        _client.Queue = [DeletionWithSteps()];
        var cut = RenderQueue();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.pq-act")));

        cut.Find("button.pq-act").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.pq-key-reject")));
        Assert.Empty(cut.FindAll(".pq-dock button.pq-key-primary"));
    }

    private sealed class FakePrivacyRequestAdminClient : IPrivacyRequestAdminClient
    {
        public List<(Guid RequestId, string? Note)> Reminders { get; } = [];

        public Task<PrivacyRequestResult> RemindSpacesAsync(
            Guid requestId, string operatorName, string? note, OperatorContext @operator, CancellationToken cancellationToken)
        {
            Reminders.Add((requestId, note));
            return Task.FromResult(PrivacyRequestResult.Ok());
        }

        public IReadOnlyList<PrivacyRequestQueueItem> Queue { get; set; } = [];
        public int QueueCalls { get; private set; }
        public IReadOnlyList<DataExportPackageOperatorItem> Packages { get; set; } = [];
        public bool PackagesThrow { get; set; }
        public int PackageCalls { get; private set; }
        public List<(Guid Id, bool Completed, string ResolvedBy, string? Note, string? ArtifactReference)> Resolved { get; } = [];
        public PrivacyRequestResult ResolveResult { get; set; } = PrivacyRequestResult.Ok();

        public Task<IReadOnlyList<PrivacyRequestQueueItem>> GetQueueAsync(CancellationToken cancellationToken)
        {
            QueueCalls++;
            return Task.FromResult(Queue);
        }

        public Task<IReadOnlyList<DataExportPackageOperatorItem>> GetExportPackagesAsync(CancellationToken cancellationToken)
        {
            PackageCalls++;
            return PackagesThrow ? throw new InvalidOperationException("boom") : Task.FromResult(Packages);
        }

        public List<(Guid Id, PrivacyRequestStepKind Step, int Notified, int Total)> Advanced { get; } = [];
        public int Spaces { get; set; } = 3;

        public Task<PrivacyRequestResult> AdvanceStepAsync(
            Guid requestId, PrivacyRequestStepKind step, string operatorName, int notified, int total, string? note,
            OperatorContext @operator, CancellationToken cancellationToken)
        {
            Advanced.Add((requestId, step, notified, total));
            return Task.FromResult(PrivacyRequestResult.Ok());
        }

        public Task<int> CountSpacesOfAccountAsync(Guid accountId, CancellationToken cancellationToken) => Task.FromResult(Spaces);

        public Task<PrivacyRequestResult> ResolveAsync(
            Guid requestId, bool completed, string resolvedBy, string? note, string? artifactReference,
            OperatorContext @operator, CancellationToken cancellationToken)
        {
            Resolved.Add((requestId, completed, resolvedBy, note, artifactReference));
            return Task.FromResult(ResolveResult);
        }
    }
}

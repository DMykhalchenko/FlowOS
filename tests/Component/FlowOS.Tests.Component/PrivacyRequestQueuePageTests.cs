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
        Assert.Contains("oldest@example.com", rows[0].TextContent);
        Assert.Contains("newest@example.com", rows[1].TextContent);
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

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderQueue() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<PrivacyRequestsPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, "0a0a0a0a-0000-4000-8000-00000000c0de")], "test"))));

    private static PrivacyRequestQueueItem Pending(string kind, int ageDays, string email) =>
        new(Guid.NewGuid(), Guid.NewGuid(), email, kind, "Requested",
            DateTimeOffset.UtcNow.AddDays(-ageDays), null, null, null, null);

    private static PrivacyRequestQueueItem Resolved(string status, string email) =>
        new(Guid.NewGuid(), Guid.NewGuid(), email, "DataExport", status,
            DateTimeOffset.UtcNow.AddDays(-20), "danylo@example.com", DateTimeOffset.UtcNow.AddDays(-2), "erased",
            "https://export.example.com/abc123");

    private sealed class AllowPlatformAdminGate : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(true);
    }

    private sealed class DenyPlatformAdminGate : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(false);
    }

    private sealed class FakePrivacyRequestAdminClient : IPrivacyRequestAdminClient
    {
        public IReadOnlyList<PrivacyRequestQueueItem> Queue { get; set; } = [];
        public int QueueCalls { get; private set; }
        public List<(Guid Id, bool Completed, string ResolvedBy, string? Note, string? ArtifactReference)> Resolved { get; } = [];
        public PrivacyRequestResult ResolveResult { get; set; } = PrivacyRequestResult.Ok();

        public Task<IReadOnlyList<PrivacyRequestQueueItem>> GetQueueAsync(CancellationToken cancellationToken)
        {
            QueueCalls++;
            return Task.FromResult(Queue);
        }

        public Task<PrivacyRequestResult> ResolveAsync(
            Guid requestId, bool completed, string resolvedBy, string? note, string? artifactReference,
            OperatorContext @operator, CancellationToken cancellationToken)
        {
            Resolved.Add((requestId, completed, resolvedBy, note, artifactReference));
            return Task.FromResult(ResolveResult);
        }
    }
}

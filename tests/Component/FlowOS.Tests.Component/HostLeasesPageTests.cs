using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Leasing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4646 — the grantee's half of DEC-098. This is the only surface that can carry the acting actor the
// consent check reads (the row is ITenantOwned on the STUDIO), so the actor it sends is a test subject
// in its own right, not an implementation detail.
public sealed class HostLeasesPageTests : FlowOSTestContext
{
    [Fact]
    public void ProposedLease_OffersAcceptAndDecline()
    {
        var client = new FakeHostLeaseClient([Dto(status: "Proposed", studioName: "Sakura Yoga Studio")]);

        var cut = RenderPage(client);

        // A bUnit-hosted IStringLocalizer resolves the NEUTRAL (English) resx regardless of OS locale.
        cut.WaitForAssertion(() => Assert.Contains("Sakura Yoga Studio", cut.Markup));
        Assert.Equal(2, cut.FindAll(".hl-actions button").Count);
    }

    [Theory]
    [InlineData("Active")]
    [InlineData("Declined")]
    [InlineData("Withdrawn")]
    [InlineData("Ended")]
    public void NonProposedLease_OffersNoTransition(string status)
    {
        // Asked of the domain, not assumed: HostLease.Accept/Decline both call RequireProposed(), so a
        // key offered here would be offered-then-refused.
        var client = new FakeHostLeaseClient([Dto(status: status, studioName: "Sakura")]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hl-card")));
        Assert.Empty(cut.FindAll(".hl-actions button"));
    }

    [Fact]
    public void Accept_SendsTheAUTHENTICATEDActor_NotTheRowsGrantee()
    {
        // The wrong-actor case, from the surface's side: the page must never send the id printed on the
        // row (which any caller could forge into a DTO) — it sends who is logged in, and the handler
        // refuses when the two differ. If this page sent the row's own GranteeActorId, every accept would
        // succeed and the consent direction would be a comment.
        var signedIn = Guid.NewGuid();
        var lease = Dto(status: "Proposed", studioName: "Sakura", granteeActorId: Guid.NewGuid());
        var client = new FakeHostLeaseClient([lease]);

        var cut = RenderPage(client, actorId: signedIn);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".hl-actions button")));
        cut.FindAll(".hl-actions button")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal(signedIn, client.AcceptedBy?.Value));
        Assert.NotEqual(lease.GranteeActorId, client.AcceptedBy?.Value);
        Assert.Equal(lease.StudioTenantId, client.AcceptedTenantId?.Value);
    }

    [Fact]
    public void RefusedTransition_ShowsTheDomainReason_AndLeavesTheRowRetryable()
    {
        var client = new FakeHostLeaseClient(
            [Dto(status: "Proposed", studioName: "Sakura")],
            refusal: "host_lease.not_the_grantee");

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".hl-actions button")));
        cut.FindAll(".hl-actions button")[0].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hl-message--error")));
        Assert.Empty(cut.FindAll("button[disabled]"));
    }

    [Fact]
    public void AnswerFirst_ProposedLeadsActiveThenTerminal()
    {
        var client = new FakeHostLeaseClient([
            Dto(status: "Ended", studioName: "Ended studio"),
            Dto(status: "Active", studioName: "Active studio"),
            Dto(status: "Proposed", studioName: "Proposed studio"),
        ]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".hl-card").Count));
        var names = cut.FindAll(".hl-studio-name").Select(n => n.TextContent.Trim()).ToList();
        Assert.Equal(["Proposed studio", "Active studio", "Ended studio"], names);
    }

    [Fact]
    public void ExpiredActiveLease_ReadsAsFinished_ThoughNothingStoredSaysSo()
    {
        using var culture = UiCultureScope.Use("uk");
        // DEC-098: expiry is a computed read, and HostLeaseStatus has no Expired. An Active lease whose
        // window has passed must not read «Active».
        var client = new FakeHostLeaseClient([Dto(
            status: "Active",
            studioName: "Sakura",
            from: DateTimeOffset.UtcNow.AddDays(-60),
            to: DateTimeOffset.UtcNow.AddDays(-30))]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Contains("Строк минув", cut.Markup));
    }

    [Fact]
    public void FreeLease_ReadsAsFree_NotAsZeroMoney()
    {
        using var culture = UiCultureScope.Use("uk");
        // A zero rate is a real term (DEC-098: the venue hosts for free), not a field nobody filled in.
        var client = new FakeHostLeaseClient([Dto(status: "Active", studioName: "Sakura", rateKopecks: 0)]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Contains("безкоштовно", cut.Markup));
        Assert.DoesNotContain("0.00 UAH", cut.Markup);
    }

    [Fact]
    public void WholeVenueLease_NamesTheVenue_NotARawGuid()
    {
        using var culture = UiCultureScope.Use("uk");
        var hallless = Dto(status: "Proposed", studioName: "Sakura", hallId: null);
        var client = new FakeHostLeaseClient([hallless]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Contains("уся студія", cut.Markup));
    }

    [Fact]
    public void Window_RendersTheLastDayItCovers_NotTheExclusiveEnd()
    {
        // EffectiveToUtc is exclusive (HostLease.AuthorisesAt reads `now < EffectiveToUtc`, and the
        // propose form submits the start of the day AFTER the last one), so rendering it raw showed a
        // lease offered «до 30 вересня» as running to 01.10 — one day more than anyone agreed to. Found
        // by driving the real form against a live database (#4646), not in review.
        // Built from LOCAL midnight so the assertion means the same thing in any machine time zone.
        var start = new DateTimeOffset(new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Local));
        var endExclusive = new DateTimeOffset(new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Local));
        var client = new FakeHostLeaseClient([Dto(status: "Proposed", studioName: "Sakura", from: start, to: endExclusive)]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Contains("01.09.2026 – 30.09.2026", cut.Markup));
    }

    [Fact]
    public void NoLeases_ShowsEmptyState_WithNoActionOffered()
    {
        // A practitioner cannot propose a lease to themselves (DEC-032/DEC-098), so there is no action an
        // empty state could offer.
        var client = new FakeHostLeaseClient([]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hl-empty-state")));
        Assert.Empty(cut.FindAll("button"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(
        IHostLeaseClient client, Guid? actorId = null)
    {
        Services.AddSingleton(client);
        Services.AddSingleton(TimeProvider.System);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, (actorId ?? Guid.NewGuid()).ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<HostLeasesPage>());
    }

    private static HostLeaseDto Dto(
        string status,
        string studioName,
        Guid? granteeActorId = null,
        Guid? hallId = null,
        long rateKopecks = 60000,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null) => new(
        Guid.NewGuid(), Guid.NewGuid(), studioName, granteeActorId ?? Guid.NewGuid(),
        GranteeDisplayName: string.Empty, hallId, HallName: hallId is null ? null : "Great hall",
        EffectiveFromUtc: from ?? DateTimeOffset.UtcNow.AddDays(1),
        EffectiveToUtc: to ?? DateTimeOffset.UtcNow.AddDays(30),
        RateKopecks: rateKopecks, Status: status, ProposedAt: DateTimeOffset.UtcNow,
        AcceptedAt: null, TerminatedAt: null, EndReasonCode: null);

    private sealed class FakeHostLeaseClient(IReadOnlyList<HostLeaseDto> forGrantee, string? refusal = null)
        : IHostLeaseClient
    {
        public Task<int> CountProposedForStudioAsync(TenantId studioTenantId, CancellationToken ct) => Task.FromResult(0);

        public PlatformActorId? AcceptedBy { get; private set; }

        public TenantId? AcceptedTenantId { get; private set; }

        public Task<IReadOnlyList<HostLeaseDto>> GetForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => Task.FromResult(forGrantee);

        public Task<HostLeaseDto> AcceptAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
        {
            AcceptedBy = granteeActorId;
            AcceptedTenantId = studioTenantId;
            if (refusal is not null)
                throw new InvalidOperationException(refusal);

            var lease = forGrantee.First(l => l.Id == id.Value);
            return Task.FromResult(lease with { Status = "Active", AcceptedAt = DateTimeOffset.UtcNow });
        }

        public Task<HostLeaseDto> DeclineAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
        {
            if (refusal is not null)
                throw new InvalidOperationException(refusal);

            var lease = forGrantee.First(l => l.Id == id.Value);
            return Task.FromResult(lease with { Status = "Declined", TerminatedAt = DateTimeOffset.UtcNow });
        }

        public Task<IReadOnlyList<HostLeaseDto>> GetForStudioAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<LeaseCandidate>> GetLeaseCandidatesAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task ProposeAsync(
            TenantId studioTenantId, PlatformActorId granteeActorId, Guid? hallId,
            DateTimeOffset effectiveFromUtc, DateTimeOffset effectiveToUtc, long rateKopecks,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostLeaseDto> WithdrawAsync(TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostLeaseDto> EndAsync(TenantId studioTenantId, HostLeaseId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}

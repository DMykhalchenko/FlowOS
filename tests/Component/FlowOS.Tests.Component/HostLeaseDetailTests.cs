using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4646 — HostLeaseDetail: the LANDLORD's sheet. «Відкликати» retracts an unanswered offer on one tap
// (HostLease.Withdraw takes only the clock); «Завершити» gates on a required reason, which the domain
// itself refuses blank (host_lease.reason_code_required). Accept/Decline are absent by design — only the
// grantee answers (DEC-032/DEC-098).
public sealed class HostLeaseDetailTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    [Fact]
    public void RendersScopeContext_AndGranteeFocus()
    {
        var cut = RenderDetail(new FakeHostLeaseClient());

        Assert.Equal("Great hall", cut.Find(".hld-hero-ctx").TextContent.Trim());
        Assert.Equal("Марта Дорошенко", cut.Find(".hld-hero-title").TextContent.Trim());
    }

    [Fact]
    public void Proposed_OffersWithdrawOnly_NeverAcceptOrEnd()
    {
        var cut = RenderDetail(new FakeHostLeaseClient());
        var dock = Services.GetRequiredService<ShellDockState>();

        var keys = dock.Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "back-arrow");
        var action = Assert.Single(keys, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("Withdraw", action.Label);
        Assert.True(action.Enabled);
        _ = cut;
    }

    [Fact]
    public async Task WithdrawKey_OnSuccess_CallsWithdraw_AndRaisesOnResolvedWithTheReadBackRow()
    {
        HostLeaseDto? resolved = null;
        var client = new FakeHostLeaseClient();
        var cut = RenderDetail(client, onResolved: l => resolved = l);

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.True(client.WithdrawCalled);
        Assert.Equal(TenantGuid, client.LastTenantId?.Value);
        // The state the store reports, never one the sheet inferred from "the call did not throw".
        Assert.Equal("Withdrawn", resolved?.Status);
    }

    [Fact]
    public void Active_OffersEnd_WhichOpensTheReasonFieldRatherThanActing()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Active"));
        var dock = Services.GetRequiredService<ShellDockState>();

        var end = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("End", end.Label);
        Assert.Empty(cut.FindAll(".hld-field"));
    }

    [Fact]
    public async Task EndKey_OpensReasonField_AndStaysDisabledUntilNonBlank()
    {
        var client = new FakeHostLeaseClient();
        var cut = RenderDetail(client, Item("Active"));
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        // The domain refuses a blank reason (host_lease.reason_code_required), so the key waits on its
        // own argument rather than being offered and then refused.
        Assert.Single(cut.FindAll(".hld-field"));
        Assert.False(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
        Assert.False(client.EndCalled);

        cut.Find(".hld-input").Input("зал на ремонті");

        var confirm = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.True(confirm.Enabled);
        await cut.InvokeAsync(() => confirm.OnClick.InvokeAsync());

        Assert.Equal("зал на ремонті", client.LastReasonCode);
    }

    [Theory]
    [InlineData("Declined")]
    [InlineData("Withdrawn")]
    [InlineData("Ended")]
    public void Terminal_OffersOnlyTheExitKey(string status)
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item(status));
        var dock = Services.GetRequiredService<ShellDockState>();

        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal("back-arrow", key.IconName);
        Assert.Single(cut.FindAll(".hld-outcome"));
    }

    [Fact]
    public async Task RefusedTransition_ShowsTheDomainReason_AndReEnablesTheDock()
    {
        var client = new FakeHostLeaseClient(refusal: "host_lease.not_proposed");
        var cut = RenderDetail(client);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.Single(cut.FindAll(".flow-inline-message-error"));
        Assert.True(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    [Fact]
    public void FreeLease_ReadsAsFree_NotAsZeroMoney()
    {
        using var culture = UiCultureScope.Use("uk");
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Proposed", rateKopecks: 0));

        Assert.Contains("безкоштовно", cut.Markup);
        Assert.DoesNotContain("0.00 UAH", cut.Markup);
    }

    // ---- the GRANTEE's side (#5953) ------------------------------------------------------------------

    [Fact]
    public void Grantee_Proposed_OffersAcceptAndDecline_NeverWithdrawOrEnd()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());
        var dock = Services.GetRequiredService<ShellDockState>();

        var keys = dock.Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "back-arrow");
        Assert.Equal("Accept", Assert.Single(keys, k => k.Kind == DockKeyKind.Primary).Label);
        Assert.Contains(keys, k => k.Label == "Decline");
        Assert.DoesNotContain(keys, k => k.Label is "Withdraw" or "End");
        _ = cut;
    }

    // Asked of the domain, not assumed: Accept/Decline both call RequireProposed(), and ending a live grant
    // is scoped by tenant alone (EndHostLeaseCommand carries no actor) — so this side offers nothing here.
    [Theory]
    [InlineData("Active")]
    [InlineData("Declined")]
    [InlineData("Withdrawn")]
    [InlineData("Ended")]
    public void Grantee_NonProposed_OffersOnlyTheExitKey(string status)
    {
        var cut = RenderDetail(
            new FakeHostLeaseClient(), Item(status), side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());
        var dock = Services.GetRequiredService<ShellDockState>();

        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal("back-arrow", key.IconName);
        _ = cut;
    }

    [Fact]
    public void Grantee_NamesTheStudio_NotThemselves()
    {
        // GetForGranteeAsync populates StudioName and leaves GranteeDisplayName empty — the reader knows
        // their own name. A sheet that named the grantee here would render the fallback label on every row.
        var lease = Item("Proposed") with { StudioName = "Sakura Yoga Studio", GranteeDisplayName = string.Empty };

        var cut = RenderDetail(new FakeHostLeaseClient(), lease, side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());

        Assert.Equal("Sakura Yoga Studio", cut.Find(".hld-hero-title").TextContent.Trim());
    }

    [Fact]
    public async Task Grantee_AcceptKey_SendsTheACTINGActorAndTheLeasesOwnTenant()
    {
        var signedIn = Guid.NewGuid();
        var lease = Item("Proposed") with { GranteeActorId = Guid.NewGuid() };
        var client = new FakeHostLeaseClient();
        HostLeaseDto? resolved = null;

        var cut = RenderDetail(client, lease, l => resolved = l, HostLeaseSide.Grantee, signedIn);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.True(client.AcceptCalled);
        Assert.Equal(signedIn, client.AnsweredBy?.Value);
        // Never the id printed on the row — any caller could forge that into a DTO.
        Assert.NotEqual(lease.GranteeActorId, client.AnsweredBy?.Value);
        // The lease's OWN tenant, not the reader's: a dependent teacher has none.
        Assert.Equal(lease.StudioTenantId, client.AnsweredTenantId?.Value);
        // The state READ BACK, never one inferred here.
        Assert.Equal("Active", resolved?.Status);
    }

    [Fact]
    public async Task Grantee_DeclineKey_Declines_AndRaisesOnResolvedWithTheReadBackRow()
    {
        var client = new FakeHostLeaseClient();
        HostLeaseDto? resolved = null;

        var cut = RenderDetail(client, Item("Proposed"), l => resolved = l, HostLeaseSide.Grantee, Guid.NewGuid());
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Label == "Decline").OnClick.InvokeAsync());

        Assert.True(client.DeclineCalled);
        Assert.Equal("Declined", resolved?.Status);
    }

    [Fact]
    public async Task Grantee_RefusedAnswer_ShowsTheDomainReason_AndReEnablesTheDock()
    {
        // host_lease.not_the_grantee is the refusal this side can actually provoke — the handler's own
        // check, not a comment. A refusal must stay retryable (#2487/#2492).
        var client = new FakeHostLeaseClient(refusal: "host_lease.not_the_grantee");

        var cut = RenderDetail(client, Item("Proposed"), side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.Single(cut.FindAll(".flow-inline-message-error"));
        Assert.True(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    // #5953 — the sheet takes the DTO plus the cell's captured clock, not either side's feed-item wrapper:
    // one lease is read by two cells whose row records differ, and a sheet typed on one could serve one side.
    private IRenderedComponent<HostLeaseDetail> RenderDetail(
        FakeHostLeaseClient client,
        HostLeaseDto? lease = null,
        Action<HostLeaseDto>? onResolved = null,
        HostLeaseSide side = HostLeaseSide.Landlord,
        Guid? granteeActorId = null)
    {
        Services.AddScoped<IHostLeaseClient>(_ => client);

        return Render<HostLeaseDetail>(p => p
            .Add(c => c.Lease, lease ?? Item("Proposed"))
            .Add(c => c.NowUtc, DateTimeOffset.UtcNow)
            .Add(c => c.StudioTenantId, TenantGuid)
            .Add(c => c.Side, side)
            .Add(c => c.GranteeActorId, granteeActorId)
            .Add(c => c.OnResolved, (HostLeaseDto l) => onResolved?.Invoke(l)));
    }

    private static HostLeaseDto Item(string status = "Proposed", long rateKopecks = 60000)
    {
        var now = DateTimeOffset.UtcNow;
        return new HostLeaseDto(
                Guid.NewGuid(), TenantGuid, StudioName: string.Empty, GranteeActorId: Guid.NewGuid(),
                GranteeDisplayName: "Марта Дорошенко", HallId: Guid.NewGuid(), HallName: "Great hall",
                EffectiveFromUtc: now.AddDays(1), EffectiveToUtc: now.AddDays(30),
                RateKopecks: rateKopecks, Status: status, ProposedAt: now,
                AcceptedAt: status == "Active" ? now : null,
                TerminatedAt: status is "Declined" or "Withdrawn" or "Ended" ? now : null,
                EndReasonCode: null);
    }

    private sealed class FakeHostLeaseClient(string? refusal = null) : IHostLeaseClient
    {
        public Task<int> CountProposedForStudioAsync(TenantId studioTenantId, CancellationToken ct) => Task.FromResult(0);

        public Task<int> CountProposedForGranteeAsync(PlatformActorId granteeActorId, CancellationToken ct) => Task.FromResult(0);

        public bool WithdrawCalled { get; private set; }

        public bool EndCalled { get; private set; }

        public TenantId? LastTenantId { get; private set; }

        public string? LastReasonCode { get; private set; }

        public Task<HostLeaseDto> WithdrawAsync(TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken)
        {
            WithdrawCalled = true;
            LastTenantId = studioTenantId;
            return Complete(id, "Withdrawn");
        }

        public Task<HostLeaseDto> EndAsync(TenantId studioTenantId, HostLeaseId id, string reasonCode, CancellationToken cancellationToken)
        {
            EndCalled = true;
            LastTenantId = studioTenantId;
            LastReasonCode = reasonCode;
            return Complete(id, "Ended", reasonCode);
        }

        private Task<HostLeaseDto> Complete(HostLeaseId id, string status, string? reasonCode = null)
        {
            if (refusal is not null)
                throw new InvalidOperationException(refusal);

            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(new HostLeaseDto(
                id.Value, TenantGuid, string.Empty, Guid.NewGuid(), "Марта Дорошенко", null, null,
                now.AddDays(1), now.AddDays(30), 60000, status, now, null, now, reasonCode));
        }

        public Task<IReadOnlyList<HostLeaseDto>> GetForStudioAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<HostLeaseDto>> GetForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<LeaseCandidate>> GetLeaseCandidatesAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task ProposeAsync(
            TenantId studioTenantId, PlatformActorId granteeActorId, Guid? hallId,
            DateTimeOffset effectiveFromUtc, DateTimeOffset effectiveToUtc, long rateKopecks,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #5953 — the grantee's two answers. Each records the ACTOR it was handed, because that is the
        // whole enforcement: the handler compares it against the row's GranteeActorId, so a sheet that
        // passed the row's own id would make every accept succeed and the consent direction a comment.
        public PlatformActorId? AnsweredBy { get; private set; }

        public TenantId? AnsweredTenantId { get; private set; }

        public bool AcceptCalled { get; private set; }

        public bool DeclineCalled { get; private set; }

        public Task<HostLeaseDto> AcceptAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
        {
            AcceptCalled = true;
            AnsweredBy = granteeActorId;
            AnsweredTenantId = studioTenantId;
            return Complete(id, "Active");
        }

        public Task<HostLeaseDto> DeclineAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
        {
            DeclineCalled = true;
            AnsweredBy = granteeActorId;
            AnsweredTenantId = studioTenantId;
            return Complete(id, "Declined");
        }
    }
}

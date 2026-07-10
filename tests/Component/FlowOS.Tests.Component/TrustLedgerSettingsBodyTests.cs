using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// TRC-TRUST-LEDGER-001 / #1893 — page-canon §5a/§8a: Довіра is shown as direction only, never a
// number, score, or star rating. Regression guard against the numeric leak (raw balance, per-role
// score, signed delta) the page previously rendered. Retargeted from TrustLedgerPage to
// TrustLedgerSettingsBody (#2323 — the standalone page is now a redirect into the settings ring).
public sealed class TrustLedgerSettingsBodyTests : FlowOSTestContext
{
    private readonly FakeTrustLedgerClient _client = new();

    public TrustLedgerSettingsBodyTests()
    {
        Services.AddSingleton<ITrustLedgerClient>(_client);
    }

    [Fact]
    public void Active_Ledger_Renders_Direction_Only_Never_A_Number()
    {
        var actorId = Guid.NewGuid();
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), actorId, 137m, 3);
        _client.Entries =
        [
            new TrustLedgerEntryDto(Guid.NewGuid(), "SessionCompleted", 88m,
                new DateTimeOffset(2026, 3, 10, 9, 0, 0, TimeSpan.Zero)),
            new TrustLedgerEntryDto(Guid.NewGuid(), "BookingMadeOnTime", 0m,
                new DateTimeOffset(2026, 3, 11, 9, 0, 0, TimeSpan.Zero)),
        ];
        _client.Breakdown =
        [
            new RoleTrustBreakdown(ActRole.Teacher, TrustEdgeKind.Knowledge, 99m, 2),
        ];

        var cut = RenderBody(actorId);

        cut.WaitForAssertion(() =>
        {
            // The invariant itself (§5a/§8a): no Довіра magnitude — balance (137), per-role score (99),
            // or delta (88) — may reach the visible text, regardless of markup. TextContent (not Markup)
            // excludes class names/attributes, so this asserts what the user actually sees, not the
            // scaffolding. The body has no single wrapping element (unlike the retired page's .tl-shell),
            // so concatenate every top-level node's TextContent instead of Find()-ing one container.
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.DoesNotContain("137", visible);
            Assert.DoesNotContain("99", visible);
            Assert.DoesNotContain("88", visible);

            // Direction is rendered instead: Strengthened for positive acts, No change for a zero-delta.
            Assert.Contains("Strengthened", visible);
            Assert.Contains("No change", visible);

            // …and the numeric-carrying elements the bug used are structurally gone.
            Assert.DoesNotContain("tl-entry-delta", cut.Markup);     // the +N signed delta per act
            Assert.DoesNotContain("tl-breakdown-trust", cut.Markup); // the per-role numeric score
            Assert.Contains("tl-direction--lg", cut.Markup);         // aggregate direction in the summary
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(Guid actorId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Teacher"),
            new Claim("platform_actor_id", actorId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<TrustLedgerSettingsBody>());
    }

    private sealed class FakeTrustLedgerClient : ITrustLedgerClient
    {
        public TrustLedgerSummaryDto? Ledger { get; set; }
        public IReadOnlyList<TrustLedgerEntryDto> Entries { get; set; } = [];
        public IReadOnlyList<RoleTrustBreakdown> Breakdown { get; set; } = [];

        public Task<TrustLedgerSummaryDto?> GetOwnLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Ledger);

        public Task<TrustLedgerSummaryDto> OpenLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Ledger!);

        public Task<IReadOnlyList<TrustLedgerEntryDto>> GetOwnEntriesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Entries);

        public Task<IReadOnlyList<RoleTrustBreakdown>> GetTrustByRoleAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Breakdown);
    }
}

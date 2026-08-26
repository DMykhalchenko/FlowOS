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
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), actorId, 137m, 3, 137m);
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

    // DEC-079 / #4030 — a ledger carrying debt. Before the fix this rendered «No change» with an
    // explanatory line nowhere on the page: the summary read the FLOORED Balance, so DirectionOf could
    // not return Weakened from it, and the per-role row was clamped to 0 for the same reason — three
    // weakening acts showed as «No change · 3 acts», the count moving while the direction could not.
    // The §5a/§8a rule is unchanged and re-asserted here: the state is named in words, never as a size.
    [Fact]
    public void Below_Floor_Ledger_Reads_Weakened_And_Explains_Itself_Without_A_Number()
    {
        var actorId = Guid.NewGuid();
        // The debt magnitude (7) is deliberately DIFFERENT from the act count (3): with both at 3 the
        // "no number" assertion below could not fail, since "3" is on the page legitimately as the count.
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), actorId, 0m, 3, -7m);
        _client.Breakdown =
        [
            new RoleTrustBreakdown(ActRole.Teacher, TrustEdgeKind.Knowledge, -7m, 3),
        ];

        var cut = RenderBody(actorId);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));

            // Both the summary and the per-role row now reach Weakened — neither could before. Counted
            // on the CSS modifier, not the copy: the hint text contains the word "weakened" too, so a
            // copy edit would otherwise break this for a reason unrelated to the invariant.
            Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(cut.Markup, "tl-direction--weakened").Count);
            Assert.DoesNotContain("No change", visible);

            // The carry is explained, so five kept acts moving nothing is no longer unaccountable.
            Assert.Contains("rests at its floor", visible);

            // …and still no magnitude: the debt (7, signed or not) never reaches the page — only the
            // act count does. Covers a plain "-7", a raw "7", and a U+2212 minus.
            Assert.DoesNotContain("7", visible);
        });
    }

    // #4499 — the summary plate carried an inner divider between its two cells, which component-canon
    // §0.2 forbids by name ("no divider frames, no inner borders"). Structural guard against it coming
    // back, the same shape as the numeric-leak guards above.
    [Fact]
    public void Summary_Renders_With_No_Inner_Divider_Element()
    {
        var actorId = Guid.NewGuid();
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), actorId, 137m, 3, 137m);
        _client.Entries =
        [
            new TrustLedgerEntryDto(Guid.NewGuid(), "SessionCompleted", 88m,
                new DateTimeOffset(2026, 3, 10, 9, 0, 0, TimeSpan.Zero)),
        ];

        var cut = RenderBody(actorId);

        cut.WaitForAssertion(() => Assert.DoesNotContain("tl-summary-divider", cut.Markup));
    }

    // #4498 — FormatActType used to regex-humanise the raw PascalCase enum name ("AttendanceConfirmed"
    // -> "Attendance Confirmed"), which is English regardless of locale since there was no resource key
    // per act type. Asserting the localized value ("Attendance confirmed", lower-case "c") rather than
    // the old regex form ("Attendance Confirmed") is what actually distinguishes the fix from the bug.
    [Fact]
    public void ActHistory_RendersTheLocalizedActTypeName_NotTheRawEnumName()
    {
        var actorId = Guid.NewGuid();
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), actorId, 1m, 1, 1m);
        _client.Entries =
        [
            new TrustLedgerEntryDto(Guid.NewGuid(), "AttendanceConfirmed", 1m,
                new DateTimeOffset(2026, 3, 10, 9, 0, 0, TimeSpan.Zero)),
        ];

        var cut = RenderBody(actorId);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Attendance confirmed", visible);
            Assert.DoesNotContain("Attendance Confirmed", visible);
        });
    }

    // #4498 — a single fixed resource string ("acts") followed every count, so English also read "1
    // acts". Asserting the singular form distinguishes the fix; the fixed string alone would still pass
    // a "contains 1 act" check since "act" is a substring of "acts", so this checks the exact phrase.
    [Fact]
    public void ByRoleBreakdown_UsesSingularActForACountOfOne()
    {
        var actorId = Guid.NewGuid();
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), actorId, 1m, 1, 1m);
        _client.Breakdown =
        [
            new RoleTrustBreakdown(ActRole.Teacher, TrustEdgeKind.Knowledge, 1m, 1),
        ];

        var cut = RenderBody(actorId);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("1 act", visible);
            Assert.DoesNotContain("1 acts", visible);
        });
    }

    // #4498 — the "acts recorded" summary label was a single fixed string too, so a ledger with one
    // entry read "1 Acts recorded". The label must agree in number with the count above it.
    [Fact]
    public void SummaryLabel_UsesSingularActRecordedForACountOfOne()
    {
        var actorId = Guid.NewGuid();
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), actorId, 1m, 1, 1m);

        var cut = RenderBody(actorId);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Act recorded", visible);
            Assert.DoesNotContain("Acts recorded", visible);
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

        public Task<IReadOnlyList<TrustLedgerEntryDto>> GetSharedEdgeAsync(PlatformActorId viewer, PlatformActorId counterpart, CancellationToken cancellationToken)
            => Task.FromResult(Entries);
    }
}

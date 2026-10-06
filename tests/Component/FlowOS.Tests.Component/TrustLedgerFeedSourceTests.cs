using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// TRC-TRUST-LEDGER-001 / #1893 — page-canon §5a/§8a: Довіра is shown as direction only, never a number,
// score, or star rating. These are the guards the settings body carried (#2323), retargeted to the private
// «Довіра» cell that replaced it (#6948): the invariant lives in the rows' visible text now, so that is what
// is asserted — class names and markup excluded, exactly what the person reads.
public sealed class TrustLedgerFeedSourceTests : FlowOSTestContext
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private readonly FakeTrustLedgerClient _client = new();

    private TrustLedgerFeedSource Source() =>
        new(_client, Services.GetRequiredService<IStringLocalizer<AdminResource>>());

    // Everything a row can put in front of the person: title, eyebrow, detail line, status word.
    private static string Visible(IEnumerable<IEventFeedItem> rows) =>
        string.Join(" | ", rows.SelectMany(r => new[] { r.Title, r.StudioName, r.Location, r.StatusSuffix }));

    [Fact]
    public async Task Summary_Renders_Direction_Only_Never_A_Number()
    {
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), Actor.Value, 137m, 3, 137m);
        _client.Breakdown = [new RoleTrustBreakdown(ActRole.Teacher, TrustEdgeKind.Knowledge, 99m, 2)];

        var rows = await Source().GetSummaryAsync(Actor, CancellationToken.None);

        var visible = Visible(rows);
        Assert.DoesNotContain("137", visible);
        Assert.DoesNotContain("99", visible);
        Assert.Contains("Strengthened", visible);
        Assert.Equal(2, rows.Count);
        Assert.True(((TrustSummaryFeedItem)rows[0]).IsOverall);
    }

    [Fact]
    public async Task History_Renders_Direction_Only_Never_The_Delta()
    {
        _client.Entries =
        [
            new TrustLedgerEntryDto(Guid.NewGuid(), "SessionCompleted", 88m, At(10)),
            new TrustLedgerEntryDto(Guid.NewGuid(), "BookingMadeOnTime", 0m, At(11)),
        ];

        var rows = await Source().GetHistoryAsync(Actor, At(1), At(28), CancellationToken.None);

        var visible = Visible(rows);
        Assert.DoesNotContain("88", visible);
        Assert.Contains("Strengthened", visible);
        Assert.Contains("No change", visible);
    }

    // DEC-079 / #4030 — a ledger carrying debt. The summary used to read the FLOORED balance, so Weakened
    // was unreachable and three weakening acts showed as «No change · 3 acts». The state is named in words,
    // never as a size.
    [Fact]
    public async Task Below_Floor_Ledger_Reads_Weakened_Without_A_Number()
    {
        // The debt magnitude (7) deliberately differs from the act count (3): with both at 3 the "no
        // number" assertion could not fail, since "3" is on the page legitimately as the count.
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), Actor.Value, 0m, 3, -7m);
        _client.Breakdown = [new RoleTrustBreakdown(ActRole.Teacher, TrustEdgeKind.Knowledge, -7m, 3)];

        var rows = await Source().GetSummaryAsync(Actor, CancellationToken.None);

        Assert.All(rows.Cast<TrustSummaryFeedItem>(), r => Assert.Equal(TrustDirection.Weakened, r.Direction));
        var visible = Visible(rows);
        Assert.DoesNotContain("No change", visible);
        Assert.DoesNotContain("7", visible);
    }

    [Fact]
    public async Task Overall_Falls_Back_To_The_Balance_When_No_Signed_Sum_Was_Supplied()
    {
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), Actor.Value, 4m, 2, null);

        var rows = await Source().GetSummaryAsync(Actor, CancellationToken.None);

        Assert.Equal(TrustDirection.Strengthened, ((TrustSummaryFeedItem)rows[0]).Direction);
    }

    // #4498 — the act type is a localized resource key, not a regex-humanised enum name.
    [Fact]
    public async Task History_Renders_The_Localized_Act_Type_Not_The_Raw_Enum_Name()
    {
        _client.Entries = [new TrustLedgerEntryDto(Guid.NewGuid(), "AttendanceConfirmed", 1m, At(10))];

        var rows = await Source().GetHistoryAsync(Actor, At(1), At(28), CancellationToken.None);

        var visible = Visible(rows);
        Assert.Contains("Attendance confirmed", visible);
        Assert.DoesNotContain("Attendance Confirmed", visible);
    }

    // #4498 — a single fixed string followed every count ("1 acts"). The label agrees in number.
    [Fact]
    public async Task Act_Counts_Use_The_Singular_For_One()
    {
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), Actor.Value, 1m, 1, 1m);
        _client.Breakdown = [new RoleTrustBreakdown(ActRole.Teacher, TrustEdgeKind.Knowledge, 1m, 1)];

        var rows = await Source().GetSummaryAsync(Actor, CancellationToken.None);

        var visible = Visible(rows);
        Assert.Contains("1 act", visible);
        Assert.DoesNotContain("1 acts", visible);
    }

    [Fact]
    public async Task History_Is_Newest_First_And_Bounded_By_The_Window()
    {
        var older = new TrustLedgerEntryDto(Guid.NewGuid(), "SessionCompleted", 1m, At(5));
        var newer = new TrustLedgerEntryDto(Guid.NewGuid(), "SessionCompleted", 1m, At(20));
        var outside = new TrustLedgerEntryDto(Guid.NewGuid(), "SessionCompleted", 1m, At(28));
        _client.Entries = [older, newer, outside];

        var rows = await Source().GetHistoryAsync(Actor, At(1), At(28), CancellationToken.None);

        Assert.Equal([newer.Id, older.Id], rows.Select(r => r.Id));
    }

    [Fact]
    public async Task No_Ledger_Yields_No_Rows_So_The_Cell_Offers_The_Opt_In()
    {
        _client.Ledger = null;

        Assert.Empty(await Source().GetSummaryAsync(Actor, CancellationToken.None));
    }

    [Fact]
    public async Task Summary_Rows_Are_Timeless_And_History_Rows_Are_Dated()
    {
        _client.Ledger = new TrustLedgerSummaryDto(Guid.NewGuid(), Actor.Value, 1m, 1, 1m);
        _client.Entries = [new TrustLedgerEntryDto(Guid.NewGuid(), "SessionCompleted", 1m, At(10))];

        var summary = await Source().GetSummaryAsync(Actor, CancellationToken.None);
        var history = await Source().GetHistoryAsync(Actor, At(1), At(28), CancellationToken.None);

        Assert.All(summary, r => Assert.False(r.HasTime));
        Assert.All(history, r => Assert.True(r.HasTime));
    }

    private static DateTimeOffset At(int day) => new(2026, 3, day, 9, 0, 0, TimeSpan.Zero);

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

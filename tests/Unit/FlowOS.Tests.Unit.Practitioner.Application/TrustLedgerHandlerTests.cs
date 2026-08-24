using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Trust;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class TrustLedgerHandlerTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly TrustSubjectRef Signaller = TrustSubjectRef.From(PlatformActorId.New());
    private static readonly TrustSubjectRef Other = TrustSubjectRef.From(PlatformActorId.New());

    private static readonly ITrustWeightConfig Weights = JsonTrustWeightConfig.FromJson(
        // KnowledgeWeakened is priced −1 here because DEC-078 prices it −1 in the real
        // config/trust/weights.neutral-v1.json. NoShow stays absent on purpose — it is the act the
        // weight_not_configured_for_act test below relies on, and DEC-078 leaves it deliberately unpriced.
        """{ "weightVersion": "neutral-v1", "multiplier": 1.0, "baseDelta": { "SessionCompleted": 1, "AttendanceConfirmed": 1, "KnowledgeWeakened": -1 } }""");
    private static readonly WeightConfigVersion Version = new("neutral-v1");

    private static AppendActEntryCommand Append(TrustActType actType) =>
        new(Actor, actType, Signaller, [Signaller, Other], Version);

    [Fact]
    public async Task OpenTrustLedger_CreatesFreshLedger_WithZeroBalance()
    {
        var repo = new FakeTrustLedgerRepository();

        var dto = await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        Assert.Equal(0m, dto.Balance);
        Assert.Equal(0, dto.EntryCount);
        Assert.True(repo.SaveChangesCalled);
    }

    [Fact]
    public async Task OpenTrustLedger_WhenAlreadyExists_Throws()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OpenTrustLedgerHandler(repo)
                .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None));

        Assert.Equal("trust.ledger_already_exists", ex.Message);
    }

    // Handler resolves base_delta from config and forces neutral M = 1.0:
    // EffectiveDelta = max(0, base_delta(SessionCompleted=+1) × 1.0) = 1.
    [Fact]
    public async Task AppendActEntry_ResolvesConfigDelta_AndForcesNeutralMultiplier()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var result = await new AppendActEntryHandler(repo, Weights)
            .HandleAsync(Append(TrustActType.SessionCompleted), CancellationToken.None);

        Assert.Equal(1m, result.Balance);
        Assert.Equal(1, result.EntryCount);
    }

    // M6 — Neutral() is the source of truth; the config's multiplier is ignored even if non-neutral.
    [Fact]
    public async Task AppendActEntry_ForcesNeutralMultiplier_EvenIfConfigAssertsOtherwise()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var nonNeutralConfig = JsonTrustWeightConfig.FromJson(
            """{ "weightVersion": "neutral-v1", "multiplier": 5.0, "baseDelta": { "SessionCompleted": 1 } }""");

        var result = await new AppendActEntryHandler(repo, nonNeutralConfig)
            .HandleAsync(Append(TrustActType.SessionCompleted), CancellationToken.None);

        Assert.Equal(1m, result.Balance);
    }

    [Fact]
    public async Task AppendActEntry_WhenLedgerNotFound_Throws()
    {
        var repo = new FakeTrustLedgerRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AppendActEntryHandler(repo, Weights)
                .HandleAsync(Append(TrustActType.SessionCompleted), CancellationToken.None));

        Assert.Equal("trust.ledger_not_found", ex.Message);
    }

    // NoShow is a breach act — not priced in the neutral phase, so it has no configured base delta.
    [Fact]
    public async Task AppendActEntry_WhenActTypeNotConfigured_Throws()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AppendActEntryHandler(repo, Weights)
                .HandleAsync(Append(TrustActType.NoShow), CancellationToken.None));

        Assert.Equal("trust.weight_not_configured_for_act", ex.Message);
    }

    [Fact]
    public async Task GetTrustLedger_ReturnsNullForUnknownActor()
    {
        var repo = new FakeTrustLedgerRepository();

        var result = await new GetTrustLedgerHandler(repo)
            .HandleAsync(new GetTrustLedgerQuery(PlatformActorId.New()), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetTrustLedger_ReturnsSummary_AfterAct()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        await new AppendActEntryHandler(repo, Weights)
            .HandleAsync(Append(TrustActType.AttendanceConfirmed), CancellationToken.None);

        var summary = await new GetTrustLedgerHandler(repo)
            .HandleAsync(new GetTrustLedgerQuery(Actor), CancellationToken.None);

        Assert.NotNull(summary);
        Assert.Equal(1m, summary.Balance);
        Assert.Equal(1, summary.EntryCount);
    }

    // DEC-079 / #4030 — the mapping itself, which nothing asserted: every other test for this fix works
    // on the aggregate directly or hand-builds the DTO, so swapping `ledger.SignedSum` for
    // `ledger.Balance` in TrustLedgerSummaryDto reverted the entire user-visible half (summary reads
    // Neutral, hint never renders) with the whole suite green. Below the floor the two values DIFFER,
    // which is the only condition under which this test can tell them apart.
    [Fact]
    public async Task GetTrustLedger_OwnerView_BelowFloor_CarriesSignedSumDistinctFromBalance()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        for (var i = 0; i < 3; i++)
            await new AppendActEntryHandler(repo, Weights)
                .HandleAsync(Append(TrustActType.KnowledgeWeakened), CancellationToken.None);

        var summary = await new GetTrustLedgerHandler(repo)
            .HandleAsync(new GetTrustLedgerQuery(Actor, IncludeOwnerView: true), CancellationToken.None);

        Assert.NotNull(summary);
        Assert.Equal(0m, summary.Balance);
        Assert.Equal(-3m, summary.SignedSum);
    }

    // Invariant 7 — the same ledger read WITHOUT the owner view carries no signed total at all. This is
    // the reflection flow's path: it resolves the SUBJECT's ledger from the signalling student's
    // circuit, so a populated SignedSum here would put a teacher's debt inside a student's request.
    [Fact]
    public async Task GetTrustLedger_WithoutOwnerView_WithholdsSignedSum()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        await new AppendActEntryHandler(repo, Weights)
            .HandleAsync(Append(TrustActType.KnowledgeWeakened), CancellationToken.None);

        var summary = await new GetTrustLedgerHandler(repo)
            .HandleAsync(new GetTrustLedgerQuery(Actor), CancellationToken.None);

        Assert.NotNull(summary);
        Assert.Null(summary.SignedSum);
    }

    [Fact]
    public async Task AppendActEntry_SignallerNotInSubjects_Throws()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var outsider = TrustSubjectRef.From(PlatformActorId.New());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AppendActEntryHandler(repo, Weights)
                .HandleAsync(new AppendActEntryCommand(
                    Actor, TrustActType.SessionCompleted, outsider, [Signaller, Other], Version),
                    CancellationToken.None));

        Assert.Equal("trust.signaller_must_be_participant", ex.Message);
    }

    [Fact]
    public async Task AppendActEntry_SingleSubject_Throws()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AppendActEntryHandler(repo, Weights)
                .HandleAsync(new AppendActEntryCommand(
                    Actor, TrustActType.SessionCompleted, Signaller, [Signaller], Version),
                    CancellationToken.None));

        Assert.Equal("trust.shared_act_requires_two_participants", ex.Message);
    }

    // DEC-041 §7 (#452) — GetTrustByRole groups the ONE ledger by (role, edge-kind); untagged
    // entries are excluded; the ledger is never split.
    [Fact]
    public async Task GetTrustByRole_GroupsEntriesByRoleAndEdgeKind()
    {
        var ledger = TrustLedger.Open(Actor);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(2m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], Version, role: ActRole.Teacher, edgeKind: TrustEdgeKind.Knowledge);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(3m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], Version, role: ActRole.Teacher, edgeKind: TrustEdgeKind.Knowledge);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(5m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], Version, role: ActRole.Student, edgeKind: TrustEdgeKind.Space);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(9m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], Version); // untagged — excluded from the projection

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var result = await new GetTrustByRoleHandler(repo)
            .HandleAsync(new GetTrustByRoleQuery(Actor), CancellationToken.None);

        Assert.Equal(2, result.Count);
        var teacher = Assert.Single(result, b => b.Role == ActRole.Teacher);
        Assert.Equal(TrustEdgeKind.Knowledge, teacher.EdgeKind);
        Assert.Equal(5m, teacher.Trust);
        Assert.Equal(2, teacher.ActCount);
        var student = Assert.Single(result, b => b.Role == ActRole.Student);
        Assert.Equal(TrustEdgeKind.Space, student.EdgeKind);
        Assert.Equal(5m, student.Trust);
        Assert.Equal(1, student.ActCount);
    }

    [Fact]
    public async Task GetTrustByRole_NoLedger_ReturnsEmpty()
    {
        var result = await new GetTrustByRoleHandler(new FakeTrustLedgerRepository())
            .HandleAsync(new GetTrustByRoleQuery(Actor), CancellationToken.None);

        Assert.Empty(result);
    }

    // DEC-079 / #4030 — the per-role projection sums SIGNED; it does not floor. This is the test whose
    // absence let the clamp stand: the case below it only ever drove a group from 10 to 7, never past
    // zero, so the clamp was an empty guard that read as protection. Flooring here made Weakened
    // structurally unreachable on the surface — DirectionOf cannot return it for an input clamped to 0
    // first, so this group rendered «Neutral · 3 acts»: the act count moved, the direction could not.
    // §5's floor is on Довіра (the one public number), and this projection is self-only (DEC-035/041).
    [Fact]
    public async Task GetTrustByRole_AllWeakenedGroup_ReturnsNegativeSumSoDirectionCanReadWeakened()
    {
        var ledger = TrustLedger.Open(Actor);
        for (var i = 0; i < 3; i++)
            ledger.AppendActEntry(TrustActType.KnowledgeWeakened, new TrustDelta(-1m), TrustMultiplier.Neutral(),
                Signaller, [Signaller, Other], Version, role: ActRole.Teacher, edgeKind: TrustEdgeKind.Knowledge);

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var result = await new GetTrustByRoleHandler(repo)
            .HandleAsync(new GetTrustByRoleQuery(Actor), CancellationToken.None);

        var teacher = Assert.Single(result, b => b.Role == ActRole.Teacher);
        Assert.Equal(-3m, teacher.Trust);
        Assert.Equal(3, teacher.ActCount);
    }

    // §5 — a negative entry reduces its group's trust in full (not a per-entry floor, which would hide
    // the negative entry's effect entirely). Positive-ending case; the below-zero case is above.
    [Fact]
    public async Task GetTrustByRole_NegativeEntrySmallerThanGroupBalance_ReducesGroupTrust()
    {
        var ledger = TrustLedger.Open(Actor);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(10m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], Version, role: ActRole.Teacher, edgeKind: TrustEdgeKind.Knowledge);
        ledger.AppendActEntry(TrustActType.KnowledgeWeakened, new TrustDelta(-3m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], Version, role: ActRole.Teacher, edgeKind: TrustEdgeKind.Knowledge);

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var result = await new GetTrustByRoleHandler(repo)
            .HandleAsync(new GetTrustByRoleQuery(Actor), CancellationToken.None);

        var teacher = Assert.Single(result, b => b.Role == ActRole.Teacher);
        Assert.Equal(7m, teacher.Trust);
    }

    // DEC-089 — self-service export. No ledger yet → no export, same null-propagation as GetTrustLedger.
    [Fact]
    public async Task ExportTrustHistory_NoLedger_ReturnsNull()
    {
        var result = await new ExportTrustHistoryHandler(new FakeTrustLedgerRepository())
            .HandleAsync(new ExportTrustHistoryQuery(Actor), CancellationToken.None);

        Assert.Null(result);
    }

    // DEC-089 — the rollup shape: entryCount/signedSum/balance plus byActType/byWeightVersion, never
    // raw entries (there is no field on TrustHistoryExportDto a raw entry could occupy).
    [Fact]
    public async Task ExportTrustHistory_AggregatesByActTypeAndWeightVersion_NeverRawEntries()
    {
        var ledger = TrustLedger.Open(Actor);
        var v1 = new WeightConfigVersion("neutral-v1");
        var v2 = new WeightConfigVersion("neutral-v2");
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(2m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], v1);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(3m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], v1);
        ledger.AppendActEntry(TrustActType.KnowledgeWeakened, new TrustDelta(-1m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], v2);

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var export = await new ExportTrustHistoryHandler(repo)
            .HandleAsync(new ExportTrustHistoryQuery(Actor), CancellationToken.None);

        Assert.NotNull(export);
        Assert.Equal(3, export.EntryCount);
        Assert.Equal(4m, export.SignedSum);
        Assert.Equal(4m, export.Balance);

        var sessionCompleted = Assert.Single(export.ByActType, r => r.Key == nameof(TrustActType.SessionCompleted));
        Assert.Equal(5m, sessionCompleted.Trust);
        Assert.Equal(2, sessionCompleted.ActCount);
        var weakened = Assert.Single(export.ByActType, r => r.Key == nameof(TrustActType.KnowledgeWeakened));
        Assert.Equal(-1m, weakened.Trust);
        Assert.Equal(1, weakened.ActCount);

        var v1Rollup = Assert.Single(export.ByWeightVersion, r => r.Key == "neutral-v1");
        Assert.Equal(5m, v1Rollup.Trust);
        var v2Rollup = Assert.Single(export.ByWeightVersion, r => r.Key == "neutral-v2");
        Assert.Equal(-1m, v2Rollup.Trust);
    }

    // DEC-050/DEC-089 — untagged entries (no DisciplineName) are excluded from ByDiscipline, same
    // exclusion shape as GetTrustByRole's role filter.
    [Fact]
    public async Task ExportTrustHistory_DisciplineRollup_ExcludesUntaggedEntries()
    {
        var ledger = TrustLedger.Open(Actor);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(2m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], Version, disciplineName: "Qigong");
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(9m), TrustMultiplier.Neutral(),
            Signaller, [Signaller, Other], Version); // untagged — excluded

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var export = await new ExportTrustHistoryHandler(repo)
            .HandleAsync(new ExportTrustHistoryQuery(Actor), CancellationToken.None);

        Assert.NotNull(export);
        var qigong = Assert.Single(export.ByDiscipline);
        Assert.Equal("Qigong", qigong.Key);
        Assert.Equal(2m, qigong.Trust);
    }

    // DEC-089 Open Q1 — ActorRef is the opaque TrustSubjectRef value, not the raw PlatformActorId,
    // so the export format tolerates a future derived-pseudonym scheme without a breaking change.
    [Fact]
    public async Task ExportTrustHistory_ActorRefIsTheOpaqueTrustSubjectRef()
    {
        var ledger = TrustLedger.Open(Actor);
        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var export = await new ExportTrustHistoryHandler(repo)
            .HandleAsync(new ExportTrustHistoryQuery(Actor), CancellationToken.None);

        Assert.NotNull(export);
        Assert.Equal(TrustSubjectRef.From(Actor).Opaque, export.ActorRef);
    }
}

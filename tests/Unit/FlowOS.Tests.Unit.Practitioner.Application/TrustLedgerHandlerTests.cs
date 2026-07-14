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
        """{ "weightVersion": "neutral-v1", "multiplier": 1.0, "baseDelta": { "SessionCompleted": 1, "AttendanceConfirmed": 1 } }""");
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

    // §5 — the per-role projection floors at zero on its OWN group aggregate, same rule as the
    // ledger's overall Balance (not a per-entry floor, which would hide a negative entry's effect).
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
}

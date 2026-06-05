using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class TrustLedgerHandlerTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly PlatformActorId Signaller = PlatformActorId.New();
    private static readonly TrustActWeights Weights = TrustActWeights.Placeholder();

    [Fact]
    public async Task OpenTrustLedger_CreatesFreshLedger_WithZeroBalance()
    {
        var repo = new FakeTrustLedgerRepository();

        var dto = await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        Assert.Equal(0m, dto.Balance);
        Assert.Equal("Намір", dto.CurrentMilestone);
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

    [Fact]
    public async Task RecordAct_IncreasesBalance()
    {
        var repo = new FakeTrustLedgerRepository();
        var openDto = await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var participants = new List<PlatformActorId> { Actor, Signaller };
        var result = await new RecordActHandler(repo)
            .HandleAsync(new RecordActCommand(
                Actor, TrustActType.SessionCompleted, 10m, 1m,
                Signaller, participants, Weights),
                CancellationToken.None);

        Assert.Equal(10m, result.Balance);
        Assert.Equal(1, result.EntryCount);
    }

    [Fact]
    public async Task RecordAct_WhenLedgerNotFound_Throws()
    {
        var repo = new FakeTrustLedgerRepository();
        var participants = new List<PlatformActorId> { Actor, Signaller };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RecordActHandler(repo)
                .HandleAsync(new RecordActCommand(
                    Actor, TrustActType.SessionCompleted, 10m, 1m,
                    Signaller, participants, Weights),
                    CancellationToken.None));

        Assert.Equal("trust.ledger_not_found", ex.Message);
    }

    [Fact]
    public async Task RecordAct_MilestoneReached_ReturnsUpdatedMilestone()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var participants = new List<PlatformActorId> { Actor, Signaller };

        // Учень threshold = 10 in Placeholder weights
        var result = await new RecordActHandler(repo)
            .HandleAsync(new RecordActCommand(
                Actor, TrustActType.SessionCompleted, 10m, 1m,
                Signaller, participants, Weights),
                CancellationToken.None);

        Assert.Equal("Учень", result.CurrentMilestone);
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

        var participants = new List<PlatformActorId> { Actor, Signaller };
        await new RecordActHandler(repo)
            .HandleAsync(new RecordActCommand(
                Actor, TrustActType.AttendanceConfirmed, 5m, 1m,
                Signaller, participants, Weights),
                CancellationToken.None);

        var summary = await new GetTrustLedgerHandler(repo)
            .HandleAsync(new GetTrustLedgerQuery(Actor), CancellationToken.None);

        Assert.NotNull(summary);
        Assert.Equal(5m, summary.Balance);
        Assert.Equal(1, summary.EntryCount);
    }

    [Fact]
    public async Task RecordAct_SignallerNotInParticipants_Throws()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var outsider = PlatformActorId.New();
        var participants = new List<PlatformActorId> { Actor, Signaller };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RecordActHandler(repo)
                .HandleAsync(new RecordActCommand(
                    Actor, TrustActType.SessionCompleted, 10m, 1m,
                    outsider, participants, Weights),
                    CancellationToken.None));

        Assert.Equal("trust.signaller_must_be_participant", ex.Message);
    }

    [Fact]
    public async Task RecordAct_SingleParticipant_Throws()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var participants = new List<PlatformActorId> { Actor };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RecordActHandler(repo)
                .HandleAsync(new RecordActCommand(
                    Actor, TrustActType.SessionCompleted, 10m, 1m,
                    Actor, participants, Weights),
                    CancellationToken.None));

        Assert.Equal("trust.shared_act_requires_two_participants", ex.Message);
    }

    [Fact]
    public async Task RecordAct_ZeroMultiplier_Throws()
    {
        var repo = new FakeTrustLedgerRepository();
        await new OpenTrustLedgerHandler(repo)
            .HandleAsync(new OpenTrustLedgerCommand(Actor), CancellationToken.None);

        var participants = new List<PlatformActorId> { Actor, Signaller };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RecordActHandler(repo)
                .HandleAsync(new RecordActCommand(
                    Actor, TrustActType.SessionCompleted, 10m, 0m,
                    Signaller, participants, Weights),
                    CancellationToken.None));

        Assert.Equal("trust.multiplier_cannot_be_zero", ex.Message);
    }
}

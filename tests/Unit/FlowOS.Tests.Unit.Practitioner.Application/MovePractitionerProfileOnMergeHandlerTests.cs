// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #6090, DEC-137 §4/§6 — this module's step of the orchestrated account merge: move the retired
// account's practitioner profile onto the survivor when the survivor has none, refuse (never
// silently pick a winner) when both hold one, and re-run safely on a redelivery.
public sealed class MovePractitionerProfileOnMergeHandlerTests
{
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();

    [Fact]
    public async Task Handle_NeitherAccountHasAProfile_IsANoOp()
    {
        var repository = new FakePractitionerProfileRepository();
        var handler = new MovePractitionerProfileOnMergeHandler(repository);

        await handler.HandleAsync(
            new MovePractitionerProfileOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.False(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task Handle_OnlyTheRetiredAccountHasAProfile_MovesItToTheSurvivor()
    {
        var repository = new FakePractitionerProfileRepository();
        var retired = PractitionerProfile.Create(PlatformActorId.From(RetiredAccountId), "Retired Practitioner");
        await repository.AddAsync(retired, CancellationToken.None);
        var handler = new MovePractitionerProfileOnMergeHandler(repository);

        await handler.HandleAsync(
            new MovePractitionerProfileOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        var moved = await repository.FindByActorAsync(PlatformActorId.From(SurvivorAccountId), CancellationToken.None);
        Assert.NotNull(moved);
        Assert.Equal(retired.Id, moved!.Id);
        Assert.Null(await repository.FindByActorAsync(PlatformActorId.From(RetiredAccountId), CancellationToken.None));
        Assert.True(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task Handle_OnlyTheSurvivorAccountHasAProfile_IsANoOp()
    {
        var repository = new FakePractitionerProfileRepository();
        var survivor = PractitionerProfile.Create(PlatformActorId.From(SurvivorAccountId), "Survivor Practitioner");
        await repository.AddAsync(survivor, CancellationToken.None);
        var handler = new MovePractitionerProfileOnMergeHandler(repository);

        await handler.HandleAsync(
            new MovePractitionerProfileOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.False(repository.SaveChangesCalled);
        Assert.Equal(survivor.Id,
            (await repository.FindByActorAsync(PlatformActorId.From(SurvivorAccountId), CancellationToken.None))!.Id);
    }

    [Fact]
    public async Task Handle_BothAccountsHaveAProfile_ReportsAConflict_NeverPicksAWinner()
    {
        var repository = new FakePractitionerProfileRepository();
        var survivor = PractitionerProfile.Create(PlatformActorId.From(SurvivorAccountId), "Survivor Practitioner");
        var retired = PractitionerProfile.Create(PlatformActorId.From(RetiredAccountId), "Retired Practitioner");
        await repository.AddAsync(survivor, CancellationToken.None);
        await repository.AddAsync(retired, CancellationToken.None);
        var handler = new MovePractitionerProfileOnMergeHandler(repository);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new MovePractitionerProfileOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None));

        Assert.Equal("practitioner.profile_conflict_on_merge", ex.Message);
        Assert.False(repository.SaveChangesCalled);
        // Neither profile was touched — the retired one is still where it was, not silently merged.
        Assert.Equal(retired.Id,
            (await repository.FindByActorAsync(PlatformActorId.From(RetiredAccountId), CancellationToken.None))!.Id);
    }

    // DEC-137 §6: a merge step must be safe to run twice. Once moved, a redelivery finds nothing left
    // under the retired actor id and no-ops — the same idempotency shape as the Telegram binding step.
    [Fact]
    public async Task Handle_CalledTwice_IsIdempotent()
    {
        var repository = new FakePractitionerProfileRepository();
        var retired = PractitionerProfile.Create(PlatformActorId.From(RetiredAccountId), "Retired Practitioner");
        await repository.AddAsync(retired, CancellationToken.None);
        var handler = new MovePractitionerProfileOnMergeHandler(repository);
        var command = new MovePractitionerProfileOnMergeCommand(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        var moved = await repository.FindByActorAsync(PlatformActorId.From(SurvivorAccountId), CancellationToken.None);
        Assert.NotNull(moved);
        Assert.Equal(retired.Id, moved!.Id);
    }
}

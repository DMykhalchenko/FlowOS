// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #6957 / DEC-165 — the teacher's default class format and room link, and its Pro gate: only a change INTO
// an Online format or a link needs Pro; clearing, InPerson and re-saving what is stored stay open.
public sealed class SetPractitionerClassDefaultsHandlerTests
{
    private const string Room = "https://meet.example.com/room-42";

    private static readonly PlatformActorId Actor = PlatformActorId.New();

    private sealed class FakePro(bool isPro) : IProEntitlementQuery
    {
        public int Calls { get; private set; }

        public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(isPro);

        public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(isPro);
        }

        public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(isPro);

        public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(isPro);
    }

    private static async Task<FakePractitionerProfileRepository> RepoWithProfileAsync()
    {
        var repo = new FakePractitionerProfileRepository();
        await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena Kovalenko"), CancellationToken.None);
        return repo;
    }

    private static Task SetAsync(FakePractitionerProfileRepository repo, bool isPro, ClassFormat? format, string? link) =>
        new SetPractitionerClassDefaultsHandler(repo, new FakePro(isPro))
            .HandleAsync(new SetPractitionerClassDefaultsCommand(Actor, format, link), CancellationToken.None);

    [Fact]
    public async Task Pro_SetsBothValues_AndSaves()
    {
        var repo = await RepoWithProfileAsync();

        await SetAsync(repo, isPro: true, ClassFormat.Online, Room);

        var stored = await repo.FindByActorAsync(Actor, CancellationToken.None);
        Assert.Equal(ClassFormat.Online, stored!.DefaultClassFormat);
        Assert.Equal(Room, stored.DefaultMeetingLink);
        Assert.True(repo.SaveChangesCalled);
    }

    [Fact]
    public async Task NotPro_OnlineFormat_IsRefused_AndNothingChanges()
    {
        var repo = await RepoWithProfileAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SetAsync(repo, isPro: false, ClassFormat.Online, null));

        Assert.Equal("platform.pro_required", ex.Message);
        Assert.Null((await repo.FindByActorAsync(Actor, CancellationToken.None))!.DefaultClassFormat);
    }

    [Fact]
    public async Task NotPro_Link_IsRefused()
    {
        var repo = await RepoWithProfileAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SetAsync(repo, isPro: false, null, Room));

        Assert.Equal("platform.pro_required", ex.Message);
        Assert.Null((await repo.FindByActorAsync(Actor, CancellationToken.None))!.DefaultMeetingLink);
    }

    [Fact]
    public async Task NotPro_InPersonFormat_IsAllowed_WithoutAskingTheGate()
    {
        var repo = await RepoWithProfileAsync();
        var pro = new FakePro(isPro: false);

        await new SetPractitionerClassDefaultsHandler(repo, pro)
            .HandleAsync(new SetPractitionerClassDefaultsCommand(Actor, ClassFormat.InPerson, null), CancellationToken.None);

        Assert.Equal(ClassFormat.InPerson, (await repo.FindByActorAsync(Actor, CancellationToken.None))!.DefaultClassFormat);
        Assert.Equal(0, pro.Calls);
    }

    [Fact]
    public async Task LapsedPro_CanClearTheDefaults()
    {
        var repo = await RepoWithProfileAsync();
        await SetAsync(repo, isPro: true, ClassFormat.Online, Room);

        await SetAsync(repo, isPro: false, null, null);

        var stored = await repo.FindByActorAsync(Actor, CancellationToken.None);
        Assert.Null(stored!.DefaultClassFormat);
        Assert.Null(stored.DefaultMeetingLink);
    }

    [Fact]
    public async Task LapsedPro_CanClearTheLink_WhileKeepingTheStoredOnlineFormat()
    {
        var repo = await RepoWithProfileAsync();
        await SetAsync(repo, isPro: true, ClassFormat.Online, Room);

        await SetAsync(repo, isPro: false, ClassFormat.Online, null);

        var stored = await repo.FindByActorAsync(Actor, CancellationToken.None);
        Assert.Equal(ClassFormat.Online, stored!.DefaultClassFormat);
        Assert.Null(stored.DefaultMeetingLink);
    }

    [Fact]
    public async Task InvalidLink_IsRefusedByTheSlotRules()
    {
        var repo = await RepoWithProfileAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => SetAsync(repo, isPro: true, ClassFormat.Online, "http://meet.example.com/room"));

        Assert.Equal("schedule.meeting_link_invalid", ex.Message);
    }

    [Fact]
    public async Task UnknownActor_IsRefused()
    {
        var handler = new SetPractitionerClassDefaultsHandler(new FakePractitionerProfileRepository(), new FakePro(isPro: true));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetPractitionerClassDefaultsCommand(PlatformActorId.New(), null, null), CancellationToken.None));

        Assert.Equal("practitioner.profile_not_found", ex.Message);
    }
}

using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// D24-A0-1, D24-A0-2 — the basis follows the kinds of the two parties, and the two never compete.
public sealed class WriteBasisPolicyTests
{
    private readonly FakePlatformWriteBasis _platform = new();
    private readonly FakeTenantWriteBasis _tenant = new();
    private readonly ConversationParty _teacher = ConversationParty.Person(PlatformActorId.New());
    private readonly ConversationParty _student = ConversationParty.Person(PlatformActorId.New());
    private readonly ConversationParty _studio = ConversationParty.Space(TenantId.New());

    private WriteBasisPolicy Policy() => new(_platform, _tenant);

    // DEC-425 (D52-X28): «Підтримка FlowOS» — nobody is refused support, and the platform with itself is no pair.
    [Fact]
    public async Task ThePlatformWithAPersonOrASpace_IsTheSupportBasis_InEitherOrder_WhateverTheChannelsSay()
    {
        _platform.State = ChannelState.None;
        _tenant.Linked = false;

        Assert.Equal(WriteBasis.Support, await Policy().DecideAsync(_student, ConversationParty.Platform, default));
        Assert.Equal(WriteBasis.Support, await Policy().DecideAsync(ConversationParty.Platform, _student, default));
        Assert.Equal(WriteBasis.Support, await Policy().DecideAsync(_studio, ConversationParty.Platform, default));
        Assert.Equal(WriteBasis.Support, await Policy().DecideAsync(ConversationParty.Platform, _studio, default));
    }

    [Fact]
    public async Task ThePlatformWithItself_IsNoBasis()
    {
        Assert.Equal(WriteBasis.None, await Policy().DecideAsync(ConversationParty.Platform, ConversationParty.Platform, default));
    }

    [Fact]
    public async Task PersonWithPerson_OpenChannel_IsThePlatformBasis_InEitherOrder()
    {
        _platform.State = ChannelState.Open;

        Assert.Equal(WriteBasis.Platform, await Policy().DecideAsync(_teacher, _student, default));
        Assert.Equal(WriteBasis.Platform, await Policy().DecideAsync(_student, _teacher, default));
    }

    [Theory]
    [InlineData(ChannelState.Revoked)]
    [InlineData(ChannelState.None)]
    public async Task PersonWithPerson_NoOpenChannel_IsNoBasis(ChannelState state)
    {
        _platform.State = state;

        Assert.Equal(WriteBasis.None, await Policy().DecideAsync(_teacher, _student, default));
    }

    [Fact]
    public async Task SpaceWithPerson_LinkedClient_IsTheTenantBasis_InEitherOrder()
    {
        _tenant.Linked = true;

        Assert.Equal(WriteBasis.Tenant, await Policy().DecideAsync(_studio, _student, default));
        Assert.Equal(WriteBasis.Tenant, await Policy().DecideAsync(_student, _studio, default));
    }

    [Fact]
    public async Task SpaceWithPerson_NotLinked_IsNoBasis()
    {
        _tenant.Linked = false;

        Assert.Equal(WriteBasis.None, await Policy().DecideAsync(_studio, _student, default));
    }

    // #9400 (DEC-397 item 1) — a teacher who works with the space is the other person a space may write to.
    private sealed class FakeTeacherBasis(bool works) : ISpaceTeacherWriteBasis
    {
        public List<(TenantId Space, PlatformActorId Teacher)> Asked { get; } = [];

        public Task<bool> WorksWithSpaceAsync(TenantId space, PlatformActorId teacher, CancellationToken cancellationToken)
        {
            Asked.Add((space, teacher));
            return Task.FromResult(works);
        }
    }

    [Fact]
    public async Task SpaceWithPerson_NotAClient_ButATeacherWhoWorksWithIt_IsTheCollaborationBasis_InEitherOrder()
    {
        _tenant.Linked = false;
        var policy = new WriteBasisPolicy(_platform, _tenant, [new FakeTeacherBasis(false), new FakeTeacherBasis(true)]);

        Assert.Equal(WriteBasis.Collaboration, await policy.DecideAsync(_studio, _teacher, default));
        Assert.Equal(WriteBasis.Collaboration, await policy.DecideAsync(_teacher, _studio, default));
    }

    // D52-X63d (1) — a teacher who answered the space's request for a teacher.
    private sealed class FakeResponseBasis(bool answered) : ISpaceResponseWriteBasis
    {
        public Task<bool> RespondedToSpaceAsync(TenantId space, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(answered);
    }

    [Fact]
    public async Task SpaceWithPerson_NotAClientNorACollaborator_ButAResponder_IsTheRespondedToRequestBasis_InEitherOrder()
    {
        _tenant.Linked = false;
        var policy = new WriteBasisPolicy(_platform, _tenant, [new FakeTeacherBasis(false)], [new FakeResponseBasis(true)]);

        Assert.Equal(WriteBasis.RespondedToRequest, await policy.DecideAsync(_studio, _teacher, default));
        Assert.Equal(WriteBasis.RespondedToRequest, await policy.DecideAsync(_teacher, _studio, default));
    }

    [Fact]
    public async Task SpaceWithPerson_ACollaboratorWhoAlsoResponded_IsTheCollaborationBasis_AndNoResponderNoBasis()
    {
        _tenant.Linked = false;

        Assert.Equal(WriteBasis.Collaboration, await new WriteBasisPolicy(_platform, _tenant, [new FakeTeacherBasis(true)], [new FakeResponseBasis(true)]).DecideAsync(_studio, _teacher, default));
        Assert.Equal(WriteBasis.None, await new WriteBasisPolicy(_platform, _tenant, [], [new FakeResponseBasis(false)]).DecideAsync(_studio, _teacher, default));
    }

    [Fact]
    public async Task APersonWithAPerson_NeverAsksTheResponseBasis()
    {
        _platform.State = ChannelState.None;

        Assert.Equal(WriteBasis.None, await new WriteBasisPolicy(_platform, _tenant, [], [new FakeResponseBasis(true)]).DecideAsync(_teacher, _student, default));
    }

    [Fact]
    public async Task SpaceWithPerson_NotAClient_AndNoTeacherBasisHolds_IsNoBasis()
    {
        _tenant.Linked = false;
        var policy = new WriteBasisPolicy(_platform, _tenant, [new FakeTeacherBasis(false)]);

        Assert.Equal(WriteBasis.None, await policy.DecideAsync(_studio, _teacher, default));
    }

    [Fact]
    public async Task SpaceWithPerson_ALinkedClient_IsTheTenantBasis_AndTheTeacherBasisIsNotAsked()
    {
        _tenant.Linked = true;
        var teacherBasis = new FakeTeacherBasis(true);

        var basis = await new WriteBasisPolicy(_platform, _tenant, [teacherBasis]).DecideAsync(_studio, _student, default);

        Assert.Equal(WriteBasis.Tenant, basis);
        Assert.Empty(teacherBasis.Asked);
    }

    [Fact]
    public async Task APersonWithAPerson_NeverAsksTheTeacherBasis()
    {
        _platform.State = ChannelState.None;
        var teacherBasis = new FakeTeacherBasis(true);

        var basis = await new WriteBasisPolicy(_platform, _tenant, [teacherBasis]).DecideAsync(_teacher, _student, default);

        Assert.Equal(WriteBasis.None, basis);
        Assert.Empty(teacherBasis.Asked);
    }

    [Fact]
    public async Task SpaceWithSpace_IsNoBasis_AndAsksNobody()
    {
        _platform.State = ChannelState.Open;
        _tenant.Linked = true;

        Assert.Equal(WriteBasis.None, await Policy().DecideAsync(_studio, ConversationParty.Space(TenantId.New()), default));
        Assert.Equal(0, _platform.Calls + _tenant.Calls);
    }

    // The bases never compete: an open platform channel gives a SPACE nothing, and a linked client gives two PEOPLE nothing.
    [Fact]
    public async Task TheBasesDoNotCompete()
    {
        _platform.State = ChannelState.Open;
        _tenant.Linked = false;
        Assert.Equal(WriteBasis.None, await Policy().DecideAsync(_studio, _student, default));

        _platform.State = ChannelState.None;
        _tenant.Linked = true;
        Assert.Equal(WriteBasis.None, await Policy().DecideAsync(_teacher, _student, default));
    }
}

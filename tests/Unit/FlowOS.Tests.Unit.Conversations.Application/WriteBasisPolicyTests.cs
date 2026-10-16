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

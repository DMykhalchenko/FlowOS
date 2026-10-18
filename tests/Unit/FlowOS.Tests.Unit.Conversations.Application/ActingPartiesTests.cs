// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// #8024 — the parties a person acts as are read from the account, not from the tenant claim of the role they are in: the owner of a studio who
// acts as a teacher passes no space at all and is still the studio's side of its conversations. A space that is only named is confirmed first.
public sealed class ActingPartiesTests
{
    private readonly FakeSpaceAuthority _authority = new();

    private PartyAccess Access() => new(_authority);

    [Fact]
    public async Task TheOwner_PassingNoSpaces_ActsAsThemselves_AndAsTheirStudio()
    {
        var owner = PlatformActorId.New();
        var studio = TenantId.New();
        _authority.Allow(owner, studio);

        var parties = await Access().ActingPartiesAsync(owner, [], CancellationToken.None);

        Assert.Equal([ConversationParty.Person(owner), ConversationParty.Space(studio)], parties);
    }

    [Fact]
    public async Task ASpaceThatIsBothHintedAndConfirmedByTheAccount_IsWalkedOnce()
    {
        var owner = PlatformActorId.New();
        var studio = TenantId.New();
        _authority.Allow(owner, studio);

        var parties = await Access().ActingPartiesAsync(owner, [studio.Value, studio.Value], CancellationToken.None);

        Assert.Equal(2, parties.Count);
    }

    [Fact]
    public async Task AStranger_NamingAStudio_ActsOnlyAsThemselves()
    {
        var stranger = PlatformActorId.New();
        _authority.Allow(PlatformActorId.New(), TenantId.New());
        var named = TenantId.New();

        var parties = await Access().ActingPartiesAsync(stranger, [named.Value], CancellationToken.None);

        Assert.Equal([ConversationParty.Person(stranger)], parties);
    }

    [Fact]
    public async Task APersonInTwoStudios_ActsForBoth()
    {
        var person = PlatformActorId.New();
        var first = TenantId.New();
        var second = TenantId.New();
        _authority.Allow(person, first);
        _authority.Allow(person, second);

        var parties = await Access().ActingPartiesAsync(person, [], CancellationToken.None);

        Assert.Equal(3, parties.Count);
        Assert.Contains(ConversationParty.Space(first), parties);
        Assert.Contains(ConversationParty.Space(second), parties);
    }
}

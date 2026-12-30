// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

// #13852 — the tie between a child's card and the person who added the child, and when it ends.
public sealed class ClientGuardianTests
{
    private static readonly PlatformActorId Parent = PlatformActorId.New();
    private static readonly TenantId Space = TenantId.New();

    private static Client Child(PlatformActorId? guardian = null) =>
        Client.Create(Space, "Марко", string.Empty, gdprConsentGiven: true, lastNameOptional: true, guardian: guardian);

    [Fact]
    public void ACardGivenAnAccountOfItsOwn_HasNoGuardian_AndIsNotGivenOneAgain()
    {
        var child = Child(Parent);

        child.Link(PlatformActorId.New());
        child.RecordGuardian(Parent);

        Assert.Null(child.GuardianActorId);
    }

    [Fact]
    public void AnErasedCard_HasNoGuardian_AndIsNotGivenOneAgain()
    {
        var child = Child(Parent);

        child.Erase(DateTimeOffset.UnixEpoch);
        child.RecordGuardian(Parent);

        Assert.Null(child.GuardianActorId);
    }

    [Fact]
    public void TwoCardsOfOneChild_Merged_StayTheGuardiansChild()
    {
        var survivor = Child();
        var retired = Child(Parent);

        survivor.MergeFrom(retired, DateTimeOffset.UnixEpoch);

        Assert.Equal(Parent, survivor.GuardianActorId);
        Assert.Null(retired.GuardianActorId);
    }

    [Fact]
    public void AChildsCardMergedIntoOneWithAnAccount_LeavesNoGuardian()
    {
        var survivor = Client.CreateLinked(Space, PlatformActorId.New(), "teen@example.com", "Марко");

        survivor.MergeFrom(Child(Parent), DateTimeOffset.UnixEpoch);

        Assert.Null(survivor.GuardianActorId);
    }
}

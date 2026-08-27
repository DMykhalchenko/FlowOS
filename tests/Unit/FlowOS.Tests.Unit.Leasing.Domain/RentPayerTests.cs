using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// The fourth instance of the subject VO (SlotOwner / ConnectionOwner / SubscriptionSubject). What
// matters is that Kind is part of the identity: a TenantId and a PlatformActorId are both Guids, so a
// comparison that drops the Kind would let one subject read the other's obligations.
public sealed class RentPayerTests
{
    [Fact]
    public void SameGuid_DifferentKind_AreNotTheSamePayer()
    {
        var id = Guid.NewGuid();

        Assert.NotEqual(
            RentPayer.Studio(new TenantId(id)),
            RentPayer.Practitioner(new PlatformActorId(id)));
    }

    [Fact]
    public void Default_IsUnowned()
    {
        Assert.True(default(RentPayer).IsUnowned);
        Assert.False(RentPayer.Practitioner(PlatformActorId.New()).IsUnowned);
    }

    [Fact]
    public void IsCoherentWith_RejectsOnlyTheLandlordAsItsOwnStudioPayer()
    {
        var landlord = TenantId.New();

        Assert.False(RentPayer.Studio(landlord).IsCoherentWith(landlord));
        Assert.True(RentPayer.Studio(TenantId.New()).IsCoherentWith(landlord));
        Assert.True(RentPayer.Practitioner(PlatformActorId.New()).IsCoherentWith(landlord));
    }
}

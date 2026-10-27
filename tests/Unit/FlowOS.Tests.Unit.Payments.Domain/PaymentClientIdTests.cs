using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #4638 — PaymentClientId used to be a bare Guid, filled from two incompatible identity spaces (a CRM
// Client's per-tenant id and a tenant-less PlatformActorId) with no way to tell which a given value named.
// These tests lock in the discriminated shape: a CRM-kind and a PlatformActor-kind value built from the
// SAME raw Guid must never compare equal, and each factory refuses an empty Guid.
public sealed class PaymentClientIdTests
{
    [Fact]
    public void SameRawGuid_DifferentKind_AreNotEqual()
    {
        var guid = Guid.NewGuid();

        var crm = PaymentClientId.ForCrmClient(guid);
        var actor = PaymentClientId.ForPlatformActor(new PlatformActorId(guid));

        Assert.NotEqual(crm, actor);
        Assert.Equal(guid, crm.Value);
        Assert.Equal(guid, actor.Value);
    }

    [Fact]
    public void SameRawGuid_SameKind_AreEqual()
    {
        var guid = Guid.NewGuid();

        Assert.Equal(PaymentClientId.ForCrmClient(guid), PaymentClientId.ForCrmClient(guid));
        Assert.Equal(
            PaymentClientId.ForPlatformActor(new PlatformActorId(guid)),
            PaymentClientId.ForPlatformActor(new PlatformActorId(guid)));
    }

    [Fact]
    public void ForCrmClient_EmptyGuid_Throws()
        => Assert.Equal("payment.client_id_required",
            Assert.Throws<InvalidOperationException>(() => PaymentClientId.ForCrmClient(Guid.Empty)).Message);

    [Fact]
    public void ForPlatformActor_EmptyGuid_Throws()
        => Assert.Equal("payment.client_id_required",
            Assert.Throws<InvalidOperationException>(() => PaymentClientId.ForPlatformActor(new PlatformActorId(Guid.Empty))).Message);

    [Fact]
    public void AsCrmClientId_OnACrmKindValue_ReturnsTheGuid_AndAsPlatformActorId_IsNull()
    {
        var guid = Guid.NewGuid();
        var id = PaymentClientId.ForCrmClient(guid);

        Assert.Equal(guid, id.AsCrmClientId);
        Assert.Null(id.AsPlatformActorId);
    }

    [Fact]
    public void AsPlatformActorId_OnAPlatformActorKindValue_ReturnsTheActorId_AndAsCrmClientId_IsNull()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var id = PaymentClientId.ForPlatformActor(actorId);

        Assert.Equal(actorId, id.AsPlatformActorId);
        Assert.Null(id.AsCrmClientId);
    }
}

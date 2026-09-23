using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

public sealed class TrustSubjectRefTests
{
    // DEC-022 / DEC-029 (variant A) — the platform-actor path, unaffected by DEC-057's addition.
    [Fact]
    public void From_PlatformActor_WrapsItsValue_AndIsPlatformRooted()
    {
        var actor = PlatformActorId.New();

        var subject = TrustSubjectRef.From(actor);

        Assert.Equal(actor.Value, subject.Opaque);
        Assert.True(subject.IsPlatformRooted);
        Assert.Equal(TrustSubjectKind.PlatformActor, subject.Kind);
    }

    [Fact]
    public void From_PlatformActor_EmptyActor_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            TrustSubjectRef.From(PlatformActorId.From(Guid.Empty)));

        Assert.Equal("trust.subject_must_be_opaque", ex.Message);
    }

    // DEC-057 — the tenant-local surrogate: mints from (TenantId, ClientId), carries the client's
    // Guid as Opaque, and is NOT platform-rooted.
    [Fact]
    public void From_TenantAndClient_MintsASurrogate_ThatIsNotPlatformRooted()
    {
        var tenant = TenantId.New();
        var client = new ClientId(Guid.NewGuid());

        var subject = TrustSubjectRef.From(tenant, client);

        Assert.Equal(client.Value, subject.Opaque);
        Assert.False(subject.IsPlatformRooted);
        Assert.Equal(TrustSubjectKind.TenantSurrogate, subject.Kind);
    }

    [Fact]
    public void From_TenantAndClient_EmptyTenant_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            TrustSubjectRef.From(default, new ClientId(Guid.NewGuid())));

        Assert.Equal("trust.subject_must_be_opaque", ex.Message);
    }

    [Fact]
    public void From_TenantAndClient_EmptyClient_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            TrustSubjectRef.From(TenantId.New(), new ClientId(Guid.Empty)));

        Assert.Equal("trust.subject_must_be_opaque", ex.Message);
    }

    // A platform actor and a surrogate can coincidentally carry the same raw Guid (two independent
    // identity spaces) — Kind is what keeps them from comparing equal, which is the entire reason
    // this is a discriminated (Kind, Guid) rather than a bare Guid (DEC-057).
    [Fact]
    public void PlatformActorAndSurrogate_WithTheSameRawGuid_AreNotEqual()
    {
        var raw = Guid.NewGuid();
        var asActor = TrustSubjectRef.From(PlatformActorId.From(raw));
        var asSurrogate = TrustSubjectRef.From(TenantId.New(), new ClientId(raw));

        Assert.NotEqual(asActor, asSurrogate);
    }

    [Fact]
    public void From_TenantAndClient_IsValueEqualForSameClient()
    {
        var tenant = TenantId.New();
        var client = new ClientId(Guid.NewGuid());

        Assert.Equal(TrustSubjectRef.From(tenant, client), TrustSubjectRef.From(tenant, client));
    }
}

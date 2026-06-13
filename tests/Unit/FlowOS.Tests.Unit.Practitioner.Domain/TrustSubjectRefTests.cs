using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class TrustSubjectRefTests
{
    // DEC-029 A — the single type boundary: identity-wraps a PlatformActorId's PII-free UUID.
    [Fact]
    public void From_WrapsPlatformActorIdValue()
    {
        var actor = PlatformActorId.New();

        var subject = TrustSubjectRef.From(actor);

        Assert.Equal(actor.Value, subject.Opaque);
    }

    [Fact]
    public void From_IsValueEqualForSameActor()
    {
        var actor = PlatformActorId.New();

        Assert.Equal(TrustSubjectRef.From(actor), TrustSubjectRef.From(actor));
    }

    // Guid.Empty is reserved as the anonymisation sentinel — a live subject can never be empty.
    [Fact]
    public void From_EmptyActor_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            TrustSubjectRef.From(PlatformActorId.From(Guid.Empty)));

        Assert.Equal("trust.subject_must_be_opaque", ex.Message);
    }

    [Fact]
    public void Default_IsNotConstructibleAsLiveSubject()
    {
        // The default struct value is the sentinel shape (Guid.Empty); it is never produced by From.
        Assert.Equal(Guid.Empty, default(TrustSubjectRef).Opaque);
    }
}

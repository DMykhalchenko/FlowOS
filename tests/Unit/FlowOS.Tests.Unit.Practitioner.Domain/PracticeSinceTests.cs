using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// #2818 — the owner-declared practice-start year. Mirrors the Bio/Location value-object + aggregate
// contract: the value object owns the lower bound, the aggregate owns the "not in the future" bound (it
// needs `now`), and both are set/cleared through the aggregate and guarded on a deleted profile.
public sealed class PracticeSinceTests
{
    private static PractitionerProfile MakeProfile() =>
        PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Test Teacher");

    [Fact]
    public void Year_BeforeEarliest_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new PracticeSince(PracticeSince.EarliestYear - 1));
        Assert.Equal("practitioner.practice_since_too_early", ex.Message);
    }

    [Fact]
    public void Year_AtEarliest_IsAccepted()
    {
        var ps = new PracticeSince(PracticeSince.EarliestYear);
        Assert.Equal(PracticeSince.EarliestYear, ps.Year);
    }

    [Fact]
    public void YearsAsOf_CountsWholeYears()
    {
        Assert.Equal(10, new PracticeSince(2015).YearsAsOf(2025));
    }

    [Fact]
    public void YearsAsOf_SameYear_IsZero_NeverNegative()
    {
        Assert.Equal(0, new PracticeSince(2025).YearsAsOf(2025));
        Assert.Equal(0, new PracticeSince(2025).YearsAsOf(2024)); // a clock skew must not read as -1
    }

    [Fact]
    public void SetPracticeSince_SetsValueAndRaisesEventOnce()
    {
        var profile = MakeProfile();
        var now = DateTimeOffset.UtcNow;
        profile.SetPracticeSince(2015, now);

        Assert.Equal(2015, profile.PracticeSince!.Value.Year);
        Assert.Single(profile.DomainEvents.OfType<PractitionerPracticeSinceSet>());
    }

    [Fact]
    public void SetPracticeSince_CurrentYear_IsAccepted()
    {
        var profile = MakeProfile();
        var now = DateTimeOffset.UtcNow;
        profile.SetPracticeSince(now.Year, now);
        Assert.Equal(now.Year, profile.PracticeSince!.Value.Year);
    }

    [Fact]
    public void SetPracticeSince_FutureYear_Throws()
    {
        var profile = MakeProfile();
        var now = DateTimeOffset.UtcNow;
        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetPracticeSince(now.Year + 1, now));
        Assert.Equal("practitioner.practice_since_in_future", ex.Message);
    }

    [Fact]
    public void ClearPracticeSince_ResetsToNull()
    {
        var profile = MakeProfile();
        profile.SetPracticeSince(2015, DateTimeOffset.UtcNow);
        profile.ClearPracticeSince();
        Assert.Null(profile.PracticeSince);
    }

    [Fact]
    public void SetPracticeSince_OnDeletedProfile_Throws()
    {
        var profile = MakeProfile();
        profile.Delete();
        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetPracticeSince(2015, DateTimeOffset.UtcNow));
        Assert.Equal("practitioner.profile_deleted", ex.Message);
    }
}

using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class StudentProfileOnboardingTests
{
    [Fact]
    public void IsOnboardingComplete_IsFalse_WhenNoDisciplines()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Test");
        Assert.False(profile.IsOnboardingComplete);
    }

    [Fact]
    public void IsOnboardingComplete_IsTrue_AfterSetDisciplinePreferences()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Test");
        profile.SetDisciplinePreferences(["Hatha"]);
        Assert.True(profile.IsOnboardingComplete);
    }

    [Fact]
    public void SetDisciplinePreferences_EmptyList_ThrowsWithExpectedKey()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Test");
        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDisciplinePreferences([]));
        Assert.Equal("student.at_least_one_discipline_required", ex.Message);
    }

    [Fact]
    public void OnboardingSkipped_IsNeverSetTrue()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Test");
        profile.SetDisciplinePreferences(["Hatha"]);
        Assert.False(profile.OnboardingSkipped);
    }
}

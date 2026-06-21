using FlowOS.Modules.Practitioner.Application.Queries;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class PracticeQualitiesViewModelTests
{
    private static readonly PracticeQualitiesDto SomeData = new(
    [
        new DisciplineQualityDto("Vinyasa", SaturationStep: 3, GlowStep: 2, HasPartialBalance: false),
        new DisciplineQualityDto("Yin", SaturationStep: 1, GlowStep: 1, HasPartialBalance: false),
    ]);

    [Fact]
    public void Build_ForOwner_IncludesSaturationAndGlow()
    {
        var vm = PracticeQualitiesViewModel.Build(SomeData, isOwnerOrParticipant: true);

        Assert.True(vm.IsVisible);
        Assert.Equal(2, vm.Disciplines.Count);
        Assert.Equal(3, vm.Disciplines[0].SaturationStep);
        Assert.Equal(2, vm.Disciplines[0].GlowStep);
    }

    [Fact]
    public void Build_ForPublicViewer_ExcludesSaturationAndGlow()
    {
        var vm = PracticeQualitiesViewModel.Build(SomeData, isOwnerOrParticipant: false);

        Assert.False(vm.IsVisible);
        Assert.Empty(vm.Disciplines);
    }

    [Fact]
    public void Build_WhenNullData_AlwaysNotVisible()
    {
        Assert.False(PracticeQualitiesViewModel.Build(null, isOwnerOrParticipant: true).IsVisible);
        Assert.False(PracticeQualitiesViewModel.Build(null, isOwnerOrParticipant: false).IsVisible);
    }
}

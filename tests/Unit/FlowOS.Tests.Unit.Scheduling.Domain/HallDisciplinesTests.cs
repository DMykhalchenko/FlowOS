using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #2530 (page-canon §6c B, RES-005) — a space declares the practices it welcomes. It is the SPACE's
// condition, distinct from the practitioner's discipline (what they teach) and the student's preference
// (what they seek). It informs; it never blocks (§6c C).
public sealed class HallDisciplinesTests
{
    private static Hall Space(params string[] welcomed) =>
        Hall.Create(TenantId.New(), "Головний зал", 20, disciplinesWelcomed: welcomed);

    [Fact]
    public void ASpaceWelcomesThePracticesItDeclared()
    {
        var hall = Space("Hatha", "Vinyasa");

        Assert.True(hall.Welcomes("Hatha"));
        Assert.True(hall.Welcomes("vinyasa"));   // the declaration is not case-pedantic
        Assert.False(hall.Welcomes("Capoeira"));
    }

    // "Declared nothing" means NO OPINION, not "welcomes nothing". Every existing space starts empty, and
    // reading empty as a prohibition would make every studio on the platform unschedulable overnight.
    [Fact]
    public void ASpaceThatDeclaredNothing_WelcomesEverything()
    {
        var hall = Space();

        Assert.Empty(hall.DisciplinesWelcomed);
        Assert.True(hall.Welcomes("Capoeira"));
    }

    [Fact]
    public void TheDeclarationIsNormalised_TrimmedAndDeduped()
    {
        var hall = Space("  Hatha  ", "hatha", "", "   ", "Vinyasa");

        Assert.Equal(["Hatha", "Vinyasa"], hall.DisciplinesWelcomed);
    }

    [Fact]
    public void EditingASpace_ReplacesItsDeclaration()
    {
        var hall = Space("Hatha");

        hall.Update("Головний зал", 20, equipment: null, photoUrl: null, disciplinesWelcomed: ["Capoeira"]);

        Assert.Equal(["Capoeira"], hall.DisciplinesWelcomed);
        Assert.False(hall.Welcomes("Hatha"));
    }
}

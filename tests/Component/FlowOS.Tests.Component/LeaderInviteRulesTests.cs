// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Web.Practitioner;
using Xunit;

namespace FlowOS.Tests.Component;

// #9352 — what a row of the search of «Запросити викладача» offers follows from the space's standing with the person, the same rule InviteCollaborationHandler enforces (it refuses a duplicate of an Invited / Active / Paused collaboration).
public sealed class LeaderInviteRulesTests
{
    [Theory]
    [InlineData(null, TeacherInviteState.Invitable)]
    [InlineData(CollaborationStatus.Invited, TeacherInviteState.Pending)]
    [InlineData(CollaborationStatus.Active, TeacherInviteState.Ours)]
    [InlineData(CollaborationStatus.Paused, TeacherInviteState.Ours)]
    [InlineData(CollaborationStatus.Declined, TeacherInviteState.Invitable)]
    [InlineData(CollaborationStatus.Withdrawn, TeacherInviteState.Invitable)]
    [InlineData(CollaborationStatus.Ended, TeacherInviteState.Invitable)]
    public void TheState_FollowsTheStanding(CollaborationStatus? standing, TeacherInviteState expected)
    {
        Assert.Equal(expected, LeaderInviteRules.StateOf(standing));
    }

    [Fact]
    public void EveryStatus_HasAState_AndOnlyTheLiveOnesBlockAnInvitation()
    {
        foreach (var status in Enum.GetValues<CollaborationStatus>())
        {
            var live = status is CollaborationStatus.Invited or CollaborationStatus.Active or CollaborationStatus.Paused;
            Assert.Equal(!live, LeaderInviteRules.StateOf(status) == TeacherInviteState.Invitable);
        }
    }

    [Theory]
    [InlineData("хатха", "Київ", "хатха · Київ")]
    [InlineData("хатха, йога-нідра", "Львів", "хатха, йога-нідра · Львів")]
    [InlineData("хатха", null, "хатха")]
    // D52-H2: a row does not grow with its data — two disciplines, then «+N».
    [InlineData("Hatha, Iyengar, Vinyasa, Yin", "Київ", "Hatha, Iyengar · +2 · Київ")]
    [InlineData("a, b, c, d, e, f, g, h, i, j, k, l, m, n", null, "a, b · +12")]
    [InlineData(null, "Київ", "Київ")]
    [InlineData(null, null, "")]
    public void TheCaption_IsTheDisciplinesAndTheCity_AndNothingElse(string? disciplines, string? city, string expected)
    {
        var row = new TeacherInviteRow(Guid.NewGuid(), Guid.NewGuid(), "Олена", null, disciplines is null ? [] : [.. disciplines.Split(", ")], city, TeacherInviteState.Invitable);

        Assert.Equal(expected, LeaderInviteRules.Caption(row));
    }
}

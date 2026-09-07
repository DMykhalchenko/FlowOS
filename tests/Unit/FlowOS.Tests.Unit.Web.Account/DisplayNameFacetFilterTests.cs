using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Web.Account;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #3918 — RenameFacetsAsync (called from PersonalInfoSettingsBody since #5323; the native-POST
// /account/update-display-name door it originally served was deleted the same change, having had no
// caller since #4718) renames both facets best-effort, and each catch filter decides which domain error
// means "this facet has nothing to rename". A code missing from a filter does not merely degrade that
// facet: it escapes and prevents the other facet from being renamed at all.
public sealed class DisplayNameFacetFilterTests
{
    [Theory]
    [InlineData(DomainErrorCodes.Practitioner.ProfileNotFound)]
    [InlineData(DomainErrorCodes.Practitioner.ProfileDeleted)]
    public void PractitionerHasNothingToRename_Covers_Absent_And_Deleted_Profile(string messageKey)
        => Assert.True(AccountEndpoints.PractitionerHasNothingToRename(messageKey));

    [Theory]
    [InlineData(DomainErrorCodes.Practitioner.DisplayNameRequired)]
    [InlineData("student.profile_not_found")]
    [InlineData("some.persistence_fault")]
    public void PractitionerHasNothingToRename_Rejects_A_Real_Failure(string messageKey)
        => Assert.False(AccountEndpoints.PractitionerHasNothingToRename(messageKey));

    [Fact]
    public void StudentHasNothingToRename_Covers_Absent_Profile()
        => Assert.True(AccountEndpoints.StudentHasNothingToRename("student.profile_not_found"));

    [Theory]
    [InlineData("student.display_name_required")]
    [InlineData(DomainErrorCodes.Practitioner.ProfileDeleted)]
    public void StudentHasNothingToRename_Rejects_A_Real_Failure(string messageKey)
        => Assert.False(AccountEndpoints.StudentHasNothingToRename(messageKey));

    // The reported failure: a deleted practitioner profile threw past the filter, so the student rename
    // was never even attempted and the person could not change their name at all.
    [Fact]
    public async Task RenameFacetsAsync_Renames_Student_When_Practitioner_Profile_Is_Deleted()
    {
        var studentRenamed = false;

        var updatedAny = await AccountEndpoints.RenameFacetsAsync(
            () => throw new InvalidOperationException(DomainErrorCodes.Practitioner.ProfileDeleted),
            () => { studentRenamed = true; return Task.CompletedTask; });

        Assert.True(studentRenamed);
        Assert.True(updatedAny);
    }

    [Fact]
    public async Task RenameFacetsAsync_Reports_Nothing_Updated_When_Neither_Facet_Exists()
    {
        var updatedAny = await AccountEndpoints.RenameFacetsAsync(
            () => throw new InvalidOperationException(DomainErrorCodes.Practitioner.ProfileNotFound),
            () => throw new InvalidOperationException("student.profile_not_found"));

        Assert.False(updatedAny);
    }

    [Fact]
    public async Task RenameFacetsAsync_Renames_Practitioner_When_Student_Profile_Is_Absent()
    {
        var practitionerRenamed = false;

        var updatedAny = await AccountEndpoints.RenameFacetsAsync(
            () => { practitionerRenamed = true; return Task.CompletedTask; },
            () => throw new InvalidOperationException("student.profile_not_found"));

        Assert.True(practitionerRenamed);
        Assert.True(updatedAny);
    }

    // A fault that is not an absent facet is a real error: swallowing it would report a rename that never
    // happened. It must still surface, and it does so before the student half runs — deliberately, since a
    // persistence fault is not evidence the other facet is safe to write.
    [Fact]
    public async Task RenameFacetsAsync_Surfaces_An_Unexpected_Practitioner_Failure()
        => await Assert.ThrowsAsync<InvalidOperationException>(() => AccountEndpoints.RenameFacetsAsync(
            () => throw new InvalidOperationException("practitioner.display_name_required"),
            () => Task.CompletedTask));

    [Fact]
    public async Task RenameFacetsAsync_Surfaces_An_Unexpected_Student_Failure()
        => await Assert.ThrowsAsync<InvalidOperationException>(() => AccountEndpoints.RenameFacetsAsync(
            () => Task.CompletedTask,
            () => throw new InvalidOperationException("student.display_name_required")));
}

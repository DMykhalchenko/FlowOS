using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #6726 — «Учні»: a student with no profile name reads «Невідомий учень», never an empty line or a slice of their id
// (#6721, owner: a readable name everywhere).
public sealed class NewStudentsFeedSourceTests
{
    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AStudentWithNoProfileName_ReadsTheUnknownStudentLabel(string? profileName)
    {
        var localizer = Localizer();

        Assert.Equal(localizer["NewStudents.UnknownStudent"].Value, NewStudentsFeedSource.StudentName(profileName, localizer));
        Assert.False(string.IsNullOrWhiteSpace(NewStudentsFeedSource.StudentName(profileName, localizer)));
    }

    [Fact]
    public void AStudentWithAProfileName_KeepsIt()
        => Assert.Equal("Марія К.", NewStudentsFeedSource.StudentName("Марія К.", Localizer()));
}

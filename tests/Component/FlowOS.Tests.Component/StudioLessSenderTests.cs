// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Xunit;

namespace FlowOS.Tests.Component;

// D42-W3 / D42-K-E2 — the name of the teacher a class with no studio speaks in. The owner's rule (2026-10-17 23:20): the display name, then the first
// and last name from the profile, then «Ваш викладач»; never empty, never an e-mail address in place of a name. A test for each of the three steps.
public sealed class StudioLessSenderTests
{
    [Fact]
    public void TheDisplayName_IsTheFirstChoice()
        => Assert.Equal("Олена Марчук", StudioLessSender.Choose("Олена Марчук", "Лена"));

    [Fact]
    public void WithNoDisplayName_TheProfilesNameIsTheSecondChoice()
        => Assert.Equal("Лена", StudioLessSender.Choose(null, "Лена"));

    [Fact]
    public void WithNoNameAtAll_ThereIsNone_AndTheSenderFallsBack()
    {
        Assert.Null(StudioLessSender.Choose(null, "  "));

        var fromName = StudioLessSender.FromNameOf(StudioLessSender.Parameters(null));
        Assert.Equal("Ваш викладач через FlowOS", fromName);
    }

    [Theory]
    [InlineData("teacher@example.com")]
    [InlineData(" olena@example.com ")]
    public void AnEmailAddressIsNeverAName(string candidate)
    {
        Assert.Null(StudioLessSender.Choose(candidate));
        Assert.Equal("Лена", StudioLessSender.Choose(candidate, "Лена"));
    }

    [Fact]
    public void ControlCharactersAreRemovedFromAName()
        => Assert.Equal("ОленаBcc: x", StudioLessSender.Choose("Олена\r\nBcc: x"));

    [Fact]
    public void TheFromName_ReadsTheTeacherThroughFlowOS_AndOnlyForARequestMarkedAsTheTeachers()
    {
        var teachers = StudioLessSender.Parameters("Олена Марчук");

        Assert.Equal("Олена Марчук через FlowOS", StudioLessSender.FromNameOf(teachers));
        Assert.Null(StudioLessSender.FromNameOf(new Dictionary<string, string>()));
        Assert.Null(StudioLessSender.FromNameOf(new Dictionary<string, string> { [NotificationParameterKeys.SenderName] = "Олена" }));
    }

    // A stored name that is not a usable name (a row written by something else) does not become the sender: it falls back like an absent one.
    [Fact]
    public void AStoredNameThatIsAnEmailAddress_FallsBack()
    {
        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.SenderIsTeacher] = "1",
            [NotificationParameterKeys.SenderName] = "olena@example.com",
        };

        Assert.Equal("Ваш викладач через FlowOS", StudioLessSender.FromNameOf(parameters));
    }
}

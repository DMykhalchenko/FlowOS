// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class PrivacySpacesReminderTests
{
    // 10:00 in Kyiv.
    private static readonly DateTimeOffset Morning = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

    private static PrivacyRequest Found()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, Morning.AddDays(-2));
        request.ConfirmIdentity("operator", Morning.AddDays(-1));
        request.RecordFound("operator", Morning.AddDays(-1));
        request.ClearDomainEvents();
        return request;
    }

    [Fact]
    public void RemindSpaces_RecordsTheTimeAndRaisesOneEvent()
    {
        var request = Found();

        request.RemindSpaces("operator", Morning);

        Assert.Equal(Morning, request.SpacesRemindedAtUtc);
        Assert.IsType<PrivacySpacesReminded>(Assert.Single(request.DomainEvents));
    }

    [Theory]
    [InlineData(13, false)] // 23:00 in Kyiv, the same day
    [InlineData(14, true)] // 00:00 in Kyiv, the next one
    public void RemindSpaces_IsOnceADayByTheKyivCalendar(int hoursLater, bool allowed)
    {
        var request = Found();
        request.RemindSpaces("operator", Morning);

        var error = Record.Exception(() => request.RemindSpaces("operator", Morning.AddHours(hoursLater)));

        if (allowed)
            Assert.Null(error);
        else
            Assert.Equal("privacy.reminder_already_sent_today", Assert.IsType<InvalidOperationException>(error).Message);
    }

    [Fact]
    public void RemindSpaces_IsRefusedBeforeTheDataIsFound()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, Morning);

        var error = Assert.Throws<InvalidOperationException>(() => request.RemindSpaces("operator", Morning));

        Assert.Equal("privacy.steps_incomplete", error.Message);
    }

    [Fact]
    public void Cancel_IsRefusedOnceTheSpacesWereReminded()
    {
        var request = Found();
        request.RemindSpaces("operator", Morning);

        var error = Assert.Throws<InvalidOperationException>(() => request.Cancel(Morning.AddHours(1)));

        Assert.Equal("privacy.cancel_after_spaces_notified", error.Message);
    }
}

using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Conversion;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public class ConversionLeadTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 16, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    [Fact]
    public void Capture_SetsState_AndRaisesConversionLeadCaptured()
    {
        var attribution = AttributionInfo.Capture("google", "cpc", "spring", null, null, "example.com");

        var lead = ConversionLead.Capture("Margaret", "Practitioner@Example.com", "Lviv", "Yoga", attribution, Now);

        Assert.Equal("Margaret", lead.SpaceName);
        // Email is normalized (trimmed + lower-cased) by the Email VO.
        Assert.Equal("practitioner@example.com", lead.Email!.Value.Value);
        Assert.Equal("Lviv", lead.City);
        Assert.Equal("Yoga", lead.Discipline);
        Assert.Equal(attribution, lead.Attribution);
        Assert.Equal(Now, lead.SubmittedAtUtc);

        var evt = Assert.IsType<ConversionLeadCaptured>(Assert.Single(lead.DomainEvents));
        Assert.Equal(lead.Id, evt.LeadId);
        Assert.Equal("Margaret", evt.Name);
        Assert.Equal("practitioner@example.com", evt.Email!.Value.Value);
        Assert.Equal("Lviv", evt.City);
        Assert.Equal("Yoga", evt.Discipline);
        Assert.Equal(Now, evt.SubmittedAtUtc);
    }

    [Fact]
    public void Capture_TrimsFields_AndNormalizesBlankDisciplineToNull()
    {
        var lead = ConversionLead.Capture("  Margaret  ", "you@example.com", "  Lviv  ", "   ", attribution: null, Now);

        Assert.Equal("Margaret", lead.SpaceName);
        Assert.Equal("Lviv", lead.City);
        Assert.Null(lead.Discipline);
        Assert.Null(lead.Attribution);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Capture_Throws_WhenNameMissing(string? name)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ConversionLead.Capture(name, "you@example.com", "Lviv", null, null, Now));

        Assert.Equal("conversion.name_required", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("no-at-sign.example.com")]
    public void Capture_Throws_WhenEmailInvalid(string? email)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ConversionLead.Capture("Margaret", email, "Lviv", null, null, Now));

        Assert.Equal("conversion.email_invalid", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Capture_Throws_WhenCityMissing(string? city)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ConversionLead.Capture("Margaret", "you@example.com", city, null, null, Now));

        Assert.Equal("conversion.city_required", ex.Message);
    }

    [Fact]
    public void Capture_Throws_WhenNameTooLong()
    {
        var name = new string('a', ConversionLead.MaxNameLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(
            () => ConversionLead.Capture(name, "you@example.com", "Lviv", null, null, Now));

        Assert.Equal("conversion.name_too_long", ex.Message);
    }

    [Fact]
    public void Capture_Throws_WhenCityTooLong()
    {
        var city = new string('a', ConversionLead.MaxCityLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(
            () => ConversionLead.Capture("Margaret", "you@example.com", city, null, null, Now));

        Assert.Equal("conversion.city_too_long", ex.Message);
    }

    [Fact]
    public void Capture_Throws_WhenDisciplineTooLong()
    {
        var discipline = new string('a', ConversionLead.MaxDisciplineLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(
            () => ConversionLead.Capture("Margaret", "you@example.com", "Lviv", discipline, null, Now));

        Assert.Equal("conversion.discipline_too_long", ex.Message);
    }

    [Fact]
    public void Capture_AcceptsValues_AtTheLengthLimit()
    {
        var name = new string('a', ConversionLead.MaxNameLength);
        var city = new string('b', ConversionLead.MaxCityLength);

        var lead = ConversionLead.Capture(name, "you@example.com", city, null, null, Now);

        Assert.Equal(name, lead.SpaceName);
        Assert.Equal(city, lead.City);
    }

    [Fact]
    public void Capture_StartsUnanswered()
    {
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);

        Assert.Equal(ConversionLeadStatus.Unanswered, lead.Status);
        Assert.Null(lead.ResolvedBy);
        Assert.Null(lead.ResolvedAtUtc);
    }

    [Fact]
    public void Answer_RecordsResolver()
    {
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);
        var resolvedAt = Now.AddDays(2);

        lead.Answer(Operator, resolvedAt);

        Assert.Equal(ConversionLeadStatus.Answered, lead.Status);
        Assert.Equal(Operator, lead.ResolvedBy);
        Assert.Equal(resolvedAt, lead.ResolvedAtUtc);
    }

    [Fact]
    public void Dismiss_RecordsResolver()
    {
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);
        var resolvedAt = Now.AddDays(2);

        lead.Dismiss(Operator, resolvedAt);

        Assert.Equal(ConversionLeadStatus.Dismissed, lead.Status);
        Assert.Equal(Operator, lead.ResolvedBy);
        Assert.Equal(resolvedAt, lead.ResolvedAtUtc);
    }

    [Fact]
    public void Dismiss_RefusesASecondClosing()
    {
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);
        lead.Dismiss(Operator, Now.AddDays(1));

        var ex = Assert.Throws<InvalidOperationException>(
            () => lead.Dismiss(PlatformActorId.New(), Now.AddDays(2)));

        Assert.Equal("conversion.lead_already_resolved", ex.Message);
        Assert.Equal(ConversionLeadStatus.Dismissed, lead.Status);
        Assert.Equal(Operator, lead.ResolvedBy);
    }

    // #7588 (DEC-323) — the steps of an application from the board's form.
    private static ConversionLead Request(string contact = "+380 67 123 45 67")
        => ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "Студія «Кора»", contact, "Ужгород", null, Now);

    [Fact]
    public void Steps_RunInOrder_AndTheLastOneClosesTheLead()
    {
        var lead = Request();
        lead.Answer(Operator, Now.AddHours(1));
        lead.MarkScheduleMoved(Operator, Now.AddHours(2));
        lead.ShowBooking(Operator, Now.AddHours(3));

        Assert.True(lead.IsOpen);
        Assert.NotNull(lead.Contact);
        Assert.Equal(Now.AddHours(2), lead.ScheduleMovedAtUtc);

        lead.CloseWithSpace(Operator, Now.AddHours(4));

        Assert.False(lead.IsOpen);
        Assert.Equal(ConversionLeadStatus.SpaceCreated, lead.Status);
        Assert.Equal(Now.AddHours(4), lead.ResolvedAtUtc);
    }

    [Fact]
    public void ScheduleMoved_IsAMark_NotAStep_SoABookingMayFollowWithoutIt()
    {
        var lead = Request();
        lead.Answer(Operator, Now.AddHours(1));

        lead.ShowBooking(Operator, Now.AddHours(2));

        Assert.Equal(ConversionLeadStatus.BookingShown, lead.Status);
        Assert.Null(lead.ScheduleMovedAtUtc);
    }

    [Theory]
    [InlineData(0)] // BookingShown before contact
    [InlineData(1)] // SpaceCreated before the booking
    [InlineData(2)] // ScheduleMoved before contact
    public void AStep_CannotBeSkipped(int which)
    {
        var lead = Request();

        var ex = Assert.Throws<InvalidOperationException>(() =>
        {
            switch (which)
            {
                case 0: lead.ShowBooking(Operator, Now); break;
                case 1: lead.CloseWithSpace(Operator, Now); break;
                default: lead.MarkScheduleMoved(Operator, Now); break;
            }
        });

        Assert.Equal("conversion.lead_step_out_of_order", ex.Message);
        Assert.Equal(ConversionLeadStatus.Unanswered, lead.Status);
    }

    [Fact]
    public void ScheduleMoved_IsRecordedOnce()
    {
        var lead = Request();
        lead.Answer(Operator, Now);
        lead.MarkScheduleMoved(Operator, Now.AddHours(1));

        var ex = Assert.Throws<InvalidOperationException>(() => lead.MarkScheduleMoved(PlatformActorId.New(), Now.AddHours(2)));

        Assert.Equal("conversion.schedule_already_moved", ex.Message);
        Assert.Equal(Now.AddHours(1), lead.ScheduleMovedAtUtc);
    }

    [Fact]
    public void ClosingWithASpace_AnonymisesTheContact()
    {
        var lead = Request();
        lead.Answer(Operator, Now);
        lead.ShowBooking(Operator, Now);

        lead.CloseWithSpace(Operator, Now);

        Assert.Null(lead.Contact);
    }

    [Fact]
    public void Dismissing_AnonymisesTheContact_FromAnyOpenState()
    {
        var lead = Request();
        lead.Answer(Operator, Now);

        lead.Dismiss(Operator, Now.AddHours(1));

        Assert.Null(lead.Contact);
        Assert.Equal(ConversionLeadStatus.Dismissed, lead.Status);
    }

    [Fact]
    public void DismissingALeadFromTheEarlierForm_AnonymisesItsEmail_AnOpenOneKeepsIt()
    {
        var closed = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);
        var open = ConversionLead.Capture("Oksana", "oksana@example.com", "Kyiv", null, null, Now);

        closed.Dismiss(Operator, Now.AddHours(1));

        Assert.Null(closed.Email);
        Assert.Equal("oksana@example.com", open.Email?.Value);
    }

    [Fact]
    public void ClosingALeadFromTheEarlierForm_AnonymisesTheNameOfThePerson_AnOpenOneKeepsIt()
    {
        var closed = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);
        var open = ConversionLead.Capture("Oksana", "oksana@example.com", "Kyiv", null, null, Now);

        closed.Dismiss(Operator, Now.AddHours(1));

        Assert.Equal(string.Empty, closed.SpaceName);
        Assert.Equal("Oksana", open.SpaceName);
    }

    [Fact]
    public void ClosingALeadFromTheBoardsForm_KeepsTheSpacesName()
    {
        var lead = ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "Студія «Кора»", "+380671234567", "Ужгород", null, Now);

        lead.Dismiss(Operator, Now.AddHours(1));

        Assert.Equal("Студія «Кора»", lead.SpaceName);
        Assert.Null(lead.Contact);
    }

    [Fact]
    public void ClosingALeadFromTheEarlierFormWithASpace_AnonymisesItsEmail()
    {
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);
        lead.Answer(Operator, Now);
        lead.ShowBooking(Operator, Now);

        lead.CloseWithSpace(Operator, Now);

        Assert.Null(lead.Email);
    }

    [Fact]
    public void ALeadFromTheEarlierForm_KeepsItsEmail_WhileItIsAnsweredAndNotYetClosed()
    {
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);

        lead.Answer(Operator, Now);
        lead.ShowBooking(Operator, Now);

        Assert.Equal("you@example.com", lead.Email?.Value);
    }

    [Fact]
    public void AClosedLead_RefusesEveryStep()
    {
        var lead = Request();
        lead.Dismiss(Operator, Now);

        Assert.All(
            new Action[]
            {
                () => lead.Answer(Operator, Now),
                () => lead.MarkScheduleMoved(Operator, Now),
                () => lead.ShowBooking(Operator, Now),
                () => lead.CloseWithSpace(Operator, Now),
            },
            step => Assert.Equal("conversion.lead_already_resolved", Assert.Throws<InvalidOperationException>(step).Message));
    }

    [Fact]
    public void RevealContact_GivesTheContactOfAnOpenLead()
    {
        var lead = Request("@maria_yoga");

        var contact = lead.RevealContact();

        Assert.Equal(LeadContactKind.Telegram, contact.Kind);
        Assert.Equal("@maria_yoga", contact.Value);
    }

    [Fact]
    public void RevealContact_RefusesAClosedLead_AndALeadFromTheEarlierForm()
    {
        var closed = Request();
        closed.Dismiss(Operator, Now);
        var earlier = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);

        Assert.Equal("conversion.contact_not_kept", Assert.Throws<InvalidOperationException>(() => closed.RevealContact()).Message);
        Assert.Equal("conversion.contact_not_kept", Assert.Throws<InvalidOperationException>(() => earlier.RevealContact()).Message);
    }

    [Theory]
    [InlineData("+380 67 123 45 67", "••• 45 67")]
    [InlineData("@maria_yoga", "@m•••a")]
    public void Mask_ShowsAPhoneByItsLastFourDigits_AndAHandleByItsEnds(string raw, string expected)
    {
        Assert.True(LeadContact.TryParse(raw, out var contact));

        Assert.Equal(expected, contact.Mask());
    }

    // #7575 — an application from the board's form (DEC-312).
    [Fact]
    public void CaptureRequest_SetsRoleSpaceContactAndCity_WithNoEmailAndNoDiscipline()
    {
        var lead = ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "  Простір дихання ", "+380 67 123 45 67", " Київ ", null, Now);

        Assert.Equal(ConversionLeadRole.Owner, lead.Role);
        Assert.Equal("Простір дихання", lead.SpaceName);
        Assert.Equal("Київ", lead.City);
        Assert.Null(lead.Email);
        Assert.Null(lead.Discipline);
        Assert.Equal(LeadContactKind.Phone, lead.Contact!.Value.Kind);
        Assert.Equal(ConversionLeadStatus.Unanswered, lead.Status);
    }

    [Fact]
    public void CaptureRequest_RaisesTheEvent_WithTheRole_ButNeverTheContact()
    {
        var lead = ConversionLead.CaptureRequest(ConversionLeadRole.Teacher, "Йога в парку", "@maria_yoga", "Львів", null, Now);

        var evt = Assert.IsType<ConversionLeadCaptured>(Assert.Single(lead.DomainEvents));
        Assert.Equal(ConversionLeadRole.Teacher, evt.Role);
        Assert.Equal("Йога в парку", evt.Name);
        Assert.Null(evt.Email);
        Assert.DoesNotContain(typeof(ConversionLeadCaptured).GetProperties(), p => p.PropertyType == typeof(LeadContact) || p.PropertyType == typeof(LeadContact?));
    }

    [Theory]
    [InlineData("@Maria_Yoga", LeadContactKind.Telegram, "@maria_yoga")]
    [InlineData("+380671234567", LeadContactKind.Phone, null)]
    public void LeadContact_Parses_APhoneOrATelegramHandle(string raw, LeadContactKind kind, string? expectedValue)
    {
        Assert.True(LeadContact.TryParse(raw, out var contact));

        Assert.Equal(kind, contact.Kind);
        if (expectedValue is not null)
            Assert.Equal(expectedValue, contact.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("@ab")]
    [InlineData("maria_yoga")]
    [InlineData("Olena")]
    [InlineData("maria yoga")]
    [InlineData("not a contact at all")]
    [InlineData("12")]
    [InlineData("+380 99 000 11 22 not-a-number")]
    [InlineData("+38067abc1234567")]
    public void LeadContact_Rejects_ANonContact(string? raw)
    {
        Assert.False(LeadContact.TryParse(raw, out _));
    }

    [Theory]
    [InlineData(null, "conversion.name_required")]
    [InlineData("   ", "conversion.name_required")]
    public void CaptureRequest_Throws_WhenTheSpaceNameIsMissing(string? spaceName, string key)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ConversionLead.CaptureRequest(ConversionLeadRole.Owner, spaceName, "+380671234567", "Київ", null, Now));

        Assert.Equal(key, ex.Message);
    }

    [Fact]
    public void CaptureRequest_Throws_WhenTheContactIsInvalid()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "Простір", "nope", "Київ", null, Now));

        Assert.Equal("conversion.contact_invalid", ex.Message);
    }

    [Fact]
    public void CaptureRequest_Throws_WhenTheRoleIsNotOneOfTheThree()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ConversionLead.CaptureRequest((ConversionLeadRole)99, "Простір", "+380671234567", "Київ", null, Now));

        Assert.Equal("conversion.role_invalid", ex.Message);
    }
}

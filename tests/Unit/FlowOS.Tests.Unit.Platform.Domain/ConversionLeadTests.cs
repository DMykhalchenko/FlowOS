using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Platform.Domain.Conversion;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public class ConversionLeadTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 16, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Capture_SetsState_AndRaisesConversionLeadCaptured()
    {
        var attribution = AttributionInfo.Capture("google", "cpc", "spring", null, null, "example.com");

        var lead = ConversionLead.Capture("Margaret", "Practitioner@Example.com", "Lviv", "Yoga", attribution, Now);

        Assert.Equal("Margaret", lead.Name);
        // Email is normalized (trimmed + lower-cased) by the Email VO.
        Assert.Equal("practitioner@example.com", lead.Email.Value);
        Assert.Equal("Lviv", lead.City);
        Assert.Equal("Yoga", lead.Discipline);
        Assert.Equal(attribution, lead.Attribution);
        Assert.Equal(Now, lead.SubmittedAtUtc);

        var evt = Assert.IsType<ConversionLeadCaptured>(Assert.Single(lead.DomainEvents));
        Assert.Equal(lead.Id, evt.LeadId);
        Assert.Equal("Margaret", evt.Name);
        Assert.Equal("practitioner@example.com", evt.Email.Value);
        Assert.Equal("Lviv", evt.City);
        Assert.Equal("Yoga", evt.Discipline);
        Assert.Equal(Now, evt.SubmittedAtUtc);
    }

    [Fact]
    public void Capture_TrimsFields_AndNormalizesBlankDisciplineToNull()
    {
        var lead = ConversionLead.Capture("  Margaret  ", "you@example.com", "  Lviv  ", "   ", attribution: null, Now);

        Assert.Equal("Margaret", lead.Name);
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

        Assert.Equal(name, lead.Name);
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

        lead.Answer("danylo@example.com", resolvedAt);

        Assert.Equal(ConversionLeadStatus.Answered, lead.Status);
        Assert.Equal("danylo@example.com", lead.ResolvedBy);
        Assert.Equal(resolvedAt, lead.ResolvedAtUtc);
    }

    [Fact]
    public void Dismiss_RecordsResolver()
    {
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);
        var resolvedAt = Now.AddDays(2);

        lead.Dismiss("danylo@example.com", resolvedAt);

        Assert.Equal(ConversionLeadStatus.Dismissed, lead.Status);
        Assert.Equal("danylo@example.com", lead.ResolvedBy);
        Assert.Equal(resolvedAt, lead.ResolvedAtUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Answer_RefusesWithoutAResolver(string? resolver)
    {
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => lead.Answer(resolver!, DateTimeOffset.UtcNow));

        Assert.Equal("conversion.resolver_required", ex.Message);
    }

    [Fact]
    public void Answer_RefusesASecondResolution()
    {
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);
        lead.Answer("danylo@example.com", Now.AddDays(1));

        var ex = Assert.Throws<InvalidOperationException>(
            () => lead.Dismiss("someone.else@example.com", Now.AddDays(2)));

        Assert.Equal("conversion.lead_already_resolved", ex.Message);
        Assert.Equal(ConversionLeadStatus.Answered, lead.Status);
        Assert.Equal("danylo@example.com", lead.ResolvedBy);
    }
}

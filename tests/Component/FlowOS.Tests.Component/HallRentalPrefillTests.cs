using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Component;

// #8046 — «Одразу створити заняття» on the rental sheet opens the wizard as a personal class in the hall asked for, at the time asked.
public sealed class HallRentalPrefillTests
{
    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    private static readonly DateTimeOffset Now = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);

    private static readonly Guid StudioId = Guid.NewGuid();

    private static readonly Guid HallId = Guid.NewGuid();

    [Fact]
    public void TheHrefOfASheet_RoundTripsIntoTheModel()
    {
        var start = new DateTimeOffset(2026, 11, 11, 16, 0, 0, TimeSpan.Zero);
        var query = System.Web.HttpUtility.ParseQueryString(new Uri("http://x" + HallRentalPrefill.Href(StudioId, HallId, start, 90)).Query);

        var model = HallRentalPrefill.TryCreate(query["rentalStudio"], query["rentalHall"], query["at"], query["minutes"], Studio, Now);

        Assert.NotNull(model);
        Assert.True(model.IsSelf);
        Assert.Equal(StudioId, model.RentalStudioId);
        Assert.Equal(HallId, model.RentalHallId);
        Assert.Equal(new DateOnly(2026, 11, 11), model.Date);
        Assert.Equal(new TimeOnly(18, 0), model.Start);
        Assert.Equal(90, model.DurationMinutes);
    }

    // D52-X45: the notification offers the class only while the rented time is ahead.
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public void ARentalHref_IsStillAhead_OnlyBeforeItsStart(int minutesBeforeStart, bool ahead)
    {
        var start = new DateTimeOffset(2026, 11, 11, 16, 0, 0, TimeSpan.Zero);
        var href = HallRentalPrefill.Href(StudioId, HallId, start, 60);

        Assert.True(HallRentalPrefill.IsHref(href));
        Assert.Equal(ahead, HallRentalPrefill.IsStillAhead(href, start.AddMinutes(-minutesBeforeStart)));
    }

    [Theory]
    [InlineData("/me/feed?group=studio-relations&view=leases")]
    [InlineData("/admin/schedule/new")]
    [InlineData("/admin/schedule/new?rentalStudio=x&rentalHall=y&minutes=60")]
    public void AnotherDestination_OrOneWithNoStart_OffersNoClass(string href) => Assert.False(HallRentalPrefill.IsStillAhead(href, Now));

    [Theory]
    [InlineData(null, "2026-11-11T16:00:00Z", "60")]
    [InlineData("hall", "2026-11-11T16:00:00Z", "60")]
    [InlineData("ok", "not a time", "60")]
    [InlineData("ok", "2026-11-11T16:00:00Z", "0")]
    [InlineData("ok", "2026-11-01T16:00:00Z", "60")]
    public void ANamelessOrPastWindow_LeavesThePageItsDefault(string? hall, string? at, string? minutes)
    {
        var hallValue = hall == "ok" ? HallId.ToString() : hall;

        Assert.Null(HallRentalPrefill.TryCreate(StudioId.ToString(), hallValue, at, minutes, Studio, Now));
    }
}

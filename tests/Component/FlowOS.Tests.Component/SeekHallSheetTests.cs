// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12320 layer 2 (boards FindHallSeek / SeekHallSheet): the teacher's request. The form leaves a request only with a day, a city and a number of people; an open request shows «Продовжити» and
// «Скасувати» (no «Змінити»), and cancelling reopens the form with the old fields.
public sealed class SeekHallSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private readonly IHallSeekClient _client = Substitute.For<IHallSeekClient>();

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private IRenderedComponent<SeekHallSheet> Render(HallSeekRequestDto? open)
    {
        _client.GetOwnAsync(Teacher, Arg.Any<CancellationToken>()).Returns(open);
        Services.AddSingleton(_client);
        Services.AddSingleton<ICityReference>(JsonCityReference.FromJson(SeekPlacesTests.Table));
        var cut = Render<SeekHallSheet>(p => p.Add(x => x.Teacher, Teacher));
        cut.WaitForAssertion(() => Assert.NotNull(Dock.Current?.Keys));
        return cut;
    }

    private static HallSeekRequestDto Open() =>
        new(Guid.NewGuid(), new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)), new HallSeekPlace("lviv", null), HallSeekDuration.TwoHours,
            HallSeekArrangement.OneOff, 40_000, 7, ["comfort.shower"], null, new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void WithoutAnOpenRequest_TheFormShows_AndTheKeyIsOffUntilDayCityAndPeopleAreGiven()
    {
        var cut = Render(null);

        Assert.Single(cut.FindAll("[data-testid='hall-seek-form']"));
        Assert.False(Dock.Current!.Keys![0].Enabled);

        cut.Find("[name='hall-seek-day-Monday']").Click();
        cut.Find("[name='hall-seek-city']").Click();
        Assert.False(Dock.Current!.Keys![0].Enabled);

        cut.Find("[name='hall-seek-people']").Change("12");
        cut.WaitForAssertion(() => Assert.True(Dock.Current!.Keys![0].Enabled));
    }

    [Fact]
    public async Task Submit_SendsTheFormAsTheTeachersRequest()
    {
        var cut = Render(null);
        cut.Find("[name='hall-seek-day-Monday']").Click();
        cut.Find("[name='hall-seek-day-Wednesday']").Click();
        cut.FindAll("[name='hall-seek-city']")[1].Click();
        cut.Find("[name='hall-seek-people']").Change("12");
        cut.Find("[name='hall-seek-price']").Change("400");
        cut.Find("[name='hall-seek-need-comfort.shower']").Click();
        cut.WaitForAssertion(() => Assert.True(Dock.Current!.Keys![0].Enabled));

        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        await _client.Received(1).PublishAsync(
            Arg.Is<PublishHallSeekRequestCommand>(c => c.TeacherActorId == Teacher
                && c.When.Days == (HallSeekDays.Monday | HallSeekDays.Wednesday) && c.When.Time == new TimeOnly(19, 0)
                && c.Place.CitySlug == "lviv" && c.MaxHourPriceKopecks == 40_000 && c.People == 12 && c.Needs.SequenceEqual(new[] { "comfort.shower" })),
            Arg.Any<CancellationToken>());
    }

    // Board SeekHallSheet, «Де» (#13955): the city and the district come from the chips or from the two lists.
    [Fact]
    public async Task Submit_CarriesADistrictPickedFromTheList()
    {
        var cut = Render(null);
        cut.Find("[name='hall-seek-day-Monday']").Click();
        cut.Find("[name='hall-seek-people']").Change("12");
        cut.FindAll("[name='hall-seek-city']")[0].Click();
        cut.FindAll(".fpc-chip--more")[1].Click();
        cut.FindAll(".fps-row").Single(r => r.TextContent.Trim() == "Троєщина").Click();
        Assert.Empty(cut.FindAll(".fps-row"));
        cut.WaitForAssertion(() => Assert.True(Dock.Current!.Keys![0].Enabled));

        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        await _client.Received(1).PublishAsync(
            Arg.Is<PublishHallSeekRequestCommand>(c => c.Place.CitySlug == "kyiv" && c.Place.DistrictSlug == "troieshchyna"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ACityFromTheList_BecomesAChip_AndDropsTheOldCitysDistrict()
    {
        var cut = Render(null);
        cut.FindAll("[name='hall-seek-city']")[0].Click();
        cut.FindAll("[name='hall-seek-district']")[0].Click();
        Assert.Single(cut.FindAll("[name='hall-seek-district'][aria-checked='true']"));

        cut.FindAll(".fpc-chip--more")[0].Click();
        cut.FindAll(".fps-row").Single(r => r.TextContent.Trim() == "Одеса").Click();

        Assert.Equal("Одеса", cut.Find("[name='hall-seek-city'][aria-checked='true']").TextContent.Trim());
        Assert.Empty(cut.FindAll("[name='hall-seek-district'][aria-checked='true']"));
    }

    [Fact]
    public void AnOpenRequest_ShowsRenewAndCancel_AndNoForm()
    {
        var cut = Render(Open());

        Assert.Single(cut.FindAll("[data-testid='hall-seek-open']"));
        Assert.Empty(cut.FindAll("[data-testid='hall-seek-form']"));
        Assert.Equal(2, Dock.Current!.Keys!.Count);
    }

    [Fact]
    public async Task Cancel_WithdrawsTheRequest_AndReopensTheFormWithTheOldFields()
    {
        var cut = Render(Open());

        await cut.InvokeAsync(() => Dock.Current!.Keys![1].OnClick.InvokeAsync());

        await _client.Received(1).WithdrawAsync(Teacher, Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='hall-seek-form']")));
        Assert.Equal("7", cut.Find("[name='hall-seek-people']").GetAttribute("value"));
        Assert.Equal("400", cut.Find("[name='hall-seek-price']").GetAttribute("value"));
        Assert.Equal("true", cut.Find("[name='hall-seek-day-Tuesday']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void WithoutAnOpenRequest_TheFormStartsFromTheLastOne()
    {
        _client.GetLatestAsync(Teacher, Arg.Any<CancellationToken>()).Returns(Open());

        var cut = Render(null);

        Assert.Equal("7", cut.Find("[name='hall-seek-people']").GetAttribute("value"));
        Assert.Equal("400", cut.Find("[name='hall-seek-price']").GetAttribute("value"));
        Assert.Equal("true", cut.Find("[name='hall-seek-day-Tuesday']").GetAttribute("aria-pressed"));
        Assert.Equal("true", cut.Find("[name='hall-seek-need-comfort.shower']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task Renew_ExtendsTheOpenRequest()
    {
        var cut = Render(Open());

        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        await _client.Received(1).RenewAsync(Teacher, Arg.Any<CancellationToken>());
    }
}

// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #13771, boards BookedKeep and BookedKept — the block itself: what it lists, what one press sends, and what stands after it.
public sealed class AfterBookingQuestionTests : FlowOSTestContext
{
    private static readonly PlatformActorId Person = new(Guid.NewGuid());
    private static readonly Guid Slot = Guid.NewGuid();

    private static readonly AfterBookingRow Discipline = new(AfterBookingRowKind.Discipline, "Vinyasa", Guid.NewGuid(), "Віньяса");
    private static readonly AfterBookingRow Teacher = new(AfterBookingRowKind.Teacher, "t", Guid.NewGuid(), "Марія Бондар");

    private readonly IAfterBookingClient _client = Substitute.For<IAfterBookingClient>();
    private readonly List<IReadOnlyList<AfterBookingRow>> _saved = [];
    private IReadOnlyList<AfterBookingRow> _failing = [];

    public AfterBookingQuestionTests()
    {
        _client.GetMissingAsync(Person, Slot, Arg.Any<CancellationToken>()).Returns([Discipline, Teacher]);
        _client.SaveAsync(Person, Arg.Any<IReadOnlyList<AfterBookingRow>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _saved.Add(call.ArgAt<IReadOnlyList<AfterBookingRow>>(1));
            return _failing;
        });
        Services.AddSingleton(_client);
    }

    // For the three places that draw the block: whoever booked has this one row to save.
    internal static IAfterBookingClient AsksAboutTheTeacher()
    {
        var client = Substitute.For<IAfterBookingClient>();
        client.GetMissingAsync(Arg.Any<PlatformActorId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([Teacher]);
        return client;
    }

    private IRenderedComponent<AfterBookingQuestion> Render(AfterBookingState? state = null, bool signedIn = true)
    {
        var auth = AddAuthorization();
        if (signedIn)
        {
            auth.SetAuthorized("student");
            auth.SetClaims(new Claim(FlowClaimTypes.PlatformActorId, Person.Value.ToString()));
        }

        return Render<AfterBookingQuestion>(p => p.Add(x => x.State, state ?? new AfterBookingState()).Add(x => x.SlotId, Slot));
    }

    [Fact]
    public void TheMissingRows_AreListed_EveryOneTicked_AndTheQuestionIsRemembered()
    {
        var cut = Render();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[role=checkbox][aria-checked=true]").Count));
        Assert.Equal(["Віньяса", "Марія Бондар"], cut.FindAll(".abq-name").Select(e => e.TextContent));
        _client.Received(1).RememberAskedAsync(Person, Arg.Is<IReadOnlyList<AfterBookingRow>>(r => r.Count == 2), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AGuest_IsAskedNothing()
    {
        var cut = Render(signedIn: false);

        Assert.Empty(cut.Markup.Trim());
        _client.DidNotReceiveWithAnyArgs().GetMissingAsync(default, default, default);
    }

    [Fact]
    public async Task OnePress_SavesTheTickedRows_AndSaysWhatWasSaved()
    {
        var cut = Render();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".abq-save")));

        await cut.FindAll("[role=checkbox]")[0].ClickAsync(new());
        Assert.Equal("false", cut.FindAll("[role=checkbox]")[0].GetAttribute("aria-checked"));
        await cut.Find(".abq-save").ClickAsync(new());

        Assert.Equal([Teacher], Assert.Single(_saved));
        Assert.Equal("Марія Бондар", cut.Find("[role=status] .abq-what").TextContent);
        Assert.Empty(cut.FindAll(".abq-save"));
    }

    [Fact]
    public async Task ARowThatWasNotSaved_StaysTicked_AndIsNamed()
    {
        _failing = [Teacher];
        var cut = Render();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".abq-save")));

        await cut.Find(".abq-save").ClickAsync(new());

        Assert.Equal(["Марія Бондар"], cut.FindAll(".abq-name").Select(e => e.TextContent));
        Assert.Contains("Марія Бондар", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NotNow_ClosesTheQuestion_AndSavesNothing()
    {
        var state = new AfterBookingState();
        var cut = Render(state);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".abq-later")));

        await cut.Find(".abq-later").ClickAsync(new());

        Assert.Empty(cut.FindAll("[data-block=after-booking]"));
        Assert.Empty(_saved);
    }

    [Fact]
    public void TheSameState_DrawnAgain_DoesNotReadASecondTime()
    {
        var state = new AfterBookingState();
        var first = Render(state);
        first.WaitForAssertion(() => Assert.NotEmpty(first.FindAll(".abq-save")));

        var again = Render<AfterBookingQuestion>(p => p.Add(x => x.State, state).Add(x => x.SlotId, Slot));

        again.WaitForAssertion(() => Assert.NotEmpty(again.FindAll(".abq-save")));
        _client.Received(1).GetMissingAsync(Person, Slot, Arg.Any<CancellationToken>());
    }
}

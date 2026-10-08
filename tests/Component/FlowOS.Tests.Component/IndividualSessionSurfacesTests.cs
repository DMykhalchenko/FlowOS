// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6767 — an individual session has ONE seat, so the fill indicator, «N з M» and the waitlist say nothing
// about it. Each surface is asserted against a GROUP control rendered by the same component with the same
// data: a "no dots / no label" assertion alone would pass on a component that never learned the type.
// The copy is asserted in Ukrainian — the language the surfaces are written in — not the invariant culture.
public sealed class IndividualSessionSurfacesTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(1);

    private static FeedEventItemDto Item(bool individual) => new(
        Guid.NewGuid(), "Практика", Start, Start.AddHours(1), "Простір Ко", "Марія Лис",
        CapacityTotal: 1, CapacityBooked: 0, IsIndividual: individual);

    private static void InUkrainian(Action body)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var uk = new CultureInfo("uk");
        CultureInfo.CurrentCulture = uk;
        CultureInfo.CurrentUICulture = uk;
        try
        {
            body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    // ── FlowCard (the feed row, and the calendar's Week row) ─────────────────────────────────────────

    [Fact]
    public void FlowCard_IndividualSession_ShowsTheTypeWord_InPlaceOfTheMeter()
    {
        InUkrainian(() =>
        {
            var cut = Render<FlowCard>(p => p.Add(c => c.Item, Item(individual: true)).Add(c => c.OnOpen, EventCallback.Empty));

            Assert.Equal("Індивідуальне заняття", cut.Find(".fc-cap-individual").TextContent.Trim());
            Assert.Empty(cut.FindAll(".fc-dot"));
            Assert.Empty(cut.FindAll(".fc-cap-count"));
            Assert.Empty(cut.FindAll(".fc-cap-full"));
        });
    }

    [Fact]
    public void FlowCard_GroupClass_WithTheSameData_KeepsItsMeter()
    {
        InUkrainian(() =>
        {
            var cut = Render<FlowCard>(p => p.Add(c => c.Item, Item(individual: false)).Add(c => c.OnOpen, EventCallback.Empty));

            Assert.Empty(cut.FindAll(".fc-cap-individual"));
            Assert.Equal(6, cut.FindAll(".fc-dot").Count);
            Assert.Equal("0/1", cut.Find(".fc-cap-count").TextContent.Trim());
        });
    }

    // ── CalendarDayRow ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void CalendarDayRow_WithATypeLabel_DrawsItUnderTheTime()
    {
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Марія Лис")
            .Add(c => c.Time, "17:00")
            .Add(c => c.TypeLabel, "Індивідуальне")
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Equal("17:00", cut.Find(".cdr-side .cdr-time").TextContent);
        Assert.Equal("Індивідуальне", cut.Find(".cdr-side .cdr-type").TextContent);
    }

    [Fact]
    public void CalendarDayRow_WithoutATypeLabel_DrawsNone()
    {
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Марія Лис")
            .Add(c => c.Time, "17:00")
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Equal("17:00", cut.Find(".cdr-time").TextContent);
        Assert.Empty(cut.FindAll(".cdr-type"));
    }

    // ── FlowFillDots (the public classes page's indicator) ───────────────────────────────────────────

    [Theory]
    [InlineData(0, ".ffd-individual", "Індивідуальне заняття")]
    [InlineData(1, ".ffd-full", "Заповнено")]
    public void FlowFillDots_IndividualSession_SaysTheTypeWord_OrFull_NeverDotsAndARatio(int booked, string selector, string text)
    {
        InUkrainian(() =>
        {
            var cut = Render<FlowFillDots>(p => p.Add(c => c.Booked, booked).Add(c => c.Capacity, 1).Add(c => c.Individual, true));

            Assert.Equal(text, cut.Find(selector).TextContent.Trim());
            Assert.Empty(cut.FindAll(".ffd-dot"));
            Assert.Empty(cut.FindAll(".ffd-ratio"));
        });
    }

    [Fact]
    public void FlowFillDots_GroupClass_WithTheSameNumbers_KeepsDotsAndRatio()
    {
        InUkrainian(() =>
        {
            var cut = Render<FlowFillDots>(p => p.Add(c => c.Booked, 0).Add(c => c.Capacity, 1));

            Assert.Equal(6, cut.FindAll(".ffd-dot").Count);
            Assert.Equal("0 з 1", cut.Find(".ffd-ratio").TextContent.Trim());
            Assert.Empty(cut.FindAll(".ffd-individual"));
        });
    }

    // ── SlotDetail (the host's sheet) ────────────────────────────────────────────────────────────────

    private void UseHostClients(SignUpListView? signUps, bool signUpsThrow = false)
    {
        // Unconfigured NSubstitute answers a Task<bool> with false and a Task<T?> with null: "no conflict, no extra
        // host detail" — everything SlotDetail reads on load, so any other call would be a regression, not a gap.
        Services.AddScoped(_ => Substitute.For<IScheduleAdminClient>());
        var client = Substitute.For<ISignUpListClient>();
        if (signUpsThrow)
            client.GetAsync(Arg.Any<Guid>(), Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
                .Returns<Task<SignUpListView?>>(_ => throw new InvalidOperationException("boom"));
        else
            client.GetAsync(Arg.Any<Guid>(), Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(signUps);
        Services.AddScoped(_ => client);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSlotDetail(string eventType, int capacity)
    {
        var slot = new ScheduleSlotDto(Guid.NewGuid(), "Практика", Start, Start.AddHours(1), capacity, "BookingOpen", eventType);
        var viewer = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Host")], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(viewer)))
            .AddChildContent<SlotDetail>(cps => cps
                .Add(p => p.Slot, slot)
                .Add(p => p.TenantId, Guid.NewGuid())
                .Add(p => p.StatusLabel, "Запис відкрито")));
    }

    private static string FactValue(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label)
        => cut.FindAll(".sld-where-row")
            .Single(r => r.QuerySelector(".sld-where-label")!.TextContent == label)
            .QuerySelector(".sld-where-value")!.TextContent;

    [Fact]
    public void SlotDetail_IndividualSession_ShowsTheParticipantByName_NotTheCapacity()
    {
        InUkrainian(() =>
        {
            UseHostClients(new SignUpListView([new SignUpEntry(Guid.NewGuid(), "Марія Лис", null, null, true)], []));

            var cut = RenderSlotDetail(nameof(ScheduleEventType.Individual), capacity: 1);

            cut.WaitForAssertion(() => Assert.Equal("Марія Лис", FactValue(cut, "Учасник")));
            Assert.DoesNotContain(cut.FindAll(".sld-where-label"), l => l.TextContent == "Місць");
        });
    }

    [Fact]
    public void SlotDetail_IndividualSession_WithNobodyBooked_SaysTheSeatIsFree()
    {
        InUkrainian(() =>
        {
            UseHostClients(new SignUpListView([], []));

            var cut = RenderSlotDetail(nameof(ScheduleEventType.Individual), capacity: 1);

            cut.WaitForAssertion(() => Assert.Equal("Вільно", FactValue(cut, "Учасник")));
        });
    }

    // An unknown is not a free seat: a refused or failed read must not be drawn as «Вільно».
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SlotDetail_IndividualSession_WhenTheListIsUnreadable_DoesNotClaimTheSeatIsFree(bool read_throws)
    {
        InUkrainian(() =>
        {
            UseHostClients(signUps: null, signUpsThrow: read_throws);

            var cut = RenderSlotDetail(nameof(ScheduleEventType.Individual), capacity: 1);

            cut.WaitForAssertion(() => Assert.Contains("Практика", cut.Markup));
            cut.WaitForAssertion(() => Assert.Equal("—", FactValue(cut, "Учасник")));
        });
    }

    [Fact]
    public void SlotDetail_GroupClass_KeepsItsCapacityRow_AndNeverAsksForTheSignUps()
    {
        InUkrainian(() =>
        {
            UseHostClients(new SignUpListView([], []));

            var cut = RenderSlotDetail(nameof(ScheduleEventType.Class), capacity: 12);

            cut.WaitForAssertion(() => Assert.Equal("12", FactValue(cut, "Місць")));
            Assert.DoesNotContain(cut.FindAll(".sld-where-label"), l => l.TextContent == "Учасник");
            Services.GetRequiredService<ISignUpListClient>().DidNotReceiveWithAnyArgs()
                .GetAsync(default, default!, default);
        });
    }
}

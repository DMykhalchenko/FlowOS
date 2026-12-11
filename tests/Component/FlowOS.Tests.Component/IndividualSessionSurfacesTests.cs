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
}

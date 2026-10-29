// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Integrations;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class IcalSlotRendererTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 14, 16, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private static PublicSlotDetail Slot(string format = "InPerson", string? instructor = "Марія Бондар") =>
        new(Guid.NewGuid(), "Вечірня віньяса", Start, Start.AddMinutes(75), 12, 11, "Простір Дихання", Tenant,
            SlotOwner.Studio(Tenant), 35000, InstructorName: instructor, Format: format);

    [Fact]
    public void Render_WritesOneEvent_WithTheClassTimesInUtc()
    {
        var ics = IcalSlotRenderer.Render(Slot());

        Assert.Equal(1, ics.Split("BEGIN:VEVENT").Length - 1);
        Assert.Contains("DTSTART:20261014T160000Z", ics);
        Assert.Contains("DTEND:20261014T171500Z", ics);
        Assert.Contains("STATUS:CONFIRMED", ics);
    }

    [Fact]
    public void Render_NamesTheStudioAsTheLocation_AndTheTeacherInTheDescription()
    {
        var ics = IcalSlotRenderer.Render(Slot());

        Assert.Contains("LOCATION:Простір Дихання", ics);
        Assert.Contains("DESCRIPTION:Марія Бондар · Простір Дихання", ics);
    }

    [Fact]
    public void Render_SaysOnlineForAnOnlineClass_AndCarriesNoLink()
    {
        var ics = IcalSlotRenderer.Render(Slot("Online"));

        Assert.Contains("LOCATION:Online", ics);
        Assert.DoesNotContain("http", ics);
    }

    [Fact]
    public void Render_CarriesNoPriceOrBookerField()
    {
        // DTSTAMP is the wall clock at render time, so its digits can spell any number — leave it out.
        var ics = string.Join("\r\n", IcalSlotRenderer.Render(Slot()).Split("\r\n").Where(l => !l.StartsWith("DTSTAMP:")));

        Assert.DoesNotContain("350", ics);
        Assert.DoesNotContain("ATTENDEE", ics);
    }
}

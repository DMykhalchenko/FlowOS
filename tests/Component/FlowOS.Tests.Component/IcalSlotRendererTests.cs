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
    private static readonly DateTimeOffset Now = new(2026, 10, 13, 9, 30, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    // A fixed id: the UID carries it, and a random one can contain «350» and trip the no-price assertion (#9419).
    private static readonly Guid SlotId = new("a1b2c3d4-0000-4000-8000-000000000001");

    private static PublicSlotDetail Slot(string format = "InPerson", string? instructor = "Марія Бондар") =>
        new(SlotId, "Вечірня віньяса", Start, Start.AddMinutes(75), 12, 11, "Простір Дихання", Tenant,
            SlotOwner.Studio(Tenant), 35000, InstructorName: instructor, Format: format);

    [Fact]
    public void Render_WritesOneEvent_WithTheClassTimesInUtc()
    {
        var ics = IcalSlotRenderer.Render(Slot(), Now);

        Assert.Equal(1, ics.Split("BEGIN:VEVENT").Length - 1);
        Assert.Contains("DTSTART:20261014T160000Z", ics);
        Assert.Contains("DTEND:20261014T171500Z", ics);
        Assert.Contains("DTSTAMP:20261013T093000Z", ics);
        Assert.Contains("STATUS:CONFIRMED", ics);
    }

    [Fact]
    public void Render_NamesTheStudioAsTheLocation_AndTheTeacherInTheDescription()
    {
        var ics = IcalSlotRenderer.Render(Slot(), Now);

        Assert.Contains("LOCATION:Простір Дихання", ics);
        Assert.Contains("DESCRIPTION:Марія Бондар · Простір Дихання", ics);
    }

    // #12032 — with the studio's address known, the place is the name and the address, the line the booking page routes to.
    [Fact]
    public void Render_WithTheStudiosAddress_NamesTheStudioAndTheAddressAsTheLocation()
    {
        var nap = new StudioNapProfile("Простір Дихання", "вул. Хрещатик, 1", "Київ", null, null);

        var ics = IcalSlotRenderer.Render(Slot(), Now, nap: nap).Replace("\r\n ", string.Empty);

        Assert.Contains("LOCATION:Простір Дихання\\, вул. Хрещатик\\, 1\\, Київ", ics);
    }

    [Fact]
    public void Render_ForAnOnlineClass_SaysOnline_EvenWithTheStudiosAddress()
    {
        var nap = new StudioNapProfile("Простір Дихання", "вул. Хрещатик, 1", "Київ", null, null);

        Assert.Contains("LOCATION:Online", IcalSlotRenderer.Render(Slot("Online"), Now, nap: nap));
    }

    // #9046 layer 3 — a guest's personal link goes into the file only when the caller states one.
    [Fact]
    public void Render_WithAPersonalLink_CarriesItAsTheUrlAndInTheDescription()
    {
        var ics = IcalSlotRenderer.Render(Slot(), Now, "https://flowos.in.ua/b/tok");

        Assert.Contains("URL:https://flowos.in.ua/b/tok", ics);
        Assert.Contains("https://flowos.in.ua/b/tok", ics);
        Assert.Contains("DESCRIPTION:Марія Бондар · Простір Дихання\\n", ics);
    }

    // RFC 5545 folds a long line at 75 octets with CRLF + a space; a reader (a calendar app) unfolds before it looks.
    private static string Unfold(string ics) => ics.Replace("\r\n ", string.Empty);

    // D52-X53 (#11913) — the file names the class in FlowOS, so the calendar reminds and opens it.
    [Fact]
    public void Render_WithAClassLink_CarriesItInTheDescriptionAndAsTheUrl()
    {
        var ics = Unfold(IcalSlotRenderer.Render(Slot(), Now, classLinkUrl: $"https://flowos.in.ua/me/event/{SlotId}"));

        Assert.Contains($"DESCRIPTION:Марія Бондар · Простір Дихання\\nhttps://flowos.in.ua/me/event/{SlotId}", ics);
        Assert.Contains($"URL:https://flowos.in.ua/me/event/{SlotId}", ics);
    }

    [Fact]
    public void Render_WithBothLinks_PutsTheClassFirst_AndKeepsTheGuestsOwnAsTheUrl()
    {
        var ics = Unfold(IcalSlotRenderer.Render(Slot(), Now, "https://flowos.in.ua/b/tok", $"https://flowos.in.ua/me/event/{SlotId}"));

        Assert.Contains($"\\nhttps://flowos.in.ua/me/event/{SlotId}\\nhttps://flowos.in.ua/b/tok", ics);
        Assert.Contains("URL:https://flowos.in.ua/b/tok", ics);
        Assert.DoesNotContain($"URL:https://flowos.in.ua/me/event/{SlotId}", ics);
    }

    [Fact]
    public void Render_WithoutAPersonalLink_CarriesNoUrl()
    {
        Assert.DoesNotContain("URL:", IcalSlotRenderer.Render(Slot(), Now));
    }

    [Fact]
    public void Render_SaysOnlineForAnOnlineClass_AndCarriesNoLink()
    {
        var ics = IcalSlotRenderer.Render(Slot("Online"), Now);

        Assert.Contains("LOCATION:Online", ics);
        Assert.DoesNotContain("http", ics);
    }

    [Fact]
    public void Render_CarriesNoPriceOrBookerField()
    {
        var ics = IcalSlotRenderer.Render(Slot(), Now);

        Assert.DoesNotContain("350", ics);
        Assert.DoesNotContain("ATTENDEE", ics);
    }
}

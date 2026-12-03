// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Integrations;
using FlowOS.Web.Presentation;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X53 (#11913) — the file a guest's «Apple» and «Outlook» rows download names the class in FlowOS, so the calendar
// reminds and opens it. The renderer is covered by IcalSlotRendererTests; this is the wiring: the endpoint states the link.
public sealed class IcalSlotEndpointTests
{
    private static readonly DateTimeOffset Start = new(2099, 10, 14, 16, 0, 0, TimeSpan.Zero);
    private static readonly Guid SlotId = new("a1b2c3d4-0000-4000-8000-000000000002");

    private sealed class FixedOrigin(string origin) : IPublicOrigin
    {
        public string Origin(string requestBaseUri) => origin;

        public string BaseUri(string requestBaseUri) => origin + "/";
    }

    private static async Task<string> GetFileAsync(string? token = null, StudioNapProfile? nap = null)
    {
        var tenant = TenantId.New();
        var slot = new PublicSlotDetail(SlotId, "Вечірня віньяса", Start, Start.AddMinutes(75), 12, 11, "Простір Дихання", tenant,
            SlotOwner.Studio(tenant), 35000, InstructorName: "Марія Бондар", Format: "InPerson");
        var schedule = Substitute.For<IPublicScheduleClient>();
        schedule.GetSlotDetailAsync("demo", SlotId, Arg.Any<CancellationToken>()).Returns(new PublicSlotLookup(slot, false));
        schedule.GetStudioNapProfileAsync("demo", Arg.Any<CancellationToken>()).Returns(nap);
        var links = Substitute.For<IBookingPersonalLinkClient>();
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("flowos.in.ua");

        var result = await IcalSlotEndpoints.HandleAsync(
            "demo", SlotId, token, http, schedule, links, new FixedOrigin("https://flowos.in.ua"), TimeProvider.System,
            CancellationToken.None);

        var file = Assert.IsType<FileContentHttpResult>(result);
        return System.Text.Encoding.UTF8.GetString(file.FileContents.Span).Replace("\r\n ", string.Empty);
    }

    [Fact]
    public async Task TheFile_CarriesTheAbsoluteLinkToTheClass_InTheDescriptionAndAsTheUrl()
    {
        var ics = await GetFileAsync();

        Assert.Contains($"\\nhttps://flowos.in.ua/me/event/{SlotId}", ics);
        Assert.Contains($"URL:https://flowos.in.ua/me/event/{SlotId}", ics);
    }

    [Fact]
    public async Task ATokenThatNamesNoBookingOfTheClass_AddsNoPersonalLink()
    {
        var ics = await GetFileAsync("not-a-booking");

        Assert.DoesNotContain("/b/", ics);
        Assert.Contains($"/me/event/{SlotId}", ics);
    }

    // #12032 — the endpoint reads the studio's address, so Apple and Outlook get the same place as the Google link.
    [Fact]
    public async Task TheFile_NamesTheStudiosAddressAsTheLocation()
    {
        var ics = await GetFileAsync(nap: new StudioNapProfile("Простір Дихання", "вул. Хрещатик, 1", "Київ", null, null));

        Assert.Contains("LOCATION:Простір Дихання\\, вул. Хрещатик\\, 1\\, Київ", ics);
    }
}

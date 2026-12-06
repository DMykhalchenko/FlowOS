// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using WidgetAggregate = FlowOS.Modules.Booking.Domain.Entities.BookingWidgetSettings;
using WidgetGroup = FlowOS.Web.Components.Shared.Settings.BookingWidgetSettings;

namespace FlowOS.Tests.Component;

// #7249 — the «Віджет запису» group in Settings → Інтеграції, against its spec's states
// (docs/ui/components/BookingWidgetSettings/spec.md): Pro-locked shows one locked row and nothing to
// change; with no site there is no code to copy; each row commits itself; a refusal keeps what was
// entered and says why; a refused colour leaves the previous one in force. Assertions key on the
// invariant (English) resx values, as the peer settings-body tests do.
public sealed class BookingWidgetSettingsTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private readonly IBookingWidgetSettingsClient _client = Substitute.For<IBookingWidgetSettingsClient>();

    public BookingWidgetSettingsTests()
    {
        Services.AddSingleton(_client);
    }

    private static BookingWidgetSettingsDto Settings(
        string colour = "#495e30", string ink = WidgetColour.LightInk,
        WidgetFirstStep firstStep = WidgetFirstStep.Discipline, params string[] origins) =>
        new(origins, colour, ink, firstStep);

    private IRenderedComponent<WidgetGroup> RenderGroup(bool isPro, BookingWidgetSettingsDto settings, string? slug = "sintez")
    {
        _client.GetAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(new BookingWidgetSettingsView(isPro, slug, settings));
        var cut = Render<WidgetGroup>(p => p.Add(c => c.Tenant, Tenant));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bws-skeleton")));
        return cut;
    }

    private static string Text(IRenderedComponent<WidgetGroup> cut) => string.Concat(cut.Nodes.Select(n => n.TextContent));

    [Fact]
    public void NoTenant_RendersNothing()
    {
        var cut = Render<WidgetGroup>(p => p.Add(c => c.Tenant, null));

        Assert.Empty(cut.Markup.Trim());
        _client.DidNotReceive().GetAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void NonPro_ShowsTheLockedRow_AndNothingToChange()
    {
        var cut = RenderGroup(isPro: false, Settings(origins: "https://studio.example"));

        Assert.Contains("The booking widget is available on the Pro plan", Text(cut));
        Assert.Contains(cut.FindAll("a.asr"), a => a.GetAttribute("href") == "/admin/settings/billing/plans");
        Assert.Empty(cut.FindAll(".bws-chip"));
        Assert.Empty(cut.FindAll(".bws-snippet"));
        Assert.Empty(cut.FindAll(".bws-add"));
    }

    // Taking a site away is the one change a lapsed studio may still make, so its list must stay reachable
    // under the lock — and without an undo, because putting a site back needs the plan.
    [Fact]
    public void NonPro_WithDeclaredSites_CanStillRemoveOne_ButIsOfferedNoUndo()
    {
        var cut = RenderGroup(isPro: false, Settings(origins: "https://studio.example"));
        _client.RemoveOriginAsync(Tenant, "https://studio.example", Arg.Any<CancellationToken>()).Returns(Settings());

        cut.Find(".bws-list .bws-key").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".bws-list"));
            Assert.Empty(cut.FindAll(".bws-undo"));
            Assert.Contains("The booking widget is available on the Pro plan", Text(cut));
        });
    }

    [Fact]
    public void AnUndoThatIsRefused_KeepsTheUndoRow_AndSaysItDidNotSave()
    {
        var cut = RenderGroup(isPro: true, Settings(origins: "https://studio.example"));
        _client.RemoveOriginAsync(Tenant, "https://studio.example", Arg.Any<CancellationToken>()).Returns(Settings());
        _client.AddOriginAsync(Tenant, "https://studio.example", Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException(WidgetAggregate.OriginLimitError));
        cut.Find(".bws-list .bws-key").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bws-undo")));

        cut.Find(".bws-undo .bws-key").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".bws-undo"));
            Assert.Contains("Couldn't save. Try again.", Text(cut));
        });
    }

    // A change made while another row's write is still in flight is queued, not dropped.
    [Fact]
    public async Task AChangeMadeDuringAnotherWrite_IsStillSaved()
    {
        var cut = RenderGroup(isPro: true, Settings(origins: "https://studio.example"));
        var slow = new TaskCompletionSource<BookingWidgetSettingsDto>();
        _client.SetColourAsync(Tenant, "#7a4a66", Arg.Any<CancellationToken>()).Returns(slow.Task);
        _client.SetFirstStepAsync(Tenant, WidgetFirstStep.Teacher, Arg.Any<CancellationToken>())
            .Returns(Settings("#7a4a66", firstStep: WidgetFirstStep.Teacher, origins: "https://studio.example"));

        cut.FindAll(".bws-chip").Single(c => c.TextContent.Contains("Plum")).Click();
        var second = cut.InvokeAsync(() => cut.FindAll(".bws-row .seg-item")[1].Click());
        slow.SetResult(Settings("#7a4a66", origins: "https://studio.example"));

        cut.WaitForAssertion(() =>
            _client.Received(1).SetFirstStepAsync(Tenant, WidgetFirstStep.Teacher, Arg.Any<CancellationToken>()));
        await second.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void ProWithNoSite_OffersTheAddRow_AndAStateLineInsteadOfTheCode()
    {
        var cut = RenderGroup(isPro: true, Settings());

        Assert.Contains("Add a site", Text(cut));
        Assert.Contains("Add a site to get the code", Text(cut));
        Assert.Empty(cut.FindAll(".bws-snippet"));
        Assert.Equal(7, cut.FindAll(".bws-chip").Count);
    }

    [Fact]
    public void Ready_ShowsSitesTheSelectedPresetThePreviewAndTheSnippet()
    {
        var cut = RenderGroup(isPro: true,
            Settings("#c08a7a", WidgetColour.DarkInk, WidgetFirstStep.Teacher, "https://studio.example", "https://www.studio.example"));

        Assert.Equal(2, cut.FindAll(".bws-list .bws-row").Count);
        var selected = Assert.Single(cut.FindAll(".bws-chip[aria-checked=true]"));
        Assert.Contains("Sakura", selected.TextContent);
        var preview = cut.Find(".bws-trigger");
        Assert.Equal("#c08a7a", preview.GetAttribute("data-fill"));
        Assert.Equal("#c08a7a", preview.QuerySelector("rect")!.GetAttribute("fill"));
        Assert.Contains("bws-trigger--dark-ink", preview.ClassList);

        var snippet = cut.Find(".bws-snippet").TextContent;
        Assert.Contains("/embed/v1/booking-door.js", snippet);
        Assert.Contains("<booking-door studio=\"sintez\"></booking-door>", snippet);
        // Neither the colour nor the step order is in the snippet: changing them needs no re-paste.
        Assert.DoesNotContain("#c08a7a", snippet);
        Assert.DoesNotContain("Teacher", snippet, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ACustomColour_SelectsTheCustomChip_NotAPreset()
    {
        var cut = RenderGroup(isPro: true, Settings("#224466", WidgetColour.LightInk, origins: "https://studio.example"));

        var selected = Assert.Single(cut.FindAll(".bws-chip[aria-checked=true]"));
        Assert.Contains("Custom", selected.TextContent);
        Assert.Equal("#224466", cut.Find("input[name=widget-colour]").GetAttribute("value"));
    }

    [Fact]
    public void AddingASite_CommitsThatRowAlone_AndShowsTheStoredOrigin()
    {
        var cut = RenderGroup(isPro: true, Settings());
        _client.AddOriginAsync(Tenant, "https://studio.example/schedule", Arg.Any<CancellationToken>())
            .Returns(Settings(origins: "https://studio.example"));

        cut.Find(".bws-add").Click();
        cut.Find("input[name=widget-site]").Change("https://studio.example/schedule");
        cut.FindAll(".bws-row--edit .bws-key--confirm").Single().Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("https://studio.example", cut.Find(".bws-list .bws-row-val").TextContent);
            Assert.Empty(cut.FindAll("input[name=widget-site]"));
            Assert.NotEmpty(cut.FindAll(".bws-snippet"));
        });
    }

    [Theory]
    [InlineData(WidgetOrigin.InvalidError, "Enter your site's address as https://your-site")]
    [InlineData(WidgetAggregate.OriginDuplicateError, "This site is already added")]
    public void ARefusedSite_KeepsTheFieldOpenWithWhatWasTyped_AndSaysWhy(string refusal, string message)
    {
        var cut = RenderGroup(isPro: true, Settings());
        _client.AddOriginAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException(refusal));

        cut.Find(".bws-add").Click();
        cut.Find("input[name=widget-site]").Change("http://studio.example");
        cut.FindAll(".bws-row--edit .bws-key--confirm").Single().Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(message, cut.Find("#bws-site-error").TextContent);
            var field = cut.Find("input[name=widget-site]");
            Assert.Equal("http://studio.example", field.GetAttribute("value"));
            Assert.Equal("true", field.GetAttribute("aria-invalid"));
        });
    }

    [Fact]
    public void RemovingASite_OffersAnUndoThatPutsItBack()
    {
        var cut = RenderGroup(isPro: true, Settings(origins: "https://studio.example"));
        _client.RemoveOriginAsync(Tenant, "https://studio.example", Arg.Any<CancellationToken>()).Returns(Settings());
        _client.AddOriginAsync(Tenant, "https://studio.example", Arg.Any<CancellationToken>())
            .Returns(Settings(origins: "https://studio.example"));

        var remove = cut.Find(".bws-list .bws-key");
        Assert.Equal("Remove https://studio.example", remove.GetAttribute("aria-label"));
        remove.Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bws-list .bws-row")));

        cut.Find(".bws-undo .bws-key").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".bws-list .bws-row"));
            Assert.Empty(cut.FindAll(".bws-undo"));
        });
    }

    private IRenderedComponent<WidgetGroup> RenderWithQuota(BookingWidgetSettingsDto settings, int limit, int used)
    {
        _client.GetAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(new BookingWidgetSettingsView(true, "sintez", settings, new FlowOS.Modules.Booking.Application.Quotas.WidgetSiteQuotaReading(limit, used)));
        var cut = Render<WidgetGroup>(p => p.Add(c => c.Tenant, Tenant));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bws-skeleton")));
        return cut;
    }

    // Board WidgetSettingsLimit (D52-X66d (2)): without Pro the widget works on one site — the counter stands in the «Сайти» head and, at the limit, «+ Додати» gives way to an amber row.
    [Fact]
    public void WithoutProButWithinTheLimit_TheCounterStandsBesideAdd()
    {
        var cut = RenderWithQuota(Settings(), limit: 1, used: 0);

        Assert.Equal("0 of 1 · without Pro", cut.Find("[data-testid=widget-quota]").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll(".bws-add"));
        Assert.Empty(cut.FindAll("[data-testid=widget-quota-card]"));
    }

    [Fact]
    public void AtTheFreeLimit_TheAmberRowReplacesAdd_AndBothKeysLeadToTheTariff()
    {
        var cut = RenderWithQuota(Settings(origins: "https://studio.example"), limit: 1, used: 1);

        Assert.Equal("1 of 1 · without Pro", cut.Find("[data-testid=widget-quota]").TextContent.Trim());
        Assert.Empty(cut.FindAll(".bws-add"));
        var card = cut.Find("[data-testid=widget-quota-card]");
        Assert.Contains("Without Pro — the button works on one site", card.TextContent);
        Assert.All(card.QuerySelectorAll("a"), a => Assert.Equal("/admin/settings/billing/plans", a.GetAttribute("href")));
        Assert.NotEmpty(cut.FindAll(".bws-chip"));
    }

    [Fact]
    public void ASiteRefusedAtTheLimit_ShowsTheAmberRow_NotASaveFailure()
    {
        var cut = RenderWithQuota(Settings(origins: "https://studio.example"), limit: 2, used: 1);
        _client.AddOriginAsync(Tenant, "https://second.example", Arg.Any<CancellationToken>())
            .Returns<Task<BookingWidgetSettingsDto>>(_ => throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Platform.QuotaExceededWidgetSites));

        cut.Find(".bws-add").Click();
        cut.Find("input[name=widget-site]").Change("https://second.example");
        cut.FindAll(".bws-row--edit .bws-key").Last().Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=widget-quota-card]")));
        Assert.Empty(cut.FindAll(".bws-error"));
    }

    [Fact]
    public void AtTheSiteLimit_TheAddRowBecomesAStateLine()
    {
        var sites = Enumerable.Range(0, WidgetAggregate.MaxOrigins).Select(i => $"https://site{i}.example").ToArray();

        var cut = RenderGroup(isPro: true, Settings(origins: sites));

        Assert.Empty(cut.FindAll(".bws-add"));
        Assert.Contains("You can add up to five sites", Text(cut));
    }

    [Fact]
    public void PickingAPreset_CommitsIt_AndThePreviewFollows()
    {
        var cut = RenderGroup(isPro: true, Settings(origins: "https://studio.example"));
        _client.SetColourAsync(Tenant, "#3a5466", Arg.Any<CancellationToken>())
            .Returns(Settings("#3a5466", origins: "https://studio.example"));

        cut.FindAll(".bws-chip").Single(c => c.TextContent.Contains("Indigo")).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Indigo", Assert.Single(cut.FindAll(".bws-chip[aria-checked=true]")).TextContent);
            Assert.Equal("#3a5466", cut.Find(".bws-trigger").GetAttribute("data-fill"));
        });
    }

    [Fact]
    public void ARefusedCustomColour_LeavesThePreviousColourInForce_AndSaysWhy()
    {
        var cut = RenderGroup(isPro: true, Settings(origins: "https://studio.example"));
        _client.SetColourAsync(Tenant, "#5e7a3f", Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException(WidgetColour.LowContrastError));

        cut.FindAll(".bws-chip").Single(c => c.TextContent.Contains("Custom")).Click();
        cut.Find("input[name=widget-colour]").Change("#5e7a3f");

        cut.WaitForAssertion(() =>
        {
            Assert.StartsWith("The button label is hard to read", cut.Find("#bws-colour-error").TextContent);
            Assert.Equal("#495e30", cut.Find(".bws-trigger").GetAttribute("data-fill"));
            Assert.Equal("#5e7a3f", cut.Find("input[name=widget-colour]").GetAttribute("value"));
        });
    }

    [Fact]
    public void WhenThePlanLapsedMidEdit_TheGroupBecomesTheLockedRow()
    {
        var cut = RenderGroup(isPro: true, Settings(origins: "https://studio.example"));
        _client.SetColourAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException(DomainErrorCodes.Platform.ProRequired));

        cut.FindAll(".bws-chip").Single(c => c.TextContent.Contains("Plum")).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("The booking widget is available on the Pro plan", Text(cut));
            Assert.Empty(cut.FindAll(".bws-chip"));
        });
    }

    [Fact]
    public void AnUnexpectedSaveFailure_KeepsTheSettings_AndSaysItDidNotSave()
    {
        var cut = RenderGroup(isPro: true, Settings(origins: "https://studio.example"));
        _client.SetColourAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException());

        cut.FindAll(".bws-chip").Single(c => c.TextContent.Contains("Plum")).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Couldn't save. Try again.", Text(cut));
            Assert.Equal("#495e30", cut.Find(".bws-trigger").GetAttribute("data-fill"));
        });
    }

    [Fact]
    public void ALoadFailure_IsItsOwnState_NeverTheLockedOne()
    {
        _client.GetAsync(Tenant, Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());

        var cut = Render<WidgetGroup>(p => p.Add(c => c.Tenant, Tenant));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Couldn't load the booking widget settings.", Text(cut));
            Assert.DoesNotContain("Pro plan", Text(cut));
        });
    }

    [Fact]
    public void Copy_WritesBothLinesOfTheSnippet_AndConfirmsInPlace()
    {
        var share = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        var copy = share.Setup<bool>("copyText", _ => true).SetResult(true);
        var cut = RenderGroup(isPro: true, Settings(origins: "https://studio.example"));

        cut.Find(".bws-code .bws-key").Click();

        cut.WaitForAssertion(() => Assert.Equal("Copied", cut.Find(".bws-code .bws-key").TextContent.Trim()));
        var copied = Assert.IsType<string>(Assert.Single(copy.Invocations).Arguments[0]);
        Assert.Equal(cut.Find(".bws-snippet").TextContent, copied);
        Assert.Contains("\n<booking-door studio=\"sintez\">", copied);
    }

    [Fact]
    public void EveryPreset_IsAColourTheDomainAccepts()
    {
        Assert.Equal(6, WidgetGroup.PresetColours.Count);
        Assert.Equal(WidgetColour.Default.Hex, WidgetGroup.PresetColours[0].Hex);
        Assert.All(WidgetGroup.PresetColours, p => Assert.Equal(p.Hex, WidgetColour.Parse(p.Hex).Hex));
    }
}

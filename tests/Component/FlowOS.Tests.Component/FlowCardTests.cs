using System.Text.RegularExpressions;
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// CSS guard: TRC-FEED-VOCAB-001 — card accent = gradient −20%, no left colour bar.
// Render guard: element variants and booked state produce correct CSS classes.
public sealed class FlowCardTests : FlowOSTestContext
{
    // ── CSS guard ────────────────────────────────────────────────────────────

    [Fact]
    public void FlowCard_RootRule_UsesGradientBackground_NotLeftBorder()
    {
        var css = ReadFlowCardCss();
        var rule = ExtractRuleBlock(css, ".fc-card");

        Assert.Contains("linear-gradient", rule);
        Assert.DoesNotContain("border-left-width", rule);
    }

    [Fact]
    public void FlowCard_ElementVariants_UseElRgb_NotBorderLeftColor()
    {
        var css = ReadFlowCardCss();
        foreach (var el in new[] { "wood", "fire", "earth", "metal", "water" })
        {
            var rule = ExtractRuleBlock(css, $".fc-card--{el}");
            Assert.Contains("--el-rgb", rule);
            Assert.DoesNotContain("border-left-color", rule);
        }
    }

    [Fact]
    public void FlowCard_BookedVariant_UsesElRgb_AndBorderColorTake()
    {
        var css = ReadFlowCardCss();
        var rule = ExtractRuleBlock(css, ".fc-card--booked");

        Assert.Contains("--el-rgb", rule);
        Assert.Contains("border-color", rule);
        Assert.DoesNotContain("border-left-color", rule);
    }

    // ── Render guard ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("wood", "fc-card--wood")]
    [InlineData("fire", "fc-card--fire")]
    [InlineData("earth", "fc-card--earth")]
    [InlineData("metal", "fc-card--metal")]
    [InlineData("water", "fc-card--water")]
    public void FlowCard_ElementItem_RendersElementClass(string element, string expectedClass)
    {
        var item = MakeItem(element: element);
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll($".{expectedClass}"));
    }

    [Fact]
    public void FlowCard_BookedItem_RendersBookedClass()
    {
        var item = MakeItem(bookingId: Guid.NewGuid());
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-card--booked"));
        Assert.Single(cut.FindAll(".fc-booked-badge"));
    }

    [Fact]
    public void FlowCard_DefaultItem_RendersDefaultClass()
    {
        var item = MakeItem();
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-card--default"));
        Assert.Empty(cut.FindAll(".fc-card--wood"));
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static TestEventItem MakeItem(string? element = null, Guid? bookingId = null) =>
        new(Guid.NewGuid(), "Yoga Flow", DateTimeOffset.UtcNow.AddHours(1),
            DateTimeOffset.UtcNow.AddHours(2), "My Studio", element, 6, 2, bookingId);

    private sealed record TestEventItem(
        Guid Id, string Title,
        DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? DisciplineElement,
        int CapacityTotal, int? CapacityBooked,
        Guid? BookingId) : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.StudioPhotoUrl => null;
        string? IEventFeedItem.Location => null;
    }

    private static string ReadFlowCardCss()
    {
        var path = Path.Combine(FindRepoRoot(),
            "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowCard.razor.css");
        Assert.True(File.Exists(path), $"FlowCard.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = Regex.Match(css, Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found in FlowCard.razor.css");
        return match.Groups["body"].Value;
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}

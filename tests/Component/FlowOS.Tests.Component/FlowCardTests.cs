using System.Text.RegularExpressions;
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// CSS guard: TRC-FEED-VOCAB-001 / canon §0/§3 — a feed row is lines + tone: no card border, no
// box-shadow, no background fill. Rows are separated by a quiet alive hairline (::after).
// Render guard: element and booked state produce correct CSS classes.
public sealed class FlowCardTests : FlowOSTestContext
{
    // ── CSS guard ────────────────────────────────────────────────────────────

    [Fact]
    public void FlowCard_RootRule_IsBoxFree_NoBorderShadowOrFill()
    {
        var css = ReadFlowCardCss();
        var rule = ExtractRuleBlock(css, ".fc-card");

        Assert.DoesNotContain("border", rule);
        Assert.DoesNotContain("box-shadow", rule);
        Assert.DoesNotContain("background", rule);
        Assert.DoesNotContain("linear-gradient", rule);
    }

    [Fact]
    public void FlowCard_SeparatesRows_WithAnAliveHairline()
    {
        var css = ReadFlowCardCss();
        var rule = ExtractRuleBlock(css, ".fc-card::after");

        Assert.Contains("height: 1px", rule);
        Assert.Contains("var(--line)", rule);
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
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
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

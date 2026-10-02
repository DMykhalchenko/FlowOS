// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Component;

// #6323 / canon §6 — the detail line's glyph names what the detail IS. #4023 made the glyph the
// projection's (IEventFeedItem.MetaIcon) but kept `location-pin` as the default, and only the one
// projection that surfaced it opted out; payments, debts, orders, products, leases, paths, pages and
// notifications all went on drawing an amount, a step count or a URL under a pin. A default that is
// right for one family and wrong for the rest is re-broken by every projection nobody names, so the
// law is structural: an implementer declares its own glyph, or it is listed below with the reason the
// default is true of it.
public sealed class FeedItemMetaIconLawTests : FlowOSTestContext
{
    private const string UnknownIconProbe = "no-such-icon-6323";

    // Projections that keep the inherited pin. Each needs its reason; one cannot be added without it.
    private static readonly IReadOnlyDictionary<string, string> InheritsThePin =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FeedEventItemDto"] = "an event row: the detail is the hall the class runs in",
            ["DiscoverySlotFeedItemDto"] = "a discovered class: the detail is its place",
            ["StudentFeedItemDto"] = "a student's class: the detail is its place",
            ["ProfileEventItemDto"] = "a class on a profile: the detail is its place",
            ["PractitionerFeedItemDto"] = "a practitioner: the detail is their city",
            ["BookingFeedItem"] = "no detail line (Location is null)",
            ["WaitlistFeedItem"] = "no detail line (Location is null)",
            ["SlotFeedItem"] = "no detail line (Location is null)",
            ["ScheduleSlotFeedItem"] = "no detail line (Location is null)",
            ["ClientFeedItem"] = "no detail line (Location is null)",
            ["MembershipFeedItem"] = "no detail line (Location is null)",
            ["AchievementFeedItem"] = "no detail line (Location is null)",
            ["TrustReflectionFeedItem"] = "no detail line (Location is null)",
            ["NewStudentFeedItem"] = "no detail line (Location is null)",
            ["PaymentFeedItem"] = "#6846: the detail is the owning studio, the place the money belongs to — empty in a single-studio list",
            ["CreditFeedItem"] = "#6846: the detail is the owning studio, the place the money belongs to — empty in a single-studio list",
        };

    [Fact]
    public void EveryProjection_EitherDeclaresItsGlyph_OrIsADeclaredPinInheritor()
    {
        var offenders = Projections()
            .Where(p => !p.Declares && !InheritsThePin.ContainsKey(p.Name))
            .Select(p => p.Name)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These draw their detail line under a location pin without saying the detail is a place. "
            + $"Declare IEventFeedItem.MetaIcon, or add a reason to {nameof(InheritsThePin)}: {string.Join(", ", offenders)}");
    }

    // A listed inheritor that now declares its own glyph, or no longer exists, is a comment pretending
    // to be a rule.
    [Fact]
    public void EveryDeclaredInheritor_IsStillAProjectionThatInheritsThePin()
    {
        var live = Projections().Where(p => !p.Declares).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal);

        Assert.Equal(InheritsThePin.Keys.OrderBy(n => n, StringComparer.Ordinal), live);
    }

    // A declared name FlowIcon does not draw falls through to its generic ⊕ — a wrong glyph as surely as
    // the pin was. The probe is compared against a name that certainly does not exist, so the check can
    // say "no" (AGENTS.md → Evidence).
    [Fact]
    public void EveryDeclaredGlyph_IsOneFlowIconActuallyDraws()
    {
        var fallback = RenderIcon(UnknownIconProbe);

        var undrawn = Projections()
            .Where(p => p.Declares)
            .Where(p => RenderIcon(p.Icon) == fallback)
            .Select(p => $"{p.Name} → {p.Icon}")
            .ToList();

        Assert.NotEqual(fallback, RenderIcon("location-pin"));
        Assert.True(undrawn.Count == 0, $"FlowIcon has no glyph for: {string.Join(", ", undrawn)}");
    }

    // #6846 — the amount moved to the essence line, so a payment's detail line is its owning studio, a place:
    // it sits under the pin. A part-paid debt's detail leads with the order's total, an amount, and keeps the
    // payment glyph.
    [Fact]
    public void PaymentRow_DrawsItsOwningStudioUnderThePin()
    {
        var payment = new PaymentFeedItem(new PaymentDto(
            Guid.NewGuid(), "order-1", Guid.NewGuid(), 450_00, "Хатха", "Completed",
            DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddHours(-2), null, null,
            "Олена Коваль", null, null, null, null, null, "Single"), "Сакура");

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, payment));
        var glyph = cut.Find(".fc-loc svg").OuterHtml.Replace("location-pin", string.Empty, StringComparison.Ordinal);

        Assert.Equal(RenderIcon("location-pin"), glyph);
        Assert.NotEqual(RenderIcon("payment"), glyph);
    }

    private string RenderIcon(string name) =>
        Render<FlowIcon>(p => p.Add(c => c.Name, name).Add(c => c.Size, 12)).Find("svg").OuterHtml
            .Replace(name, string.Empty, StringComparison.Ordinal);

    private sealed record Projection(string Name, bool Declares, string Icon);

    private static IReadOnlyList<Projection> Projections() =>
        [.. typeof(IEventFeedItem).Assembly
            .GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IEventFeedItem).IsAssignableFrom(t))
            .Select(t => new Projection(t.Name, DeclaresOwnMetaIcon(t), IconOf(t)))];

    // Every MetaIcon body is `=> "<name>"`, a constant that touches no field, so it is read off an
    // uninitialized instance; one that started computing its glyph from state would throw here rather
    // than be guessed at.
    private static string IconOf(Type type) =>
        ((IEventFeedItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type)).MetaIcon;

    private static bool DeclaresOwnMetaIcon(Type type)
    {
        var map = type.GetInterfaceMap(typeof(IEventFeedItem));
        var index = Array.FindIndex(map.InterfaceMethods, m => m.Name == "get_" + nameof(IEventFeedItem.MetaIcon));

        Assert.True(index >= 0, $"{type.Name} has no MetaIcon in its interface map.");
        return map.TargetMethods[index].DeclaringType != typeof(IEventFeedItem);
    }
}

// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #10316 — a teacher's own page names the classes it lists as Events: each in its own space's context, the teacher as performer, the space's first-class
// price as a second Offer when its policy is on; a class with no space, a past one and one beyond the 14-day window are left out.
public sealed class PractitionerEventListJsonLdTests
{
    private const string Origin = "https://flowos.in.ua";
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 8, 0, 0, TimeSpan.Zero);
    private static readonly TrialClassPolicyResult Discounted = new(true, TrialPricingMode.Discounted, 15_000);

    private static PublicPractitionerSessionDto Session(double hours, string? slug = "syntez", string? studio = "Синтез", TrialClassPolicyResult? trial = null, string format = "InPerson") =>
        new(Guid.NewGuid(), slug, studio, "Хатха", Now.AddHours(hours), Now.AddHours(hours + 1), trial, 50_000, format, "Юрківська вулиця, 28", "Київ");

    private static JsonLdSchemas.FirstClassOfferFacts? FirstClass(TrialClassPolicyResult? trial) =>
        trial is { Enabled: true, DiscountedPriceKopecks: { } k } ? new("Перше заняття — 150 ₴", k) : null;

    private static List<JsonElement> Items(string? json) =>
        [.. JsonDocument.Parse(json!).RootElement.GetProperty("itemListElement").EnumerateArray()];

    // DEC-413 item 1 — the teacher's page lists classes, so it carries no Event objects: each item names the class and leads to ITS space's public classes page, never to a closed booking address.
    [Fact]
    public void EachClassIsAnItemLeadingToItsSpacesClassesPage_AndCarriesNoEvent()
    {
        var json = JsonLdSchemas.PractitionerEventList([Session(24), Session(48, "ruh", "Рух")], "Ольга Русіна", Origin, Now, FirstClass)!;
        var items = Items(json);

        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.Equal("ListItem", i.GetProperty("@type").GetString()));
        Assert.Equal("Хатха", items[0].GetProperty("name").GetString());
        Assert.Equal($"{Origin}/s/syntez/classes", items[0].GetProperty("url").GetString());
        Assert.Equal($"{Origin}/s/ruh/classes", items[1].GetProperty("url").GetString());
        Assert.DoesNotContain("\"Event\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("/book/", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Ольга Русіна", json, StringComparison.Ordinal);
    }

    [Fact]
    public void AVenuelessPastOrDistantClass_IsLeftOut_AndNoneLeftIsNull()
    {
        Assert.Null(JsonLdSchemas.PractitionerEventList(
            [Session(24, slug: null, studio: null), Session(-2), Session(15 * 24)], "Ольга", Origin, Now, FirstClass));
        Assert.Single(Items(JsonLdSchemas.PractitionerEventList(
            [Session(24, slug: null, studio: null), Session(-2), Session(15 * 24), Session(30)], "Ольга", Origin, Now, FirstClass)));
    }
}

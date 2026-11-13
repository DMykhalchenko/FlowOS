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
        [.. JsonDocument.Parse(json!).RootElement.GetProperty("itemListElement").EnumerateArray().Select(i => i.GetProperty("item"))];

    [Fact]
    public void EachClassIsAnEventOfItsSpace_WithTheTeacherAsPerformer()
    {
        var items = Items(JsonLdSchemas.PractitionerEventList([Session(24)], "Ольга Русіна", Origin, Now, FirstClass));

        var item = Assert.Single(items);
        Assert.Equal("Event", item.GetProperty("@type").GetString());
        Assert.Equal("Ольга Русіна", item.GetProperty("performer").GetProperty("name").GetString());
        Assert.Equal(JsonLdSchemas.BusinessId(Origin, "syntez"), item.GetProperty("organizer").GetProperty("@id").GetString());
        Assert.StartsWith($"{Origin}/s/syntez/book/", item.GetProperty("url").GetString());
        Assert.Equal("Синтез", item.GetProperty("location").GetProperty("name").GetString());
        Assert.Equal("Юрківська вулиця, 28", item.GetProperty("location").GetProperty("address").GetProperty("streetAddress").GetString());
    }

    [Fact]
    public void TheSpacesFirstClassPrice_IsASecondOffer_OnlyWhereItsPolicyIsOn()
    {
        var items = Items(JsonLdSchemas.PractitionerEventList([Session(24, trial: Discounted), Session(48, "ruh", "Рух")], "Ольга", Origin, Now, FirstClass));

        Assert.Equal(JsonValueKind.Array, items[0].GetProperty("offers").ValueKind);
        Assert.Equal("150", items[0].GetProperty("offers")[1].GetProperty("price").GetString());
        Assert.Equal(JsonValueKind.Object, items[1].GetProperty("offers").ValueKind);
    }

    [Fact]
    public void AnOnlineClass_SaysOnline()
    {
        var item = Assert.Single(Items(JsonLdSchemas.PractitionerEventList([Session(24, format: "Online")], "Ольга", Origin, Now, FirstClass)));

        Assert.Equal("https://schema.org/OnlineEventAttendanceMode", item.GetProperty("eventAttendanceMode").GetString());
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

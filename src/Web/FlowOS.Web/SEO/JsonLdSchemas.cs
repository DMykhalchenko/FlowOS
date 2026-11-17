// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.SEO;

internal static class JsonLdSchemas
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = false };

    internal static string LocalBusiness(
        string name,
        string url,
        string? streetAddress = null,
        string? addressLocality = null,
        string? telephone = null,
        string? hasMap = null)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "LocalBusiness",
            ["name"] = name,
            ["url"] = url,
        };

        if (streetAddress is not null || addressLocality is not null)
        {
            var address = new JsonObject { ["@type"] = "PostalAddress" };
            if (streetAddress is not null) address["streetAddress"] = streetAddress;
            if (addressLocality is not null) address["addressLocality"] = addressLocality;
            obj["address"] = address;
        }

        if (telephone is not null) obj["telephone"] = telephone;
        if (hasMap is not null) obj["hasMap"] = hasMap;

        return obj.ToJsonString(Indented);
    }

    /// <summary>
    /// The studio's <c>LocalBusiness</c> as ONE entity (#9977): the same <paramref name="id"/> on <c>/s/{slug}</c> and on <c>/s/{slug}/classes</c>, with the picture, the coordinates, the country, the studio's own accounts,
    /// a map link with its tracking parameters removed, and <c>SportsActivityLocation</c> when every discipline is movement-body. A property with no data is omitted, never emitted empty.
    /// </summary>
    internal static string LocalBusiness(
        string name,
        string url,
        string id,
        string? streetAddress,
        string? addressLocality,
        string? telephone,
        string? hasMap,
        StudioBusinessFacts? facts,
        string? absoluteImageUrl,
        string addressCountry = "UA",
        IReadOnlyList<string>? employeeIds = null)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = facts is { IsSportsActivityLocation: true } ? "SportsActivityLocation" : "LocalBusiness",
            ["@id"] = id,
            ["name"] = name,
            ["url"] = url,
        };

        if (absoluteImageUrl is not null) obj["image"] = absoluteImageUrl;

        // addressCountry only makes sense inside an address, so a studio with no street and no locality has no address node at all.
        if (streetAddress is not null || addressLocality is not null)
        {
            var address = new JsonObject { ["@type"] = "PostalAddress" };
            if (streetAddress is not null) address["streetAddress"] = streetAddress;
            if (addressLocality is not null) address["addressLocality"] = addressLocality;
            address["addressCountry"] = addressCountry;
            obj["address"] = address;
        }

        if (facts is { Latitude: { } latitude, Longitude: { } longitude })
        {
            obj["geo"] = new JsonObject
            {
                ["@type"] = "GeoCoordinates",
                ["latitude"] = latitude,
                ["longitude"] = longitude,
            };
        }

        // #10213: the neighbourhood the owner picked from the city's list — what «йога на Подолі» is matched against. PostalAddress has no district property, so it is the area served.
        // DEC-413 item 7: an AdministrativeArea inside its City, both with the other names from the place-name table of DEC-412 («Поділ» → «Подол», «Podil»; «Київ» → «Киев», «Kyiv»).
        if (facts?.District is { } district)
        {
            var area = new JsonObject { ["@type"] = "AdministrativeArea", ["name"] = district.NameUk };
            if (district.AlternateNames is { Count: > 0 } others)
                area["alternateName"] = AlternateNameArray(others);
            if (facts.City is { } city)
            {
                var cityNode = new JsonObject { ["@type"] = "City", ["name"] = city.NameUk };
                if (city.AlternateNames is { Count: > 0 } cityOthers)
                    cityNode["alternateName"] = AlternateNameArray(cityOthers);
                area["containedInPlace"] = cityNode;
            }

            obj["areaServed"] = area;
        }

        // DEC-413 item 4: only what the space stated; value true is the claim, the detail the owner's own number.
        if (facts is { Amenities.Count: > 0 })
        {
            obj["amenityFeature"] = new JsonArray(facts.Amenities.Select(a =>
            {
                var feature = new JsonObject { ["@type"] = "LocationFeatureSpecification", ["name"] = a.Name, ["value"] = true };
                if (a.Detail is { Length: > 0 } detail) feature["description"] = detail;
                return (JsonNode?)feature;
            }).ToArray());
        }

        // DEC-413 item 5: the teachers the space shows publicly, by the @id their own page gives them (/p/{slug}#person) — one id per entity, reused on every page.
        if (employeeIds is { Count: > 0 })
            obj["employee"] = new JsonArray(employeeIds.Select(id => (JsonNode?)new JsonObject { ["@id"] = id }).ToArray());

        if (telephone is not null) obj["telephone"] = telephone;

        var cleanMap = hasMap is null ? null : WithoutTrackingParameters(hasMap);
        if (cleanMap is not null) obj["hasMap"] = cleanMap;

        if (facts is { SameAs.Count: > 0 })
            obj["sameAs"] = new JsonArray(facts.SameAs.Select(u => JsonValue.Create(u)).ToArray<JsonNode?>());

        return obj.ToJsonString(Indented);
    }

    /// <summary>The business entity's address: the studio's page with a fragment, the same on every page that describes it.</summary>
    /// <summary>DEC-413 item 6 / DEC-412 — the language of the page the markup is on: the request's UI culture («uk» or «en»).</summary>
    internal static string PageLanguage() => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    /// <summary>The entity a teacher's own page gives them (DEC-413 item 5): their canonical address with <c>#person</c>, reused by every page that names them.</summary>
    internal static string PersonId(string origin, string slug) => $"{origin}/p/{slug}#person";

    internal static string BusinessId(string origin, string slug) => $"{origin}/s/{slug}#business";

    private static readonly string[] TrackingPrefixes = ["utm_"];

    private static readonly HashSet<string> TrackingNames = new(StringComparer.OrdinalIgnoreCase) { "fbclid", "gclid", "gbraid", "wbraid", "msclkid", "yclid", "mc_cid", "mc_eid", "igshid" };

    /// <summary>
    /// The URL without its tracking parameters (a map link copied from a campaign carries <c>utm_*</c>, <c>fbclid</c>, <c>gclid</c>…); every other parameter stays, because a map link's own parameters are what points at the place.
    /// A value that is not an absolute URL is returned as it came — it is not this method's business to repair it.
    /// </summary>
    internal static string WithoutTrackingParameters(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Query))
            return url;

        var kept = uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(pair =>
            {
                var name = Uri.UnescapeDataString(pair.Split('=', 2)[0]);
                return !TrackingNames.Contains(name) && !TrackingPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            })
            .ToArray();

        var builder = new UriBuilder(uri) { Query = string.Join('&', kept) };
        return builder.Uri.AbsoluteUri;
    }

    /// <summary>What a person's own page says about them in structured data (#9977, baseline §5).</summary>
    /// <param name="Name">The display name.</param>
    /// <param name="Url">The canonical address of the page; the entity's <c>@id</c> is this address with <c>#person</c>.</param>
    /// <param name="ImageUrl">The absolute address of the face, or null.</param>
    /// <param name="Bio">The whole bio: only its first sentence travels.</param>
    /// <param name="KnowsAbout">The disciplines by their display names IN THE PAGE'S LANGUAGE (Ukrainian), not the stored keys.</param>
    /// <param name="AffiliationBusinessIds">The <c>@id</c>s of the spaces this person teaches at (active collaborations) — the businesses described on <c>/s/{slug}</c>.</param>
    /// <param name="SameAs">The person's own public accounts.</param>
    internal sealed record PersonFacts(
        string Name,
        string Url,
        string? ImageUrl,
        string? Bio,
        IReadOnlyList<string> KnowsAbout,
        IReadOnlyList<string> AffiliationBusinessIds,
        IReadOnlyList<string> SameAs);

    /// <summary>
    /// A <c>ProfilePage</c> whose <c>mainEntity</c> is the <c>Person</c>: an <c>@id</c>, the face, the first sentence of the bio, <c>knowsAbout</c> in the page's language, <c>affiliation</c> to the spaces they teach at by those spaces'
    /// <c>@id</c>, and their own accounts. A property with no data is omitted, never emitted empty. This is the person's OWN page: the direct link keeps answering for a catalogue-hidden person (DEC-139 item 4); no other page uses it.
    /// </summary>
    internal static string ProfilePage(PersonFacts facts)
    {
        var person = new JsonObject
        {
            ["@type"] = "Person",
            ["@id"] = facts.Url + "#person",
            ["name"] = facts.Name,
            ["url"] = facts.Url,
        };

        if (facts.ImageUrl is { Length: > 0 }) person["image"] = facts.ImageUrl;
        if (FirstSentence(facts.Bio) is { } description) person["description"] = description;
        if (facts.KnowsAbout.Count > 0)
            person["knowsAbout"] = new JsonArray(facts.KnowsAbout.Select(d => JsonValue.Create(d)).ToArray<JsonNode?>());
        if (facts.AffiliationBusinessIds.Count > 0)
            person["affiliation"] = new JsonArray(facts.AffiliationBusinessIds.Select(id => (JsonNode?)new JsonObject { ["@id"] = id }).ToArray());
        if (facts.SameAs.Count > 0)
            person["sameAs"] = new JsonArray(facts.SameAs.Select(u => JsonValue.Create(u)).ToArray<JsonNode?>());

        return new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "ProfilePage",
            ["inLanguage"] = PageLanguage(),
            ["mainEntity"] = person,
        }.ToJsonString(Indented);
    }

    private const int MaxDescriptionLength = 300;

    /// <summary>The first sentence of a bio, at most 300 characters (cut at a word), or null when there is none.</summary>
    internal static string? FirstSentence(string? bio)
    {
        if (string.IsNullOrWhiteSpace(bio))
            return null;

        var text = bio.Trim();
        var end = -1;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is '\n' or '\r' || (text[i] is '.' or '!' or '?' or '…' && (i == text.Length - 1 || char.IsWhiteSpace(text[i + 1]))))
            {
                end = i;
                break;
            }
        }

        var sentence = (end < 0 ? text : text[..(text[end] is '\n' or '\r' ? end : end + 1)]).Trim();
        if (sentence.Length > MaxDescriptionLength)
        {
            var cut = sentence.LastIndexOf(' ', MaxDescriptionLength);
            sentence = sentence[..(cut > 0 ? cut : MaxDescriptionLength)].TrimEnd(',', ';', ':', ' ') + "…";
        }

        return sentence.Length == 0 ? null : sentence;
    }

    /// <summary>What an <c>Event</c> list needs besides the classes: where it is, who organises it, in which zone it is written, and what time it is.</summary>
    internal sealed record EventListContext(
        string Origin,
        string Slug,
        string BusinessId,
        string StudioName,
        string? StreetAddress,
        string? AddressLocality,
        string TimeZoneId,
        DateTimeOffset NowUtc,
        // #10148 (owner 11.11, B) — the date from which the STUDIO takes bookings while its launch gate (#3745) is still closed (Tenant.BookingOpensAtUtc, passed only for a closed gate); null when the studio is
        // open or the context has no tenant (the catalogue). A class cannot be booked earlier than this, so it is a floor of Offer.validFrom.
        DateTimeOffset? StudioBookingOpensAtUtc = null,
        // #10316 — the space's first-class offer, named as its page names it («Перше заняття — 300 ₴»), only while its trial policy is on; each priced Event then carries it as a second Offer. Free is 0.
        FirstClassOfferFacts? FirstClass = null);

    /// <summary>The first-class price a space offers a newcomer, with the words its page shows it under.</summary>
    internal sealed record FirstClassOfferFacts(string Name, long Kopecks)
    {
        /// <summary>The offer of a space whose trial policy is on, named as the pages name it («Перше заняття — 300 ₴», «Перше заняття безкоштовно»); null while the policy is off.</summary>
        public static FirstClassOfferFacts? Of(
            Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource> l, FlowOS.Modules.Payments.Application.Queries.TrialClassPolicyResult? trial) =>
            trial is { Enabled: true } on ? Of(l, on.Mode == FlowOS.Modules.Payments.Domain.ValueObjects.TrialPricingMode.Discounted ? on.DiscountedPriceKopecks ?? 0 : 0) : null;

        /// <summary>The same, from the price alone (0 = free), for a read that carries the price and not the policy (the catalogue's rows).</summary>
        public static FirstClassOfferFacts Of(
            Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource> l, long kopecks) =>
            new(kopecks > 0
                ? l["StudioClasses.TrialOfferDiscountedPrice", FlowOS.Web.Payments.PublicPriceDisplay.Format(kopecks)].Value
                : l["StudioClasses.TrialOfferFree"].Value, kopecks);
    }

    /// <summary>The window and the cap of the classes the list names (baseline §5): the next 14 days, at most 30.</summary>
    internal static readonly TimeSpan EventWindow = TimeSpan.FromDays(14);

    internal const int MaxEvents = 30;

    /// <summary>The classes a crawler is shown: open, and starting inside the window. ONE definition — the visibility checklist (#9982) counts the same classes the markup names.</summary>
    internal static IEnumerable<PublicClassSlot> UpcomingInWindow(IEnumerable<PublicClassSlot> slots, DateTimeOffset nowUtc) =>
        slots.Where(s => s.Status == PublicClassStatus.Open && s.StartUtc >= nowUtc && s.StartUtc <= nowUtc + EventWindow);

    /// <summary>
    /// DEC-413 item 1 — an <c>ItemList</c> of <c>ListItem</c> for the classes a studio offers in the next 14 days (cap 30), or null when there is none. A list carries NO <c>Event</c> objects: Google's event experience
    /// reads a page that focuses on ONE event, and a class's own address (<c>/s/{slug}/book/{id}</c>) is closed by <c>robots.txt</c>. Each item names the class and links to the space's public classes page, never to a closed address.
    /// The event itself (<see cref="ClassEvent"/>, used by <see cref="Event"/>) keeps what it always said (#9977). Each event: the start and end with the studio's own offset, the attendance mode from the
    /// class's format, a <c>location</c> (a <c>Place</c> with the address for a class in a room, a <c>VirtualLocation</c> whose url is the BOOKING page for an online one — never the meeting link, which never reaches this type — and both for a
    /// hybrid one), an <c>Offer</c> with the price, <c>UAH</c> and availability from the free places, the organiser by the business's <c>@id</c>, a <c>performer</c> only when the teacher may be named in markup, the image and the description.
    /// A property with no data is omitted, never emitted empty.
    /// </summary>
    internal static string? EventList(IReadOnlyList<PublicClassSlot> slots, EventListContext context)
    {
        var upcoming = UpcomingInWindow(slots, context.NowUtc)
            .OrderBy(s => s.StartUtc)
            .Take(MaxEvents)
            .ToList();
        if (upcoming.Count == 0)
            return null;

        var items = new JsonArray();
        for (var i = 0; i < upcoming.Count; i++)
        {
            items.Add(new JsonObject
            {
                ["@type"] = "ListItem",
                ["position"] = i + 1,
                ["name"] = upcoming[i].Title,
                ["url"] = ClassesPageUrl(context),
            });
        }

        return new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "ItemList",
            ["itemListElement"] = items,
        }.ToJsonString(Indented);
    }

    /// <summary>
    /// <c>ItemList</c> of <c>Event</c> for a page of the class catalogue (#9976, baseline §5): the same <see cref="ClassEvent"/> as a studio's own list, but every class carries the context of ITS space, because
    /// a catalogue page spans spaces. At most <see cref="MaxEvents"/>, in the order given; null when there is none. A class that has no consent to be named in markup names no performer — the catalogue has
    /// no such consent to read, so it never does.
    /// </summary>
    internal static string? CatalogueEventList(IReadOnlyList<(ClassEventFacts Facts, EventListContext Context)> classes)
    {
        if (classes.Count == 0)
            return null;

        var items = new JsonArray();
        var taken = classes.Take(MaxEvents).ToList();
        for (var i = 0; i < taken.Count; i++)
        {
            items.Add(new JsonObject
            {
                ["@type"] = "ListItem",
                ["position"] = i + 1,
                ["name"] = taken[i].Facts.Title,
                ["url"] = ClassesPageUrl(taken[i].Context),
            });
        }

        return new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "ItemList",
            ["itemListElement"] = items,
        }.ToJsonString(Indented);
    }

    /// <summary>
    /// <c>ItemList</c> of <c>Event</c> for the classes a teacher's own page lists (#10316): those in a space (a venue-less class has no business to organise it), in the next 14 days, at most <see cref="MaxEvents"/>, each in
    /// the context of ITS space (its name and address), the teacher named as performer — this is their own public page. The session read carries no room or seat count, so the place is the space and the offer
    /// reads as available, the same as the catalogue's rows. Null when there is none.
    /// </summary>
    internal static string? PractitionerEventList(
        IEnumerable<PublicPractitionerSessionDto> sessions, string teacherName, string origin, DateTimeOffset nowUtc,
        Func<FlowOS.Modules.Payments.Application.Queries.TrialClassPolicyResult?, FirstClassOfferFacts?> firstClass) =>
        CatalogueEventList([.. sessions
            .Where(s => s.TenantSlug is not null && s.StudioName is not null && s.StartUtc >= nowUtc && s.StartUtc <= nowUtc + EventWindow)
            .OrderBy(s => s.StartUtc)
            .Take(MaxEvents)
            .Select(s => (
                new ClassEventFacts(s.SlotId, s.Title, s.StartUtc, s.EndUtc, 1, 0, s.PriceKopecks, teacherName, InstructorNameableInMarkup: true,
                    ImageUrl: null, Description: null, HallName: null, s.Format),
                new EventListContext(origin, s.TenantSlug!, BusinessId(origin, s.TenantSlug!), s.StudioName!, s.StreetAddress, s.AddressLocality,
                    StudioBusinessFacts.DefaultTimeZoneId, nowUtc, FirstClass: firstClass(s.Trial))))]);

    /// <summary>
    /// ONE class as an <c>Event</c> on its own booking page (#9977): the same properties and the same rules as an item of <see cref="EventList"/> — the page used to say «offline» for every class, name no place, no offer and no performer.
    /// </summary>
    internal static JsonObject EventObject(ClassEventFacts facts, EventListContext context) =>
        ClassEvent(facts, context, TimeZoneInfo.FindSystemTimeZoneById(context.TimeZoneId));

    /// <summary>The space's public, crawlable classes page: where an item of a list leads (DEC-413 item 1).</summary>
    internal static string ClassesPageUrl(EventListContext context) => $"{context.Origin}/s/{context.Slug}/classes";

    internal static string Event(PublicSlotDetail detail, EventListContext context)
    {
        var obj = ClassEvent(ClassEventFacts.From(detail), context, TimeZoneInfo.FindSystemTimeZoneById(context.TimeZoneId));
        var withContext = new JsonObject { ["@context"] = "https://schema.org" };
        foreach (var property in obj.ToList())
        {
            obj.Remove(property.Key);
            withContext[property.Key] = property.Value;
        }

        return withContext.ToJsonString(Indented);
    }

    /// <summary>What one event needs, whichever read it came from (the classes list or the booking page's own slot).</summary>
    internal sealed record ClassEventFacts(
        Guid Id, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Capacity, int Booked, long? PriceKopecks,
        string? InstructorName, bool InstructorNameableInMarkup, string? ImageUrl, string? Description, string? HallName, string Format,
        // #10148 (owner 11.11, A) — when the class was published (first opened for booking); null for a class opened before the field existed.
        DateTimeOffset? BookingOpenedAtUtc = null)
    {
        public static ClassEventFacts From(PublicClassSlot s) => new(
            s.Id, s.Title, s.StartUtc, s.EndUtc, s.Capacity, s.BookedCount, s.PriceKopecks, s.InstructorName, s.InstructorNameableInMarkup, s.ImageUrl, s.Description, s.HallName, s.Format, s.BookingOpenedAtUtc);

        public static ClassEventFacts From(PublicSlotDetail d) => new(
            d.Id, d.Title, d.StartUtc, d.EndUtc, d.Capacity, d.Capacity - d.Available, d.PriceKopecks, d.InstructorName, d.InstructorNameableInMarkup, d.ImageUrl, d.Description, null, d.Format, d.BookingOpenedAtUtc);
    }

    private static JsonObject ClassEvent(ClassEventFacts slot, EventListContext context, TimeZoneInfo zone)
    {
        var bookingUrl = $"{context.Origin}/s/{context.Slug}/book/{slot.Id}";
        var online = slot.Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online);
        var hybrid = slot.Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid);

        var obj = new JsonObject
        {
            ["@type"] = "Event",
            ["name"] = slot.Title,
            ["startDate"] = LocalIso(slot.StartUtc, zone),
            ["endDate"] = LocalIso(slot.EndUtc, zone),
            ["url"] = bookingUrl,
            ["eventStatus"] = "https://schema.org/EventScheduled",
            ["eventAttendanceMode"] = online
                ? "https://schema.org/OnlineEventAttendanceMode"
                : hybrid ? "https://schema.org/MixedEventAttendanceMode" : "https://schema.org/OfflineEventAttendanceMode",
        };

        var place = online ? null : ClassPlace(slot, context);
        var virtualLocation = online || hybrid ? new JsonObject { ["@type"] = "VirtualLocation", ["url"] = bookingUrl } : null;
        if (place is not null && virtualLocation is not null)
            obj["location"] = new JsonArray(place, virtualLocation);
        else if (place is not null)
            obj["location"] = place;
        else if (virtualLocation is not null)
            obj["location"] = virtualLocation;

        if (slot.PriceKopecks is { } kopecks)
        {
            var availability = slot.Capacity - slot.Booked > 0 ? "https://schema.org/InStock" : "https://schema.org/SoldOut";
            var offer = new JsonObject
            {
                ["@type"] = "Offer",
                ["url"] = bookingUrl,
                ["price"] = (kopecks / 100m).ToString("0.##", CultureInfo.InvariantCulture),
                ["priceCurrency"] = "UAH",
                ["availability"] = availability,
            };

            // validFrom is the moment from which the class can be booked — a stored fact or nothing, never an invented date (#10148): the later of the moment the class was published and, while the studio's launch gate
            // is closed, the day the studio opens. A class with neither (opened before the field existed, in an open studio) says no validFrom at all.
            var validFrom = (slot.BookingOpenedAtUtc, context.StudioBookingOpensAtUtc) switch
            {
                ({ } published, { } studioOpens) => published > studioOpens ? published : studioOpens,
                ({ } published, null) => published,
                (null, { } studioOpens) => studioOpens,
                _ => (DateTimeOffset?)null,
            };
            if (validFrom is { } from)
                offer["validFrom"] = LocalIso(from, zone);

            // #10316 — the newcomer's price as a second Offer of the same class, so a result can say «від 300 ₴»; same url, availability and validFrom as the regular one.
            if (context.FirstClass is { } first)
            {
                var firstOffer = new JsonObject
                {
                    ["@type"] = "Offer",
                    ["name"] = first.Name,
                    ["url"] = bookingUrl,
                    ["price"] = (first.Kopecks / 100m).ToString("0.##", CultureInfo.InvariantCulture),
                    ["priceCurrency"] = "UAH",
                    ["availability"] = availability,
                };
                if (validFrom is { } firstFrom)
                    firstOffer["validFrom"] = LocalIso(firstFrom, zone);
                obj["offers"] = new JsonArray(offer, firstOffer);
            }
            else
            {
                obj["offers"] = offer;
            }
        }

        obj["organizer"] = new JsonObject { ["@id"] = context.BusinessId };

        if (slot.InstructorName is { Length: > 0 } performer && slot.InstructorNameableInMarkup)
            obj["performer"] = new JsonObject { ["@type"] = "Person", ["name"] = performer };

        if (slot.ImageUrl is { Length: > 0 } image)
            obj["image"] = image.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? image : context.Origin + image;

        if (slot.Description is { Length: > 0 } description)
            obj["description"] = description;

        return obj;
    }

    // A class in a room is a Place named for the room (else the studio), with the studio's address when it has one; a class with no address data still has the Place — Google requires a location.
    private static JsonObject ClassPlace(ClassEventFacts slot, EventListContext context)
    {
        var place = new JsonObject { ["@type"] = "Place", ["name"] = slot.HallName is { Length: > 0 } hall ? $"{context.StudioName}, {hall}" : context.StudioName };
        if (context.StreetAddress is not null || context.AddressLocality is not null)
        {
            var address = new JsonObject { ["@type"] = "PostalAddress" };
            if (context.StreetAddress is not null) address["streetAddress"] = context.StreetAddress;
            if (context.AddressLocality is not null) address["addressLocality"] = context.AddressLocality;
            address["addressCountry"] = "UA";
            place["address"] = address;
        }

        return place;
    }

    // ISO 8601 with the studio's own offset («+02:00» / «+03:00»), not UTC: a crawler reads the local time a person would.
    private static string LocalIso(DateTimeOffset utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(utc, zone).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

    internal const string PlatformName = "FlowOS";
    internal const string PlatformAlternateName = "Flow OS";

    /// <summary>The platform itself on the landing (#9977): its name and the spelling people type, the origin, a square logo. No <c>sameAs</c> — the platform has no public account of its own on record, and a property with no data is omitted.</summary>
    /// <summary>What <c>/contacts</c> shows of the platform (DEC-413 item 8): any of these may be absent.</summary>
    internal sealed record OrganizationContact(string? Email, string? Telephone, string? Url);

    internal static string OrganizationId(string origin) => origin + "/#organization";

    internal static string Organization(string origin, string logoUrl, IReadOnlyList<string>? sameAs = null, OrganizationContact? contact = null)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Organization",
            ["@id"] = origin + "/#organization",
            ["name"] = PlatformName,
            ["alternateName"] = PlatformAlternateName,
            ["url"] = origin + "/",
            ["logo"] = logoUrl,
        };

        // DEC-413 item 8 — only what the footer and /contacts already show; an unset channel is simply absent.
        if (sameAs is { Count: > 0 })
            obj["sameAs"] = new JsonArray(sameAs.Select(u => JsonValue.Create(u)).ToArray<JsonNode?>());
        if (contact is not null && (contact.Email is { Length: > 0 } || contact.Telephone is { Length: > 0 } || contact.Url is { Length: > 0 }))
        {
            var point = new JsonObject { ["@type"] = "ContactPoint", ["contactType"] = "customer support" };
            if (contact.Email is { Length: > 0 }) point["email"] = contact.Email;
            if (contact.Telephone is { Length: > 0 }) point["telephone"] = contact.Telephone;
            if (contact.Url is { Length: > 0 }) point["url"] = contact.Url;
            obj["contactPoint"] = point;
        }

        return obj.ToJsonString(Indented);
    }

    /// <summary>The site as a <c>WebSite</c> with the same two names. No <c>SearchAction</c>: the site has no search a crawler could be pointed at.</summary>
    internal static string WebSite(string origin)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "WebSite",
            ["@id"] = origin + "/#website",
            ["inLanguage"] = PageLanguage(),
            ["name"] = PlatformName,
            ["alternateName"] = PlatformAlternateName,
            ["url"] = origin + "/",
            ["publisher"] = new JsonObject { ["@id"] = origin + "/#organization" },
        };
        return obj.ToJsonString(Indented);
    }

    internal const int MaxHeadlineLength = 110;

    /// <summary>One published content page (#9977). <paramref name="AuthorIsPerson"/> says whether the page belongs to a practitioner (a <c>Person</c>) or to a space (an <c>Organization</c>).</summary>
    internal sealed record ArticleFacts(
        string Headline,
        string Description,
        string Url,
        string ImageUrl,
        DateTimeOffset? DatePublished,
        DateTimeOffset? DateModified,
        string? AuthorName,
        string? AuthorUrl,
        bool AuthorIsPerson,
        // DEC-413 item 3 — the FlowOS Organization's @id when the page is the platform's own (a guide): its publisher.
        string? PublisherId = null);

    /// <summary><c>Article</c> for a content page: headline cut to schema.org's 110 characters, both dates in UTC when the page has them, the author only when it has a name. Nothing is invented for a missing date.</summary>
    internal static string Article(ArticleFacts facts)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Article",
            ["mainEntityOfPage"] = facts.Url,
            ["headline"] = facts.Headline.Length <= MaxHeadlineLength ? facts.Headline : facts.Headline[..(MaxHeadlineLength - 1)].TrimEnd() + "…",
            ["url"] = facts.Url,
            ["image"] = facts.ImageUrl,
            ["inLanguage"] = PageLanguage(),
        };

        if (facts.PublisherId is { Length: > 0 } publisherId) obj["publisher"] = new JsonObject { ["@id"] = publisherId };
        if (!string.IsNullOrWhiteSpace(facts.Description)) obj["description"] = facts.Description;
        if (facts.DatePublished is { } published) obj["datePublished"] = UtcIso(published);
        if (facts.DateModified is { } modified) obj["dateModified"] = UtcIso(modified);

        if (!string.IsNullOrWhiteSpace(facts.AuthorName))
        {
            var author = new JsonObject
            {
                ["@type"] = facts.AuthorIsPerson ? "Person" : "Organization",
                ["name"] = facts.AuthorName,
            };
            if (facts.AuthorUrl is not null) author["url"] = facts.AuthorUrl;
            obj["author"] = author;
        }

        return obj.ToJsonString(Indented);
    }

    /// <summary><c>FAQPage</c> (#10319): each question with its real answer, as plain text. Called only for a guide that has such questions — a page with none carries no FAQ markup (visibility baseline §5).</summary>
    internal static string FaqPage(IReadOnlyList<(string Question, string Answer)> items)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "FAQPage",
            ["mainEntity"] = new JsonArray([.. items.Select(item => (JsonNode)new JsonObject
            {
                ["@type"] = "Question",
                ["name"] = item.Question,
                ["acceptedAnswer"] = new JsonObject { ["@type"] = "Answer", ["text"] = item.Answer },
            })]),
        };
        return obj.ToJsonString(Indented);
    }

    private static string UtcIso(DateTimeOffset moment) =>
        moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    internal static string BreadcrumbList(IReadOnlyList<(string Name, string Url)> items)
        => BreadcrumbList([.. items.Select(i => (i.Name, i.Url, (IReadOnlyList<string>?)null))]);

    // DEC-412 item 6: a breadcrumb that names a place (a city, a district) carries the place's other names as `alternateName` — the only way a Russian
    // spelling reaches the markup. `name` stays Ukrainian.
    internal static string BreadcrumbList(IReadOnlyList<(string Name, string Url, IReadOnlyList<string>? AlternateNames)> items)
    {
        var elements = items.Select((item, i) =>
        {
            var element = new JsonObject
            {
                ["@type"] = "ListItem",
                ["position"] = i + 1,
                ["name"] = item.Name,
            };
            if (item.AlternateNames is { Count: > 0 } others)
                element["alternateName"] = AlternateNameArray(others);
            element["item"] = item.Url;
            return (JsonNode?)element;
        }).ToArray();

        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "BreadcrumbList",
            ["itemListElement"] = new JsonArray(elements),
        };
        return obj.ToJsonString(Indented);
    }

    internal static JsonArray AlternateNameArray(IReadOnlyList<string> names) => new(names.Select(n => JsonValue.Create(n)).ToArray<JsonNode?>());

    // schema.org writes a price as a bare number in the machine's format, with the currency in its own
    // field — deliberately NOT PublicPriceDisplay's «888 ₴», which is the human form. One source (the
    // projection's PriceKopecks), two renderings, so the card and the crawler cannot disagree (#3963).
    private const string Currency = "UAH";

    internal static string ServiceList(string studioName, string studioUrl, IReadOnlyList<PublicServiceOffering> services)
    {
        // Grouped by title, the same collapse the caller used to do with Distinct(): a studio runs the same
        // class many times a week and a crawler wants the OFFERING, not the calendar. One title can still
        // carry several prices (a weekday and a weekend rate), and picking one of them would be a false
        // claim about the other — so a split price becomes an AggregateOffer, which is the field schema.org
        // has for exactly this, rather than a silent choice.
        var elements = services
            .GroupBy(s => s.Title, StringComparer.Ordinal)
            .Select((group, i) => (JsonNode?)new JsonObject
            {
                ["@type"] = "ListItem",
                ["position"] = i + 1,
                ["item"] = new JsonObject
                {
                    ["@type"] = "Service",
                    ["name"] = group.Key,
                    ["provider"] = new JsonObject
                    {
                        ["@type"] = "LocalBusiness",
                        ["name"] = studioName,
                        ["url"] = studioUrl,
                    },
                    ["offers"] = Offers(group.Select(s => s.PriceKopecks ?? 0).ToList()),
                },
            }).ToArray();

        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "ItemList",
            ["itemListElement"] = new JsonArray(elements),
        };
        return obj.ToJsonString(Indented);
    }

    // #3740 — the Абонементи region's structured data, handed over from #3963 (spec → Абонементи, "The
    // region owes structured data"). One Offer per active plan, off the SAME GetMembershipPlansQuery read
    // the rows render from — one source, not a second count. No AggregateOffer collapse here: unlike
    // ServiceList's repeated class titles, a plan catalog is authored and each row is already its own
    // distinct offering, so there is nothing to group.
    /// <summary>The first class as an <c>Offer</c> on its own (#9977): the page that SHOWS it («Перше заняття — 300 ₴», only when the trial policy is on) names it in markup.</summary>
    internal static string FirstClassOffer(string businessId, string name, long kopecks) => MembershipOffers(businessId, [], (name, kopecks));

    /// <summary>
    /// DEC-413 item 2 — the space's memberships ARE its offers: <c>makesOffer</c> on the <c>SportsActivityLocation</c> by its <c>@id</c>, not a free-standing <c>ItemList</c> that belongs to nothing. The node carries
    /// only the <c>@id</c> and the offers; the business's own markup on the page says the rest, and a crawler merges the two by the <c>@id</c>.
    /// </summary>
    internal static string MembershipOffers(string businessId, IReadOnlyList<MembershipPlanDto> plans, (string Name, long Kopecks)? firstClass = null)
    {
        var offers = new JsonArray();
        foreach (var plan in plans)
            offers.Add(new JsonObject { ["@type"] = "Offer", ["name"] = plan.Name, ["price"] = Price(plan.PriceKopecks), ["priceCurrency"] = Currency });

        // #9977 — the first class, named as the page names it («Перше заняття — 300 ₴»), as one more Offer: it is the fact a newcomer searches for, and it is already public. Free is a price of 0.
        if (firstClass is { } first)
            offers.Add(new JsonObject { ["@type"] = "Offer", ["name"] = first.Name, ["price"] = Price(first.Kopecks), ["priceCurrency"] = Currency });

        return new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@id"] = businessId,
            ["makesOffer"] = offers,
        }.ToJsonString(Indented);
    }

    private static JsonObject Offers(IReadOnlyList<long> kopecks)
    {
        var low = kopecks.Min();
        var high = kopecks.Max();

        if (low == high)
        {
            return new JsonObject
            {
                ["@type"] = "Offer",
                ["price"] = Price(low),
                ["priceCurrency"] = Currency,
            };
        }

        return new JsonObject
        {
            ["@type"] = "AggregateOffer",
            ["lowPrice"] = Price(low),
            ["highPrice"] = Price(high),
            ["priceCurrency"] = Currency,
        };
    }

    // Invariant culture is not a style choice: a comma decimal separator on a Ukrainian-locale request
    // would make the number unparseable to a crawler, and nothing on the page would look wrong.
    private static string Price(long kopecks) =>
        Money.FromKopecks(kopecks).Uah.ToString("0.00", CultureInfo.InvariantCulture);
}

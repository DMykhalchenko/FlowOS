// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Resources;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.SEO.SocialCards;

/// <summary>
/// The words of a card. A link card is one file for every reader, so it is drawn in the platform's default language whatever language the page that links it is read in — and the page and the
/// endpoint must agree on the model they hash, so neither reads the request's culture.
/// </summary>
internal static class SocialCardText
{
    private static readonly ResourceManager Resources = new("FlowOS.Web.Resources.Localization.PublicResource", typeof(FlowOS.Web.Localization.PublicResource).Assembly);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("uk");

    internal static string Eyebrow(SocialCardKind kind) => Resources.GetString("SocialCard.Eyebrow." + SocialCardKey.Slug(kind), Culture) ?? string.Empty;

    internal static string Free => Resources.GetString("SocialCard.Free", Culture) ?? string.Empty;

    /// <summary>The platform's slogan, as the landing and the welcome screen say it.</summary>
    internal static string Slogan => Resources.GetString("Home.HeroTitle", Culture) ?? string.Empty;

    internal static CultureInfo Language => Culture;
}

/// <summary>
/// The model of each page type, from the PUBLIC fields the page already reads and nothing else (#7545): a space — its name, where it is; an instructor — name, directions, city; an event — date,
/// title, who, where, price. No builder takes a student, a booking or a payment, so a card cannot show one. A page and its source call the same builder with the same data, which is what
/// makes the card URL the page prints the one the endpoint will accept.
/// </summary>
internal static class SocialCardBuilders
{
    private const string MediaPrefix = "/media/";

    /// <summary>A stored «/media/{ref}» path or a bare ref → the ref; null for nothing or a path that is not ours.</summary>
    internal static string? MediaRefOf(string? pathOrRef)
    {
        if (string.IsNullOrWhiteSpace(pathOrRef))
            return null;

        var value = pathOrRef.Trim();
        return value.StartsWith(MediaPrefix, StringComparison.Ordinal) ? value[MediaPrefix.Length..] : value.Contains("://", StringComparison.Ordinal) ? null : value;
    }

    internal static SocialCardModel Space(StudioPublicHome home)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(home.AddressLocality))
            lines.Add(home.AddressLocality.Trim());
        if (!string.IsNullOrWhiteSpace(home.StreetAddress))
            lines.Add(home.StreetAddress.Trim());

        var photo = MediaRefOf(home.GalleryImages?.FirstOrDefault()) ?? MediaRefOf(home.LogoRef);
        // The point belongs to the gallery's own first photo; the logo that stands in for a missing photo has none.
        var hasGalleryPhoto = MediaRefOf(home.GalleryImages?.FirstOrDefault()) is not null;
        return new SocialCardModel(
            SocialCardKind.Space, SocialCardText.Eyebrow(SocialCardKind.Space), home.Name.Trim(), lines, photo,
            FocusX: hasGalleryPhoto ? home.CoverFocusX : 0.5, FocusY: hasGalleryPhoto ? home.CoverFocusY : 0.5);
    }

    internal static SocialCardModel Instructor(PublicPractitionerProfileDto profile, string? avatarRef)
    {
        var lines = new List<string>();
        var directions = profile.Disciplines.Select(d => d.Name?.Trim()).Where(n => !string.IsNullOrEmpty(n)).Take(3).ToList();
        if (directions.Count > 0)
            lines.Add(string.Join(" · ", directions));
        if (!string.IsNullOrWhiteSpace(profile.City))
            lines.Add(profile.City.Trim());

        var photo = MediaRefOf(avatarRef);
        return new SocialCardModel(SocialCardKind.Instructor, SocialCardText.Eyebrow(SocialCardKind.Instructor), profile.DisplayName.Trim(), lines, photo, Initials(profile.DisplayName));
    }

    /// <summary>The event: date and time on the studio's own clock, who and where, the price. Null for a class that is confidential — it is not on any public surface (R1, #7673).</summary>
    internal static SocialCardModel? Event(PublicSlotDetail slot, StudioTime studioTime)
    {
        if (slot.Confidential)
            return null;

        var start = studioTime.ToDisplay(slot.StartUtc);
        var lines = new List<string> { start.ToString("ddd, d MMMM, HH:mm", SocialCardText.Language) };

        var who = slot.InstructorNameableInMarkup && !string.IsNullOrWhiteSpace(slot.InstructorName)
            ? slot.InstructorName.Trim() + " · " + slot.StudioName.Trim()
            : slot.StudioName.Trim();
        lines.Add(who);

        if (slot.PriceKopecks is { } price)
            lines.Add(price == 0 ? SocialCardText.Free : PublicPriceDisplay.Format(price));

        var photo = MediaRefOf(slot.ImageUrl);
        return new SocialCardModel(SocialCardKind.Event, SocialCardText.Eyebrow(SocialCardKind.Event), slot.Title.Trim(), lines, photo);
    }

    /// <summary>
    /// The venue-less event (<c>/events/{slotId}/book</c>): date and time, the teacher by name when their public profile is linkable, the price. Null for a class that is confidential or not open for booking —
    /// the page it belongs to is a door to book, so a draft, a cancelled or a paused class is not advertised (#11351).
    /// </summary>
    internal static SocialCardModel? VenuelessEvent(EventDetailViewModel slot, StudioTime studioTime)
    {
        if (slot.Confidential || slot.TenantId is not null || slot.Status != nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen))
            return null;

        var start = studioTime.ToDisplay(slot.StartUtc);
        var lines = new List<string> { start.ToString("ddd, d MMMM, HH:mm", SocialCardText.Language) };

        if (slot.InstructorProfileSlug is not null && !string.IsNullOrWhiteSpace(slot.InstructorDisplayName))
            lines.Add(slot.InstructorDisplayName.Trim());

        if (slot.PriceKopecks is { } price)
            lines.Add(price == 0 ? SocialCardText.Free : PublicPriceDisplay.Format(price));

        return new SocialCardModel(SocialCardKind.Event, SocialCardText.Eyebrow(SocialCardKind.Event), slot.Title.Trim(), lines, MediaRefOf(slot.CoverImageUrl));
    }

    // Two letters at most, from the first letters of the first two words of the display name.
    internal static string? Initials(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return null;

        var letters = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(w => w.FirstOrDefault(char.IsLetter))
            .Where(c => c != default).Take(2).ToArray();
        return letters.Length == 0 ? null : new string(letters).ToUpper(SocialCardText.Language);
    }
}

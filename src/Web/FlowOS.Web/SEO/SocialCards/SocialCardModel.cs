// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO.SocialCards;

/// <summary>Which page the card stands for (#7545, DEC-299 item 5).</summary>
internal enum SocialCardKind
{
    Space = 0,
    Instructor = 1,
    Event = 2,
}

/// <summary>
/// Everything a link card shows, and nothing else — this record IS the privacy boundary of the card: it has no member a student's data could travel in, so a card cannot carry
/// one. The caller fills it from the public fields of a space, an instructor or an event (a space: name, type and district; an instructor: name, directions, city;
/// an event: date, title, who, where, price) and the card key (layer 2) is a hash of exactly these values, so a changed page is a new card and an unchanged one the same.
/// </summary>
/// <param name="Kind">The page type, which decides the layout of the photo.</param>
/// <param name="Eyebrow">The small label over the title, already localised («Простір», «Викладач», «Заняття»).</param>
/// <param name="Title">The name of the space or the instructor, or the title of the event.</param>
/// <param name="Lines">The facts under the title, one per line, most important first (at most three are drawn).</param>
/// <param name="PhotoRef">The media reference of the photo, when there is one. Part of the card key; the bytes are passed to the renderer separately.</param>
/// <param name="Initials">Drawn in a circle in place of a photo (an instructor without one).</param>
internal sealed record SocialCardModel(
    SocialCardKind Kind,
    string Eyebrow,
    string Title,
    IReadOnlyList<string> Lines,
    string? PhotoRef = null,
    string? Initials = null,
    // D52-G1, DEC-424: where the photo is cropped around (0…1); the centre when nobody moved it.
    double FocusX = 0.5,
    double FocusY = 0.5);

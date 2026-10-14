// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// «Своє» (D48-A4): the owner's own wording — no key, no translation, not searchable. Group is a catalogue
// group key, or null for «Інше»; the Application handler checks it against the catalogue.
public sealed record OwnAmenity
{
    public const int MaxTextLength = 30;

    public string Text { get; }
    public string? Group { get; }

    private OwnAmenity(string text, string? group)
    {
        Text = text;
        Group = group;
    }

    public static OwnAmenity Create(string text, string? group)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("place.own_amenity_text_required");
        var trimmed = text.Trim();
        if (trimmed.Length > MaxTextLength)
            throw new InvalidOperationException("place.own_amenity_text_too_long");

        return new OwnAmenity(trimmed, string.IsNullOrWhiteSpace(group) ? null : group.Trim());
    }

    // Storage only — see PlaceAmenity.Rehydrate: a read never throws.
    public static OwnAmenity Rehydrate(string text, string? group) => new(text, group);
}

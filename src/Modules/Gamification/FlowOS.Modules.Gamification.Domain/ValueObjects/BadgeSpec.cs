// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

// DEC-248 item 3 (D20-R5) — a badge is data of a rule, not a closed enum value. The grant keeps a snapshot of it, so editing a
// rule never rewrites a badge already given.
//
// The icon is one of a FIXED set of twelve (DEC-369 addendum, owner 2026-10-19): glyphs `FlowIcon` already draws, so no badge
// needs a new picture. The set is a constant here, next to the type; a key outside it is `gamification.badge_icon_invalid`.
// Growing it is a task of its own and only with a glyph drawn to `icon-system-spec.md`.
public readonly record struct BadgeSpec
{
    public const int MaxName = 60;
    public const int MaxIconKey = 32;
    public const int MaxDescription = 200;

    public static IReadOnlyList<string> IconKeys { get; } =
    [
        "achievement", "reward", "crown", "milestone-step", "trust", "recurring",
        "attendance", "visit", "discipline-tag", "calendar", "moon", "gamification",
    ];

    public string Name { get; }
    public string IconKey { get; }
    public string? Description { get; }

    private BadgeSpec(string name, string iconKey, string? description)
    {
        Name = name;
        IconKey = iconKey;
        Description = description;
    }

    public static BadgeSpec Create(string name, string iconKey, string? description)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > MaxName)
            throw new InvalidOperationException("gamification.badge_name_invalid");

        iconKey = iconKey?.Trim() ?? string.Empty;
        if (!IconKeys.Contains(iconKey, StringComparer.Ordinal))
            throw new InvalidOperationException("gamification.badge_icon_invalid");

        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (description is { Length: > MaxDescription })
            throw new InvalidOperationException("gamification.badge_description_too_long");

        return new BadgeSpec(name, iconKey, description);
    }
}

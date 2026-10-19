// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

// DEC-248 item 3 (D20-R5) — a badge is data of a rule, not a closed enum value. The grant keeps a snapshot of it, so editing a
// rule never rewrites a badge already given. The icon is a key, not an image: which keys exist is the rule editor's registry (a
// UI slice), so the domain only holds the shape of one.
public readonly partial record struct BadgeSpec
{
    public const int MaxName = 60;
    public const int MaxIconKey = 32;
    public const int MaxDescription = 200;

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
        if (iconKey.Length is 0 or > MaxIconKey || !IconKeyShape().IsMatch(iconKey))
            throw new InvalidOperationException("gamification.badge_icon_invalid");

        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (description is { Length: > MaxDescription })
            throw new InvalidOperationException("gamification.badge_description_too_long");

        return new BadgeSpec(name, iconKey, description);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]*$")]
    private static partial Regex IconKeyShape();
}

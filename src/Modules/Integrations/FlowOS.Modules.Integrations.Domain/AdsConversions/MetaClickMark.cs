// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>Meta's ad click mark (<c>fbc</c>), made from the <c>fbclid</c> of the address a visitor came by.</summary>
public readonly record struct MetaClickMark
{
    public const int MaxClickIdLength = 1000;

    // "fb.1." + milliseconds + "." + the click id.
    public const int MaxLength = MaxClickIdLength + 32;

    private MetaClickMark(string value) => Value = value;

    public string Value { get; }

    /// <summary>Whether the address carries a click id at all: anyone can write anything after <c>fbclid=</c>.</summary>
    public static bool IsClickId(string? clickId) =>
        clickId is { Length: > 0 and <= MaxClickIdLength } && clickId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    public static MetaClickMark FromClick(string? clickId, DateTimeOffset now)
    {
        if (!IsClickId(clickId))
            throw new InvalidOperationException("ads_conversions.click_id_invalid");

        return new MetaClickMark($"fb.1.{now.ToUnixTimeMilliseconds()}.{clickId}");
    }
}

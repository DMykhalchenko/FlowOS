// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>A URL-safe page identifier, normalized to lowercase <c>[a-z0-9-]</c>.</summary>
public readonly partial record struct Slug
{
    public const int MaxLength = 200;

    public string Value { get; }

    private Slug(string value) => Value = value;

    public static Slug Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException("content.slug_invalid");

        var normalized = value.Trim().ToLowerInvariant();
        if (normalized.Length > MaxLength || !SlugPattern().IsMatch(normalized))
            throw new InvalidOperationException("content.slug_invalid");

        return new Slug(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();
}

// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>The id of a Meta dataset (a «pixel» in older wording): digits only, as Events Manager shows it.</summary>
public readonly record struct MetaDatasetId
{
    public const int MaxLength = 32;

    public string Value { get; }

    private MetaDatasetId(string value) => Value = value;

    public static MetaDatasetId Parse(string? raw)
    {
        var value = raw?.Trim() ?? string.Empty;

        // The value becomes a path segment of a Graph address, so nothing but digits may pass.
        if (value.Length is 0 or > MaxLength || !value.All(char.IsAsciiDigit))
            throw new InvalidOperationException("ads_conversions.dataset_id_invalid");

        return new MetaDatasetId(value);
    }

    public override string ToString() => Value;
}

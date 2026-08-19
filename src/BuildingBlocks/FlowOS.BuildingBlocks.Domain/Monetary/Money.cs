// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.BuildingBlocks.Domain.Monetary;

/// <summary>
/// A monetary amount in the platform's single currency (UAH), stored as an integer number of kopecks.
/// Centralises the kopecks↔UAH conversion and "F2 UAH" display so the formula has one source instead of
/// being copy-pasted across UI and application code. Aggregates keep raw <see cref="long"/> kopecks;
/// this is the shared formatter/parser used at boundaries (display, input parse).
/// </summary>
public readonly record struct Money(long Kopecks)
{
    private const decimal KopecksPerUah = 100m;

    public static Money FromKopecks(long kopecks) => new(kopecks);

    /// <summary>Convert a UAH amount (e.g. 123.45) to kopecks, rounded to the nearest kopeck.</summary>
    public static Money FromUah(decimal uah) =>
        new((long)Math.Round(uah * KopecksPerUah, MidpointRounding.AwayFromZero));

    /// <summary>The amount in major units (hryvnias), e.g. 123.45.</summary>
    public decimal Uah => Kopecks / KopecksPerUah;

    /// <summary>Invariant-culture display with two decimals and the currency suffix, e.g. "123.45 UAH".</summary>
    public string ToDisplay() => string.Create(CultureInfo.InvariantCulture, $"{Uah:F2} UAH");

    public override string ToString() => ToDisplay();
}

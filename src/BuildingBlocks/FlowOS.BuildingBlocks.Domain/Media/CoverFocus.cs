// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Media;

/// <summary>
/// The point of the cover photo that matters (D52-G1, DEC-424): x and y as fractions of the picture, 0…1 from the top-left.
/// A cover lives in two shapes (the tall hero and the wide 1.91:1 card); each is cropped around this one point, so the value is
/// a point, never a rectangle. The default is the centre.
/// </summary>
public readonly record struct CoverFocus
{
    public static readonly CoverFocus Center = new(0.5, 0.5);

    private CoverFocus(double x, double y)
    {
        X = x;
        Y = y;
    }

    public double X { get; }

    public double Y { get; }

    public static CoverFocus From(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || x < 0 || x > 1 || y < 0 || y > 1)
            throw new InvalidOperationException("media.cover_focus_invalid");

        return new CoverFocus(x, y);
    }
}

// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using System.Reflection;
using SkiaSharp;

namespace FlowOS.Web.SEO.SocialCards;

/// <summary>
/// The two faces of the link cards, read from the assembly (Resources/Fonts, outside wwwroot so they are never served — #7545, owner D52-X20): Cormorant Garamond for the title and
/// Golos Text for everything else, both SIL OFL, pinned to one google/fonts commit (see the README beside the files). No network, no system font.
/// </summary>
/// <remarks>
/// Both files are variable fonts. SkiaSharp has no call here that sets a variation axis (checked on 3.119; not re-checked on 4), but Skia's FreeType backend takes a NAMED INSTANCE from the high word of the face index
/// (instance n → <c>n &lt;&lt; 16</c>; 0 is the default instance), and the reported weight and the measured width follow it — pinned by <c>SocialCardFontsTests</c>.
/// </remarks>
internal static class SocialCardFonts
{
    private static readonly ConcurrentDictionary<(string Family, int Weight), SKTypeface> Cache = new();
    private static readonly ConcurrentDictionary<string, byte[]> Bytes = new();

    // The named instances of each file, in the order the font lists them (instance 0 is the default, the same face as instance 1).
    private static readonly Dictionary<int, int> CormorantInstances = new() { [300] = 1, [400] = 2, [500] = 3, [600] = 4, [700] = 5 };
    private static readonly Dictionary<int, int> GolosInstances = new() { [400] = 1, [500] = 2, [600] = 3, [700] = 4 };

    /// <summary>Cormorant Garamond at a named weight: 300, 400, 500, 600 or 700.</summary>
    internal static SKTypeface Display(int weight) => Load("social-card/CormorantGaramond.ttf", "Cormorant Garamond", weight, CormorantInstances);

    /// <summary>Golos Text at a named weight: 400, 500, 600 or 700.</summary>
    internal static SKTypeface Sans(int weight) => Load("social-card/GolosText.ttf", "Golos Text", weight, GolosInstances);

    private static SKTypeface Load(string resource, string family, int weight, Dictionary<int, int> instances) =>
        Cache.GetOrAdd((family, weight), _ =>
        {
            if (!instances.TryGetValue(weight, out var instance))
                throw new ArgumentOutOfRangeException(nameof(weight), weight, $"{family} has no named instance at weight {weight}");

            var bytes = Bytes.GetOrAdd(resource, name =>
            {
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                                   ?? throw new InvalidOperationException($"the font resource {name} is not in the assembly");
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                return copy.ToArray();
            });

            // FromStream, not FromData: only the stream path hands the named-instance bits of the face index to the FreeType scanner (measured — FromData returned the default instance for every weight).
            // The typeface owns the stream and reads from it for as long as it lives (cached for the process): disposing it here would leave the typeface with the default instance's metrics.
            var stream = new MemoryStream(bytes, writable: false);
            return SKTypeface.FromStream(stream, instance << 16)
                   ?? throw new InvalidOperationException($"{family} could not be read at weight {weight}");
        });
}

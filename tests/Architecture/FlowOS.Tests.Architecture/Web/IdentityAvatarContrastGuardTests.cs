using System.Globalization;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D31-T2 (#7520, DEC-289) — the initials on the avatar of a teacher in «Доступи» clear AA (4.5 : 1) in the light theme. The board draws a pale sage fill (#8a9e6c) with the dark ink
/// (#2a2620, 5.15 : 1); the page had the dark take fill under the near-black ink, which measures 2.94 : 1. <c>InkContrastGuardTests</c> classifies foreground tokens; the fill of an
/// avatar is a background, so the PAIR is read here, off the theme file, for every identity avatar fill that is painted under <c>--avatar-ink</c>.
/// </summary>
public sealed class IdentityAvatarContrastGuardTests
{
    private static readonly string Theme = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css"));

    private static string Token(string name)
    {
        var match = Regex.Match(Theme, @"^\s*" + Regex.Escape(name) + @":\s*(#[0-9a-fA-F]{6})\s*;", RegexOptions.Multiline);
        Assert.True(match.Success, $"{name} is not declared as a six-digit hex in radzen-theme.css");
        return match.Groups[1].Value;
    }

    private static double Luminance(string hex)
    {
        double Channel(int offset)
        {
            var c = int.Parse(hex.AsSpan(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }

    private static double Contrast(string a, string b)
    {
        var (hi, lo) = Luminance(a) >= Luminance(b) ? (Luminance(a), Luminance(b)) : (Luminance(b), Luminance(a));
        return (hi + 0.05) / (lo + 0.05);
    }

    [Theory]
    [InlineData("--avatar-teacher")]
    [InlineData("--avatar-tone-0")]
    [InlineData("--avatar-tone-1")]
    [InlineData("--avatar-tone-2")]
    [InlineData("--avatar-tone-3")]
    [InlineData("--avatar-tone-4")]
    [InlineData("--avatar-space")]
    public void TheInitialsOfAnIdentityAvatar_ClearAa_OnItsFill(string fill)
        => Assert.True(Contrast(Token("--avatar-ink"), Token(fill)) >= 4.5, $"--avatar-ink on {fill} is under 4.5 : 1");

    // The control: the instrument has to be able to say «no». The pair the page used to paint — the near-black ink on the dark take fill — is the 2.94 : 1 of the issue.
    [Fact]
    public void TheOldPair_NearBlackInkOnTheDarkTakeFill_IsUnderAa()
        => Assert.True(Contrast(Token("--ink-on-take"), Token("--take-hi")) < 4.5);

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Path.GetDirectoryName(dir);

        return dir ?? throw new InvalidOperationException("Repository root (FlowOS.sln) not found above the test output.");
    }
}

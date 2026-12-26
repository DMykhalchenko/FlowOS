using System.Reflection;
using FlowOS.Web.SEO.SocialCards;
using SkiaSharp;

namespace FlowOS.Tests.Component;

// #7545 (DEC-299 item 5, owner D52-X20): the link card is drawn on the server from two pinned OFL TTFs. These tests hold what the owner asked of the fonts (the weights actually apply, Cyrillic and
// Latin both draw) and what the issue asks of the card (1200×630, every text at least 40 px, nothing of a student, the same input the same bytes).
public sealed class SocialCardRendererTests
{
    private static SocialCardModel Space(string title = "Студія «Лотос»", params string[] lines) =>
        new(SocialCardKind.Space, "Простір", title, lines.Length > 0 ? lines : ["Йога · студія · Поділ", "вул. Сагайдачного, 12, Київ"]);

    private static SKBitmap Decode(byte[] png) => SKBitmap.Decode(png);

    private static int InkPixels(SKBitmap bitmap, SKRectI area)
    {
        var count = 0;
        var paper = new SKColor(0xe8, 0xdd, 0xc8);
        for (var y = area.Top; y < area.Bottom; y++)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                if (bitmap.GetPixel(x, y) != paper)
                    count++;
            }
        }

        return count;
    }

    [Fact]
    public void ACard_Is1200By630_APng()
    {
        var png = SocialCardRenderer.Render(Space());

        using var bitmap = Decode(png);
        Assert.Equal(1200, bitmap.Width);
        Assert.Equal(630, bitmap.Height);
        Assert.Equal(0x89, png[0]);
        Assert.Equal((byte)'P', png[1]);
    }

    [Fact]
    public void TheSameInput_DrawsTheSameBytes_AChangedTitle_DrawsAnotherCard()
    {
        Assert.Equal(SocialCardRenderer.Render(Space()), SocialCardRenderer.Render(Space()));
        Assert.NotEqual(SocialCardRenderer.Render(Space()), SocialCardRenderer.Render(Space("Студія «Лотос» · нове")));
    }

    [Fact]
    public void EveryTextOnTheCard_IsAtLeast40Px_AtTheFullWidth()
    {
        Assert.Equal(40, SocialCardRenderer.MinFontSize);
        Assert.All(new[] { SocialCardRenderer.TitleSize, SocialCardRenderer.BodySize, SocialCardRenderer.EyebrowSize, SocialCardRenderer.AddressSize },
            size => Assert.True(size >= SocialCardRenderer.MinFontSize, $"a text of {size} px"));
    }

    // The privacy boundary is the shape of the model: there is no member a student's data could travel in.
    [Fact]
    public void TheModel_HasNoMemberForAStudent()
    {
        var members = typeof(SocialCardModel).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name != "EqualityContract").Select(p => p.Name).OrderBy(n => n).ToArray();

        // FocusX / FocusY (D52-G1, DEC-424): where the photo is cropped, two numbers, nothing of a student.
        Assert.Equal(["Eyebrow", "FocusX", "FocusY", "Initials", "Kind", "Lines", "PhotoRef", "Title"], members);
    }

    // The owner's condition 3: a variable font must give the weight asked for, not only the default one.
    [Theory]
    [InlineData(400)]
    [InlineData(500)]
    [InlineData(600)]
    [InlineData(700)]
    public void Golos_ReportsTheWeightAsked_AndCoversCyrillicAndLatin(int weight)
    {
        // The typefaces are cached for the process and shared: a test never disposes one.
        var typeface = SocialCardFonts.Sans(weight);
        using var font = new SKFont(typeface);

        Assert.Equal(weight, typeface.FontStyle.Weight);
        Assert.True(font.ContainsGlyph('П') && font.ContainsGlyph('ї') && font.ContainsGlyph('H') && font.ContainsGlyph('₴'));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(400)]
    [InlineData(600)]
    [InlineData(700)]
    public void Cormorant_ReportsTheWeightAsked_AndCoversCyrillicAndLatin(int weight)
    {
        var typeface = SocialCardFonts.Display(weight);
        using var font = new SKFont(typeface);

        Assert.Equal(weight, typeface.FontStyle.Weight);
        Assert.True(font.ContainsGlyph('Я') && font.ContainsGlyph('є') && font.ContainsGlyph('Q'));
    }

    // A heavier instance is a different drawing, not the default one under another name: its text measures wider and puts more ink on the same area.
    [Fact]
    public void TheHeavierInstance_IsWider_AndDarker_ThanTheLighterOne()
    {
        const string text = "Привіт, студія Flow";
        using var regular = new SKFont(SocialCardFonts.Sans(400), 64);
        using var bold = new SKFont(SocialCardFonts.Sans(700), 64);
        Assert.True(bold.MeasureText(text) > regular.MeasureText(text), $"Golos 700 {bold.MeasureText(text)} vs 400 {regular.MeasureText(text)}");

        using var light = new SKFont(SocialCardFonts.Display(300), 64);
        using var semi = new SKFont(SocialCardFonts.Display(600), 64);
        Assert.True(semi.MeasureText(text) > light.MeasureText(text), $"Cormorant 600 {semi.MeasureText(text)} vs 300 {light.MeasureText(text)}");

        static int Ink(SKFont font, string s)
        {
            using var bitmap = new SKBitmap(900, 120);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
            canvas.DrawText(s, 10, 80, SKTextAlign.Left, font, paint);
            var dark = 0L;
            for (var y = 0; y < bitmap.Height; y++)
                for (var x = 0; x < bitmap.Width; x++)
                    dark += 255 - bitmap.GetPixel(x, y).Red;
            return (int)(dark / 255);
        }

        Assert.True(Ink(bold, text) > Ink(regular, text), $"ink 700 {Ink(bold, text)} vs 400 {Ink(regular, text)}");
    }

    [Fact]
    public void AWeightTheFontDoesNotName_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SocialCardFonts.Sans(450));
        Assert.Throws<ArgumentOutOfRangeException>(() => SocialCardFonts.Display(900));
    }

    [Fact]
    public void ALongTitle_WrapsToTheRoom_AndEndsWithAnEllipsis_NeverShrinks()
    {
        var title = string.Join(' ', Enumerable.Repeat("Дуже довга назва простору для практики йоги й медитації", 6));
        using var font = new SKFont(SocialCardFonts.Display(600), SocialCardRenderer.TitleSize);

        var lines = SocialCardRenderer.Wrap(title, font, 1072, 3);

        Assert.Equal(3, lines.Count);
        Assert.EndsWith("…", lines[^1]);
        Assert.All(lines, l => Assert.True(font.MeasureText(l) <= 1072 + 1, l));
        var png = SocialCardRenderer.Render(Space(title));
        using var bitmap = Decode(png);
        Assert.Equal(630, bitmap.Height);
    }

    [Fact]
    public void AWordLongerThanALine_IsBrokenByCharacter()
    {
        using var font = new SKFont(SocialCardFonts.Display(600), SocialCardRenderer.TitleSize);

        var lines = SocialCardRenderer.Wrap(new string('Ш', 80), font, 700, 3);

        Assert.True(lines.Count >= 2);
        Assert.All(lines, l => Assert.True(font.MeasureText(l) <= 700 + 1));
    }

    [Fact]
    public void CyrillicAndLatin_BothDrawInk_InTheTitleBand()
    {
        using var cyrillic = Decode(SocialCardRenderer.Render(Space("Студія")));
        using var latin = Decode(SocialCardRenderer.Render(Space("Studio")));
        using var empty = Decode(SocialCardRenderer.Render(Space(" ", "")));

        var band = new SKRectI(64, 176, 700, 250);
        Assert.True(InkPixels(cyrillic, band) > 800);
        Assert.True(InkPixels(latin, band) > 800);
        Assert.True(InkPixels(empty, band) < InkPixels(cyrillic, band) / 4, "a blank title draws almost nothing");
    }

    [Fact]
    public void APhoto_FillsTheRightSquare_AndNarrowsNothingWithoutOne()
    {
        using var photo = new SKBitmap(400, 300);
        using (var canvas = new SKCanvas(photo))
            canvas.Clear(new SKColor(30, 90, 140));
        using var encoded = SKImage.FromBitmap(photo).Encode(SKEncodedImageFormat.Jpeg, 90);

        using var with = Decode(SocialCardRenderer.Render(Space(), encoded.ToArray()));
        using var without = Decode(SocialCardRenderer.Render(Space()));

        var right = new SKRectI(848, 176, 1136, 464);
        Assert.True(InkPixels(with, right) > 80_000, "the photo fills the square");
        Assert.True(InkPixels(without, right) < 100, "no photo draws nothing there for a space");
        Assert.InRange((int)with.GetPixel(992, 320).Red, 24, 36);
    }

    [Fact]
    public void AnInstructorWithoutAPhoto_GetsTheInitialsInACircle()
    {
        var model = new SocialCardModel(SocialCardKind.Instructor, "Викладач", "Олена Коваль", ["Хатха-йога · Пілатес", "Київ"], Initials: "ол");

        using var bitmap = Decode(SocialCardRenderer.Render(model));

        Assert.True(InkPixels(bitmap, new SKRectI(848, 176, 1136, 464)) > 60_000, "the circle is drawn");
    }

    [Fact]
    public void AnUnreadablePhoto_IsIgnored_TheCardStillDraws()
    {
        var png = SocialCardRenderer.Render(Space(), [1, 2, 3, 4]);

        using var bitmap = Decode(png);
        Assert.Equal(1200, bitmap.Width);
    }

    // For a person to look at: the three kinds written beside the tests (not asserted).
    [Fact]
    public void TheThreeKinds_Render()
    {
        var folder = Environment.GetEnvironmentVariable("FLOWOS_SOCIAL_CARD_SAMPLES");
        var event1 = new SocialCardModel(SocialCardKind.Event, "Заняття", "Ранкова хатха-йога для початківців", ["сб, 29 листопада, 09:30", "Олена Коваль · студія «Лотос»", "400 ₴"]);
        var instructor = new SocialCardModel(SocialCardKind.Instructor, "Викладач", "Олена Коваль", ["Хатха-йога · Пілатес · Медитація", "Київ"], Initials: "ОК");

        foreach (var (name, model) in new[] { ("space", Space()), ("event", event1), ("instructor", instructor) })
        {
            var png = SocialCardRenderer.Render(model);
            Assert.True(png.Length > 5_000);
            if (!string.IsNullOrEmpty(folder))
                File.WriteAllBytes(Path.Combine(folder, $"card-{name}.png"), png);
        }
    }

    // ── the platform's own card (og-default) ──────────────────────────────────────────────────

    private static string DefaultCardPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "src", "Web", "FlowOS.Web", "wwwroot", "brand", "og-default.png");
    }

    // The file in the repository IS the renderer's output (set FLOWOS_REGENERATE_OG_DEFAULT=1 to write it), so the address cannot drift back below the 40 px floor without this test saying so.
    [Fact]
    public void TheCheckedInDefaultCard_IsWhatTheRendererDraws()
    {
        var drawn = SocialCardRenderer.RenderDefault();
        if (Environment.GetEnvironmentVariable("FLOWOS_REGENERATE_OG_DEFAULT") == "1")
            File.WriteAllBytes(DefaultCardPath(), drawn);

        using var expected = SKBitmap.Decode(drawn);
        using var actual = SKBitmap.Decode(File.ReadAllBytes(DefaultCardPath()));

        Assert.Equal((1200, 630), (actual.Width, actual.Height));
        var different = 0;
        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                var (a, b) = (expected.GetPixel(x, y), actual.GetPixel(x, y));
                if (Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue) > 60)
                    different++;
            }
        }

        // A re-rasteriser may move a few edge pixels; a different card moves thousands.
        Assert.True(different < 1_500, $"og-default.png differs from the renderer's card in {different} pixels — regenerate it with FLOWOS_REGENERATE_OG_DEFAULT=1");
    }

    [Fact]
    public void TheDefaultCard_HasTheAddressAtTheFortyPixelFloor()
    {
        using var bitmap = SKBitmap.Decode(SocialCardRenderer.RenderDefault());
        var paper = new SKColor(0xe8, 0xdd, 0xc8);

        // The rows of ink in the address band: a 40 px line of «flowos.in.ua» (ascenders f, l, i) spans well over the ~19 px of the old 26 px address.
        int first = -1, last = -1;
        for (var y = 500; y < 600; y++)
        {
            var ink = false;
            for (var x = 400; x < 800 && !ink; x++)
                ink = bitmap.GetPixel(x, y) != paper;
            if (ink)
            {
                if (first < 0) first = y;
                last = y;
            }
        }

        Assert.True(first > 0, "the address is drawn");
        Assert.InRange(last - first, 28, 48);
        Assert.Equal(40, SocialCardRenderer.AddressSize);
    }
}

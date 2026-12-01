// SPDX-License-Identifier: Apache-2.0
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Presentation;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Net.Codecrete.QrCodeGenerator;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7631 (DEC-340 item 3) — the QR files of the space link and of a class. A file "decodes to the link" when its dark
// modules are exactly those of the code of that link: the grid is rebuilt from the SVG path and from the PNG pixels
// and compared cell by cell with the encoder's own, so the claim is about the drawing, not about the encoder's input.
public sealed partial class QrEndpointTests
{
    private const string Origin = "https://flowos.in.ua";
    private static readonly Guid SlotId = new("a1b2c3d4-0000-4000-8000-000000000002");
    private static readonly DateTimeOffset Start = new(2099, 10, 14, 16, 0, 0, TimeSpan.Zero);

    private const string SpaceWithMark = "https://flowos.in.ua/s/demo?utm_source=qr&utm_medium=flowos";
    private const string ClassWithMark = "https://flowos.in.ua/s/demo/book/a1b2c3d4-0000-4000-8000-000000000002?utm_source=qr&utm_medium=flowos";

    private sealed class FixedOrigin(string origin) : IPublicOrigin
    {
        public string Origin(string requestBaseUri) => origin;

        public string BaseUri(string requestBaseUri) => origin + "/";
    }

    private static HttpContext Http()
    {
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("flowos.in.ua");
        return http;
    }

    private static IPublicScheduleClient Schedule(bool spaceExists, bool classExists)
    {
        var schedule = Substitute.For<IPublicScheduleClient>();
        schedule.GetStudioNapProfileAsync("demo", Arg.Any<CancellationToken>())
            .Returns(spaceExists ? Profile() : null);
        var tenant = TenantId.New();
        PublicSlotDetail? slot = classExists
            ? new PublicSlotDetail(SlotId, "Вечірня віньяса", Start, Start.AddMinutes(75), 12, 11, "Простір Дихання", tenant,
                SlotOwner.Studio(tenant), 35000, InstructorName: "Марія Бондар", Format: "InPerson")
            : null;
        schedule.GetSlotDetailAsync("demo", SlotId, Arg.Any<CancellationToken>()).Returns(new PublicSlotLookup(slot, false));
        return schedule;
    }

    private static StudioNapProfile Profile() => new("Простір Дихання", null, null, null, null, true, null, null, default!);

    private static Task<IResult> Space(bool png, bool exists = true) =>
        QrEndpoints.SpaceAsync("demo", png, Http(), Schedule(exists, true), new FixedOrigin(Origin), CancellationToken.None);

    private static Task<IResult> Class(bool png, bool exists = true) =>
        QrEndpoints.ClassAsync("demo", SlotId, png, Http(), Schedule(true, exists), new FixedOrigin(Origin), CancellationToken.None);

    private static string SvgOf(IResult result) => Assert.IsType<ContentHttpResult>(result).ResponseContent!;

    private static byte[] PngOf(IResult result) => Assert.IsType<FileContentHttpResult>(result).FileContents.ToArray();

    [Fact]
    public async Task TheSpaceSvg_DrawsTheCodeOfTheSpaceLinkWithTheMarkQr()
    {
        var result = await Space(png: false);

        Assert.Equal("image/svg+xml; charset=utf-8", Assert.IsType<ContentHttpResult>(result).ContentType);
        AssertSameModules(QrCode.EncodeText(SpaceWithMark, QrCode.Ecc.Medium), ModulesOfSvg(SvgOf(result)));
    }

    [Fact]
    public async Task TheSpacePng_DrawsTheCodeOfTheSpaceLinkWithTheMarkQr()
    {
        var result = await Space(png: true);

        Assert.Equal("image/png", Assert.IsType<FileContentHttpResult>(result).ContentType);
        AssertSameModules(QrCode.EncodeText(SpaceWithMark, QrCode.Ecc.Medium), ModulesOfPng(PngOf(result)));
    }

    [Fact]
    public async Task TheClassSvg_DrawsTheCodeOfTheBookingLinkWithTheMarkQr()
    {
        AssertSameModules(QrCode.EncodeText(ClassWithMark, QrCode.Ecc.Medium), ModulesOfSvg(SvgOf(await Class(png: false))));
    }

    [Fact]
    public async Task TheClassPng_DrawsTheCodeOfTheBookingLinkWithTheMarkQr()
    {
        AssertSameModules(QrCode.EncodeText(ClassWithMark, QrCode.Ecc.Medium), ModulesOfPng(PngOf(await Class(png: true))));
    }

    [Fact]
    public async Task TheCodeOfTheLinkWithoutTheMark_IsNotTheCodeServed()
    {
        var plain = QrCode.EncodeText("https://flowos.in.ua/s/demo", QrCode.Ecc.Medium);
        var served = ModulesOfSvg(SvgOf(await Space(png: false)));

        Assert.False(Matches(plain, served));
    }

    [Fact]
    public async Task ASpaceThatCannotBeShown_Answers404_InBothFormats()
    {
        Assert.IsType<NotFound>(await Space(png: false, exists: false));
        Assert.IsType<NotFound>(await Space(png: true, exists: false));
    }

    [Fact]
    public async Task AClassThatCannotBeShown_Answers404_InBothFormats()
    {
        Assert.IsType<NotFound>(await Class(png: false, exists: false));
        Assert.IsType<NotFound>(await Class(png: true, exists: false));
    }

    [Fact]
    public void ASlugWithReservedCharacters_IsEscapedInTheLink()
    {
        Assert.Equal(
            "https://flowos.in.ua/s/a%20b%2Fc?utm_source=qr&utm_medium=flowos",
            EntryPointLinks.SpaceLink(Origin, "a b/c", EntryPointLinks.Qr));
    }

    private static void AssertSameModules(QrCode expected, HashSet<(int X, int Y)> drawn) =>
        Assert.True(Matches(expected, drawn));

    private static bool Matches(QrCode expected, HashSet<(int X, int Y)> drawn)
    {
        var count = 0;
        for (var y = 0; y < expected.Size; y++)
        {
            for (var x = 0; x < expected.Size; x++)
            {
                var dark = expected.GetModule(x, y);
                if (dark != drawn.Contains((x, y)))
                    return false;
                count += dark ? 1 : 0;
            }
        }

        return drawn.Count == count;
    }

    private static HashSet<(int X, int Y)> ModulesOfSvg(string svg)
    {
        var path = Regex.Match(svg, "<path d=\"([^\"]+)\"").Groups[1].Value;
        var modules = new HashSet<(int X, int Y)>();
        foreach (Match m in RunPattern().Matches(path))
        {
            var x0 = int.Parse(m.Groups[1].Value) - QrCodeSvg.QuietZoneModules;
            var y = int.Parse(m.Groups[2].Value) - QrCodeSvg.QuietZoneModules;
            for (var i = 0; i < int.Parse(m.Groups[3].Value); i++)
                modules.Add((x0 + i, y));
        }

        return modules;
    }

    [GeneratedRegex(@"M(\d+),(\d+)h(\d+)v1h-\d+z")]
    private static partial Regex RunPattern();

    // A 1-bit palette PNG, the shape ToPngBitmap writes: the pixel in the middle of each module cell is a palette index, and
    // the palette says which index is black.
    private static HashSet<(int X, int Y)> ModulesOfPng(byte[] png)
    {
        Assert.True(png.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }));
        int width = 0, height = 0, bitDepth = 0, colorType = -1;
        byte[] palette = [];
        using var idat = new MemoryStream();
        var offset = 8;
        while (offset < png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset, 4));
            var type = Encoding.ASCII.GetString(png, offset + 4, 4);
            var data = png.AsSpan(offset + 8, length);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data[..4]);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..8]);
                bitDepth = data[8];
                colorType = data[9];
            }
            else if (type == "PLTE")
            {
                palette = data.ToArray();
            }
            else if (type == "IDAT")
            {
                idat.Write(data);
            }

            offset += 12 + length;
        }

        Assert.Equal(width, height);
        Assert.Equal((1, 3), (bitDepth, colorType));
        idat.Position = 0;
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
            z.CopyTo(raw);
        var pixels = raw.ToArray();
        var stride = ((width + 7) / 8) + 1;
        Assert.Equal(height * stride, pixels.Length);

        var side = (width / QrEndpointPngScale) - (2 * QrCodeSvg.QuietZoneModules);
        var modules = new HashSet<(int X, int Y)>();
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                var py = ((y + QrCodeSvg.QuietZoneModules) * QrEndpointPngScale) + (QrEndpointPngScale / 2);
                var px = ((x + QrCodeSvg.QuietZoneModules) * QrEndpointPngScale) + (QrEndpointPngScale / 2);
                Assert.Equal(0, pixels[py * stride]);
                var index = (pixels[(py * stride) + 1 + (px / 8)] >> (7 - (px % 8))) & 1;
                if (palette[index * 3] < 128)
                    modules.Add((x, y));
            }
        }

        return modules;
    }

    private const int QrEndpointPngScale = QrCodeImages.PngModulePixels;
}

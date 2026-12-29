// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>#13784 — `photo-fallback.js` puts the initials in place of a face or a logo that did not load. Jint runs the SHIPPED file against a minimal DOM stub.</summary>
public sealed class PhotoFallbackScriptTests
{
    private const string Stub = """
        var handlers = {}, photos = [];
        var document = {
            addEventListener: function (name, fn, capture) { handlers[name] = { run: fn, capture: capture === true }; },
            querySelectorAll: function () { return photos; }
        };
        function addEventListener(name, fn) { handlers['window:' + name] = { run: fn }; }
        function getComputedStyle() { return { color: 'rgb(1, 2, 3)', fontSize: '14px', fontFamily: '"Inter", sans-serif', fontWeight: '600' }; }
        function Image() { var me = this; probes.push(me); }
        var probes = [];
        function photo(tag, attrs, extra) {
            var el = {
                localName: tag, attrs: attrs, clientWidth: 40, clientHeight: 40, complete: true, naturalWidth: 0,
                getAttribute: function (n) { return n in attrs ? attrs[n] : null; },
                setAttribute: function (n, v) { attrs[n] = v; },
                removeAttribute: function (n) { delete attrs[n]; },
                matches: function () { return 'data-initials' in attrs; }
            };
            for (var k in extra || {}) el[k] = extra[k];
            return el;
        }
        """;

    private readonly Engine _js = Load();

    private string Text(string expression) => _js.Evaluate(expression).AsString();

    [Fact]
    public void AFailedPhoto_BecomesItsInitials_InThePhotosOwnColour()
    {
        _js.Execute("var p = photo('img', { src: '/media/p.x', srcset: '/media/p.x 480w', 'data-initials': 'ОК' }); handlers.error.run({ target: p });");

        var drawn = Uri.UnescapeDataString(Text("p.attrs.src"));
        Assert.StartsWith("data:image/svg+xml,", drawn);
        Assert.Contains(">ОК</text>", drawn);
        Assert.Contains("fill=\"rgb(1, 2, 3)\"", drawn);
        Assert.False(_js.Evaluate("'srcset' in p.attrs").AsBoolean());
        Assert.True(_js.Evaluate("handlers.error.capture").AsBoolean());
    }

    [Fact]
    public void InitialsAlreadyUnderThePhoto_AreUncovered_NotDrawnTwice()
    {
        _js.Execute("var p = photo('img', { src: '/media/p.x', 'data-initials': '' }); handlers.error.run({ target: p });");

        Assert.DoesNotContain("<text", Uri.UnescapeDataString(Text("p.attrs.src")));
    }

    [Fact]
    public void AnAvatarsSvgPhoto_IsReplacedThroughItsHref()
    {
        _js.Execute("var p = photo('image', { href: '/media/p.x', 'data-initials': 'К' }); handlers.error.run({ target: p });");

        Assert.Contains(">К</text>", Uri.UnescapeDataString(Text("p.attrs.href")));
    }

    [Fact]
    public void AnImageWithoutInitials_AndADrawingItself_AreLeftAlone()
    {
        _js.Execute("""
            var cover = photo('img', { src: '/media/u.x' }), drawn = photo('img', { src: 'data:image/svg+xml,x', 'data-initials': 'К' });
            handlers.error.run({ target: cover }); handlers.error.run({ target: drawn });
            """);

        Assert.Equal("/media/u.x", Text("cover.attrs.src"));
        Assert.Equal("data:image/svg+xml,x", Text("drawn.attrs.src"));
    }

    [Fact]
    public void APhotoThatFailedBeforeTheScript_IsFoundAtLoad_AndALoadedOneIsKept()
    {
        _js.Execute("""
            var failed = photo('img', { src: '/media/p.a', 'data-initials': 'А' });
            var loaded = photo('img', { src: '/media/p.b', 'data-initials': 'Б' }, { naturalWidth: 40 });
            var loading = photo('img', { src: '/media/p.c', 'data-initials': 'В' }, { complete: false });
            photos = [failed, loaded, loading]; handlers['window:load'].run();
            """);

        Assert.StartsWith("data:", Text("failed.attrs.src"));
        Assert.Equal("/media/p.b", Text("loaded.attrs.src"));
        Assert.Equal("/media/p.c", Text("loading.attrs.src"));
    }

    [Fact]
    public void AnSvgPhotoThatFailedBeforeTheScript_IsAskedAgainAtLoad()
    {
        _js.Execute("""
            var p = photo('image', { href: '/media/p.x', 'data-initials': 'К' });
            photos = [p]; handlers['window:load'].run();
            """);
        Assert.Equal("/media/p.x", Text("probes[0].src"));
        Assert.Equal("/media/p.x", Text("p.attrs.href"));

        _js.Execute("probes[0].onerror();");

        Assert.StartsWith("data:", Text("p.attrs.href"));
    }

    [Fact]
    public void Initials_CannotBreakOutOfTheDrawing()
        => Assert.DoesNotContain("<script", Uri.UnescapeDataString(Text("flowosPhotoFallback.drawing('<script>', { width: 1, height: 1, size: 1, family: 'a', weight: '1', color: 'red' })")));

    private static Engine Load()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/photo-fallback.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                var engine = new Engine();
                engine.Execute(Stub);
                engine.Execute(File.ReadAllText(candidate));
                return engine;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{relative} was not found above {AppContext.BaseDirectory}.");
    }
}

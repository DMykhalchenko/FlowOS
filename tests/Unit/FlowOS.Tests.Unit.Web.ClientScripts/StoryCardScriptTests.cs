// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

// #14115 (boards EventStory*) — `story-card.js`, the SHIPPED module: where the lines of the picture stand and how much of a veil the text needs. A letter is measured here as 0.55 of its size.
// What this cannot cover: the drawing itself, the web font, the save and the share sheet — those are the live pass.
public sealed class StoryCardScriptTests
{
    private const string Stub = """
        function WeakMap() { } function Map() { }
        var measure = (text, font) => String(text).length * font.size * 0.55;
        var picture = (change) => Object.assign({
            name: 'Олена Коваль', title: 'Гітара для початківців', own: null, when: ['ср, 14 жовтня', '19:00–20:00'], place: 'Маріїнський парк, біля фонтану', price: '350 ₴',
            book: 'Запис', address: 'flowos.in.ua/p/olena-koval', font: 'gentle', position: 'middle', x: null, y: null }, change);
        """;

    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute(Stub + File.ReadAllText(Shipped()).Replace("export async function", "async function").Replace("export function", "function"));
        return engine;
    }

    private static string Shipped()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "src", "Web", "FlowOS.Web", "wwwroot", "js", "story-card.js");
            if (File.Exists(file))
                return file;
        }

        throw new FileNotFoundException("story-card.js");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{ own: 'Гітару можна взяти в мене, приходьте з другом', position: 'top' }")]
    [InlineData("{ position: 'bottom', font: 'bold' }")]
    [InlineData("{ title: 'Дуже довга назва заняття, яку вчителька написала від душі, щоб нічого не забути й усіх запросити', own: 'І ще один рядок, теж не короткий, про те, що взяти з собою' }")]
    [InlineData("{ title: 'Електрогітаробарабаннийансамбльдляпочатківців' }")]
    [InlineData("{ x: -500, y: -500 }")]
    [InlineData("{ x: 5000, y: 5000 }")]
    public void TheText_StaysInsideThePicture_AndNeverOverTheAddress(string change)
    {
        var js = Load();
        js.Execute($"var p = layout(picture({change}), measure);");

        Assert.True(js.Evaluate("p.lines.every(l => l.x >= 86 - 0.01 && l.x + measure(l.text, l.font) <= 1080 - 86 + 0.01)").AsBoolean());
        Assert.True(js.Evaluate("p.block.y >= 120 - 0.01").AsBoolean());
        // 38 px is what the frame of the edited picture adds around the text.
        Assert.True(js.Evaluate("p.block.y + p.block.height + 38 < p.foot.y").AsBoolean());
        Assert.True(js.Evaluate("p.foot.y + p.foot.height < 1920").AsBoolean());
    }

    [Fact]
    public void AllWordsOfTheTitle_AreDrawn()
    {
        var js = Load();

        Assert.Equal("Гітара для початківців", js.Evaluate("layout(picture({}), measure).lines.slice(1).map(l => l.text).join(' ').slice(0, 22)").AsString());
        Assert.Equal("абвгґд", js.Evaluate("wrap('абвгґд', { size: 10 }, 12, measure).join('')").AsString());
        Assert.True(js.Evaluate("wrap('абвгґд', { size: 10 }, 12, measure).length").AsNumber() > 1);
    }

    [Fact]
    public void WhatIsSwitchedOff_LeavesNoLine()
    {
        var js = Load();

        Assert.Equal("Олена Коваль|Гітара|Запис|flowos.in.ua/p/olena-koval",
            js.Evaluate("layout(picture({ title: 'Гітара', when: [], place: null, price: null }), measure).lines.map(l => l.text).join('|')").AsString());
    }

    [Fact]
    public void TheThreePlaces_StandOneUnderAnother_AndADragIsKept()
    {
        var js = Load();
        js.Execute("var y = position => layout(picture({ position, when: [], place: null }), measure).block.y;");

        Assert.True(js.Evaluate("y('top') < y('middle') && y('middle') < y('bottom')").AsBoolean());
        Assert.Equal(600, js.Evaluate("layout(picture({ when: [], place: null, x: 90, y: 600 }), measure).block.y").AsNumber());
    }

    // Every text colour on every ready background, and on a photo that is white, black or both.
    [Theory]
    [InlineData("['#8a9a6a', '#58733a', '#3d4f2a']", 3)]
    [InlineData("['#f4eee4', '#d2c2a4']", 3)]
    [InlineData("['#4a463a', '#211f1a']", 3)]
    [InlineData("['#ffffff']", 4.5)]
    [InlineData("['#000000']", 4.5)]
    [InlineData("['#ffffff', '#000000']", 4.5)]
    public void EveryTextColour_IsReadable(string background, double target)
    {
        var js = Load();
        js.Execute($$"""
            var under = {{background}}.map(rgb);
            var worst = ['#f9f5ee', '#e4cd96', '#bed0a0', '#2a2620'].map(hex => {
                var ink = rgb(hex), veil = veilFor(ink, under, {{target.ToString(System.Globalization.CultureInfo.InvariantCulture)}});
                return Math.min(...under.map(c => contrast(ink, veil === null ? c : c.map((v, i) => v + (veil.colour[i] - v) * veil.alpha))));
            });
            """);

        Assert.True(js.Evaluate("Math.min(...worst)").AsNumber() >= target, js.Evaluate("worst.join(' ')").AsString());
    }

    [Fact]
    public void ABackgroundThatIsAlreadyReadable_IsLeftAsItIs() =>
        Assert.True(Load().Evaluate("veilFor(rgb('#f9f5ee'), ['#58733a', '#3d4f2a'].map(rgb), 3) === null").AsBoolean());

    [Fact]
    public void ASecondPress_WhileTheShareSheetIsOpening_JoinsTheFirst()
    {
        var js = Load();
        js.Execute("""
            var opened = 0, close = null, answers = [];
            var navigator = { canShare: () => true, share: () => ++opened > 1 ? Promise.reject(new Error('already sharing')) : new Promise(done => { close = done; }) };
            var state = { ready: {} };
            shareNow(state).then(a => answers.push(a));
            shareNow(state).then(a => answers.push(a));
            """);
        js.Execute("close();");

        Assert.Equal(1, js.Evaluate("opened").AsNumber());
        Assert.Equal("shared,shared", js.Evaluate("answers.join()").AsString());

        js.Execute("opened = 0; shareNow(state);");
        Assert.Equal(1, js.Evaluate("opened").AsNumber());
    }
}

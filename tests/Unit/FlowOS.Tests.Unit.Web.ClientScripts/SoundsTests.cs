// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// D52-X32 — the four event sounds: the SHIPPED sounds.js under Jint with a stub AudioContext that records every voice. The numbers are the owner's (chosen by ear); the sound itself, and a real iPhone / Android, are not
/// covered here — they belong to the live pass.
public sealed class SoundsTests
{
    private const string Stub = """
        var voices = []; var posts = []; var attr = {}; var visibility = 'visible'; var clock = 100000;
        var performance = { now: function () { return clock; } };
        function Ctx() { this.currentTime = 10; this.state = 'running'; this.destination = {}; }
        Ctx.prototype.resume = function () {};
        Ctx.prototype.createGain = function () { return { gain: { setValueAtTime: function () {}, exponentialRampToValueAtTime: function () {} }, connect: function () {} }; };
        Ctx.prototype.createOscillator = function () {
            var v = { glide: null, stopAt: null };
            voices.push(v);
            v.frequency = { setValueAtTime: function (hz, t) { v.hz = hz; v.at = t; }, exponentialRampToValueAtTime: function (hz, t) { v.glide = hz; v.glideAt = t; } };
            v.connect = function () {}; v.start = function (t) { v.startAt = t; }; v.stop = function (t) { v.stopAt = t; };
            return v;
        };
        var window = globalThis; window.AudioContext = Ctx;
        var documentListeners = [];
        var document = { get visibilityState() { return visibility; }, addEventListener: function (t, fn) { documentListeners.push(t); },
            documentElement: { getAttribute: function (n) { return n in attr ? attr[n] : null; }, setAttribute: function (n, v) { attr[n] = v; } } };
        function fetch(url, o) { posts.push({ url: url, body: o.body }); return { then: function (ok) { return ok({ ok: true }); } }; }
        """;

    [Theory]
    [InlineData("payment", "1318,2637,1760")]
    [InlineData("message", "660,660")]
    [InlineData("booking", "523,659")]
    [InlineData("attention", "784,622")]
    public void EachSound_PlaysItsVoicesAtTheOwnersFrequencies(string name, string hz)
    {
        var js = Load();
        Assert.True(js.Evaluate($"flowosSounds.play('{name}')").AsBoolean());
        Assert.Equal(hz, js.Evaluate("voices.map(function (v) { return v.hz; }).join(',')").AsString());
    }

    [Fact]
    public void ThePaymentChime_StartsItsThirdVoiceEightyMillisecondsLate_AndTheMessageGlidesDown()
    {
        var js = Load();
        js.Execute("flowosSounds.play('payment');");
        Assert.Equal(0.08, js.Evaluate("voices[2].startAt - voices[0].startAt").AsNumber(), 6);
        Assert.Equal(0.9 + 0.02, js.Evaluate("voices[0].stopAt - voices[0].startAt").AsNumber(), 6);

        js = Load();
        js.Execute("flowosSounds.play('message');");
        Assert.Equal(520, js.Evaluate("voices[0].glide").AsNumber());
        Assert.Equal(0.19, js.Evaluate("voices[1].startAt - voices[0].startAt").AsNumber(), 6);
    }

    [Fact]
    public void WhenThePageSaysOff_NothingPlays_AndNoAudioContextIsEvenCreated()
    {
        var js = Load();
        js.Execute("document.documentElement.setAttribute('data-notify-sound', 'off');");
        Assert.False(js.Evaluate("flowosSounds.play('payment')").AsBoolean());
        Assert.Equal(0, js.Evaluate("voices.length").AsNumber());
        Assert.False(js.Evaluate("flowosSounds.isOn()").AsBoolean());
    }

    [Fact]
    public void AnUnknownName_PlaysNothing()
    {
        var js = Load();
        Assert.False(js.Evaluate("flowosSounds.play('click')").AsBoolean());
        Assert.Equal(0, js.Evaluate("voices.length").AsNumber());
    }

    [Fact]
    public void ThePressClickSetting_DoesNotSilenceTheEventSounds()
    {
        var js = Load();
        js.Execute("document.documentElement.setAttribute('data-press-sound', 'off');");
        Assert.True(js.Evaluate("flowosSounds.play('booking')").AsBoolean());
    }

    [Fact]
    public void Set_TakesEffectAtOnce_AndTellsTheServerWithItsOwnEndpoint()
    {
        var js = Load();
        js.Execute("flowosSounds.set(false);");
        Assert.Equal("off", js.Evaluate("attr['data-notify-sound']").AsString());
        Assert.Equal("/ui/notify-sound", js.Evaluate("posts[0].url").AsString());
        Assert.Equal("enabled=false", js.Evaluate("posts[0].body").AsString());
    }

    [Fact]
    public void Notify_PlaysOnce_AndNotAgainWithinTenSeconds_WhateverTheSound()
    {
        var js = Load();
        Assert.True(js.Evaluate("flowosSounds.notify('payment')").AsBoolean());
        js.Execute("clock += 9999;");
        Assert.False(js.Evaluate("flowosSounds.notify('booking')").AsBoolean());
        Assert.Equal(3, js.Evaluate("voices.length").AsNumber()); // only the payment chime's three voices
        js.Execute("clock += 1;");
        Assert.True(js.Evaluate("flowosSounds.notify('booking')").AsBoolean());
        Assert.Equal(5, js.Evaluate("voices.length").AsNumber());
    }

    [Fact]
    public void Notify_IsSilent_InAHiddenTab_AndDoesNotSpendTheGap()
    {
        var js = Load();
        js.Execute("visibility = 'hidden';");
        Assert.False(js.Evaluate("flowosSounds.notify('attention')").AsBoolean());
        js.Execute("visibility = 'visible';");
        Assert.True(js.Evaluate("flowosSounds.notify('attention')").AsBoolean());
    }

    [Fact]
    public void Notify_RespectsTheSwitch_AndASilentAttemptDoesNotSpendTheGap()
    {
        var js = Load();
        js.Execute("document.documentElement.setAttribute('data-notify-sound', 'off');");
        Assert.False(js.Evaluate("flowosSounds.notify('payment')").AsBoolean());
        js.Execute("document.documentElement.setAttribute('data-notify-sound', 'on');");
        Assert.True(js.Evaluate("flowosSounds.notify('payment')").AsBoolean());
    }

    private static Engine Load()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        var js = new Engine();
        js.Execute(Stub);
        js.Execute(File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "wwwroot", "js", "sounds.js")));
        return js;
    }
}

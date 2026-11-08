// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K12: the numbers of the owner's click, held in the script — plays on release only, 60 ms gate, 35 ms «пузырёк» ≈ −24 dB, vibrate(8) on touch, off when the page says off. The sound itself is judged by ear.
public sealed class PressSoundScriptGuardTests
{
    private static readonly string Script = ReadText("src", "Web", "FlowOS.Web", "wwwroot", "js", "press-sound.js");

    [Fact]
    public void ThePop_IsTheAgreedBubble()
    {
        Assert.Contains("setValueAtTime(260", Script);
        Assert.Contains("exponentialRampToValueAtTime(110, t + 0.035)", Script);
        Assert.Contains("setValueAtTime(0.063", Script); // 20·log10(0.063) ≈ −24 dB
        Assert.Contains("osc.stop(t + 0.04)", Script);   // ≤ 40 ms
    }

    [Fact]
    public void ItPlaysOnRelease_NeverOnHover_AndNotMoreOftenThanEverySixtyMilliseconds()
    {
        Assert.Contains("addEventListener('pointerup'", Script);
        Assert.DoesNotContain("pointerenter", Script);
        Assert.DoesNotContain("mouseover", Script);
        Assert.Contains("FLOWOS_PRESS_GATE_MS = 60", Script);
        Assert.Matches(@"now - flowosPressLastAt < FLOWOS_PRESS_GATE_MS\) return", Script);
    }

    [Fact]
    public void AFlatKey_IsSilent_AndAPhoneGetsEightMillisecondsOfVibration()
    {
        Assert.Contains("target.disabled || target.getAttribute('aria-disabled') === 'true'", Script);
        Assert.Contains("e.pointerType === 'touch' && navigator.vibrate", Script);
        Assert.Contains("navigator.vibrate(8)", Script);
    }

    [Fact]
    public void ItIsOnUnlessThePageSaysOff_AndOffMeansNoSoundAndNoWarmUp()
    {
        Assert.Contains("getAttribute('data-press-sound') !== 'off'", Script);
        Assert.Equal(2, Regex.Matches(Script, @"if \(!flowosPressSoundIsOn\(\)\) return;|if \(flowosPressSoundIsOn\(\)\) flowosPressContextGet\(\);").Count);
    }

    private static string ReadText(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine([dir!, .. path]));
    }
}

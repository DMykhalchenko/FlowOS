// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FlowOS.App.PlatformServices;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13981 — a web view too old to draw the app is told from one that can, and the page shown instead needs nothing new.
public sealed class ShellWebViewTests
{
    [Theory]
    [InlineData("Mozilla/5.0 (Linux; Android 7.0; SM-J530FM Build/NRD90M; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/75.0.3770.101 Mobile Safari/537.36", true)]
    [InlineData("Mozilla/5.0 (Linux; Android 8.1.0; wv) Version/4.0 Chrome/110.0.5481.153 Mobile Safari/537.36", true)]
    [InlineData("Mozilla/5.0 (Linux; Android 8.1.0; wv) Version/4.0 Chrome/111.0.5563.116 Mobile Safari/537.36", false)]
    [InlineData("Mozilla/5.0 (Linux; Android 10; H8324; wv) Version/4.0 Chrome/153.0.8010.36 Mobile Safari/537.36", false)]
    [InlineData("Mozilla/5.0 (Linux; Android 7.0) AppleWebKit/537.36 Version/4.0 Mobile Safari/537.36", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyAReadAndLowerVersion_IsTooOld(string? userAgent, bool tooOld) =>
        Assert.Equal(tooOld, ShellWebView.IsTooOld(userAgent));

    [Fact]
    public void TheUpdate_IsThePageOfThatPackage()
    {
        Assert.Equal("https://play.google.com/store/apps/details?id=com.android.chrome", ShellWebView.StoreAddress("com.android.chrome"));
        Assert.Equal("market://details?id=com.google.android.webview", ShellWebView.StoreAppAddress("com.google.android.webview"));
    }

    [Theory]
    [InlineData(true, "dark")]
    [InlineData(false, "light")]
    public void TheDocument_NamesItsLanguageAndTheme_AndRunsNoScript(bool dark, string theme)
    {
        var html = ShellWebView.Document("<main>x</main>", "uk", dark);

        Assert.StartsWith("<!DOCTYPE html>", html, StringComparison.Ordinal);
        Assert.Contains($"<html lang=\"uk\" data-theme=\"{theme}\">", html, StringComparison.Ordinal);
        Assert.Contains("<main>x</main>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
    }

    // What an old web view does not know it drops without a word, so the page would lose its colours exactly on the phones it is for.
    [Fact]
    public void TheStylesheet_UsesNothingAnOldWebViewDoesNotKnow()
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(AppRoot(), "wwwroot", "old-browser.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        Assert.Contains(".ob-page", css, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"color-mix|:has\(|@container|@layer|\binset\b|\d[dsl]vh|\bgap\s*:|:is\(|:where\(|\b(min|max|clamp)\(|aspect-ratio|&", css);
    }

    [Fact]
    public void TheStartPage_SaysNothingInEnglishWhileItLoads() =>
        Assert.Contains("<div id=\"app\"></div>", File.ReadAllText(Path.Combine(AppRoot(), "wwwroot", "index.html")), StringComparison.Ordinal);

    private static string AppRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "src", "App", "FlowOS.App"));
}

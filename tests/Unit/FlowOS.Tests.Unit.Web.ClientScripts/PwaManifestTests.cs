// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

// #10677 layer 3 — the installable app's identity and the notification's status-bar glyph. Chrome on Android draws a grey square for a notification without a monochrome `badge`, and offers the «rich»
// install window only with narrow screenshots; the manifest names them, and every file it names must exist or the install silently loses them.
public sealed class PwaManifestTests
{
    [Fact]
    public void TheManifest_HasAStableIdentity_AndTheMembersTheInstallWindowAsksFor()
    {
        var m = Manifest();

        Assert.Equal("/", m.GetProperty("id").GetString());
        Assert.Equal("uk", m.GetProperty("lang").GetString());
        Assert.Equal("ltr", m.GetProperty("dir").GetString());
        Assert.False(string.IsNullOrWhiteSpace(m.GetProperty("description").GetString()));
        Assert.Equal("navigate-existing", m.GetProperty("launch_handler").GetProperty("client_mode").GetString());
        Assert.NotEmpty(m.GetProperty("categories").EnumerateArray());
        Assert.Equal(3, m.GetProperty("shortcuts").GetArrayLength());
    }

    [Fact]
    public void ThreeNarrowScreenshots_AreNamed_AndEveryFileTheManifestNamesExists()
    {
        var m = Manifest();
        var shots = m.GetProperty("screenshots").EnumerateArray().ToList();

        Assert.Equal(3, shots.Count);
        Assert.All(shots, s => Assert.Equal("narrow", s.GetProperty("form_factor").GetString()));

        var files = shots.Select(s => s.GetProperty("src").GetString()!)
            .Concat(m.GetProperty("icons").EnumerateArray().Select(i => i.GetProperty("src").GetString()!));
        // The control: the check can fail — a file that is not there is reported by name.
        Assert.DoesNotContain(files, f => !File.Exists(Path.Combine(Wwwroot(), f)));
    }

    [Fact]
    public void TheNotificationBadge_IsTheMonochromeGlyph_NotTheColourIcon()
    {
        var worker = File.ReadAllText(Path.Combine(Wwwroot(), "service-worker.js"));

        Assert.Contains("badge: '/icons/badge-96.png'", worker);
        Assert.DoesNotContain("badge: '/icons/icon-192.png'", worker);
        Assert.True(File.Exists(Path.Combine(Wwwroot(), "icons", "badge-96.png")));
    }

    private static JsonElement Manifest() => JsonDocument.Parse(File.ReadAllText(Path.Combine(Wwwroot(), "manifest.webmanifest"))).RootElement.Clone();

    private static string Wwwroot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "src", "Web", "FlowOS.Web", "wwwroot");
    }
}

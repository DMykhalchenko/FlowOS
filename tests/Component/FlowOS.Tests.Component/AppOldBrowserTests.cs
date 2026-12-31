// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #13981 — the app on a phone whose web view is too old (boards AppOldBrowser, AppOldBrowserDark).
public sealed class AppOldBrowserTests : FlowOSTestContext
{
    private const string Store = "https://play.google.com/store/apps/details?id=com.android.chrome";

    [Theory]
    [InlineData("uk", "Браузер телефона застарів.", "Оновіть його й відкрийте FlowOS знову.", "Оновити", "Відкриється Google Play")]
    [InlineData("en", "Your browser is out of date.", "Update it and open FlowOS again.", "Update", "Google Play will open")]
    public void ItSaysWhatIsWrong_AndTheOneKeyLeadsToTheUpdate(string language, string title, string lede, string key, string note)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(language);
        try
        {
            var cut = Render<AppOldBrowser>(p => p.Add(s => s.UpdateAddress, Store));

            Assert.Equal(title, cut.Find("h1").TextContent);
            Assert.Equal(lede, cut.Find(".ob-lede").TextContent);
            Assert.Equal(note, cut.Find(".ob-note").TextContent);
            var link = Assert.Single(cut.FindAll("a, button"));
            Assert.Equal(key, link.TextContent);
            Assert.Equal(Store, link.GetAttribute("href"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}

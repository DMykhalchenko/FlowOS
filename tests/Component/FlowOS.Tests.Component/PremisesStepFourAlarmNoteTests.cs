// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.Web.Components.Pages.Practitioner;
using Xunit;

namespace FlowOS.Tests.Component;

// #12024 (board NewSpace4, D22-A1): the note under the alarm rule says what happens — a quiet banner in the app with the route to the
// shelter — and promises no notification, because FlowOS never pushes an alarm (PushEventCatalog).
public sealed class PremisesStepFourAlarmNoteTests : FlowOSTestContext
{
    private const string BoardNote =
        "Правило бачать учні до запису. Під час тривоги записані бачать у застосунку тиху плашку зі станом заняття й маршрутом до укриття — без сповіщень і звуку.";

    private IRenderedComponent<PremisesStepFour> Render() =>
        Render<PremisesStepFour>(p => p.Add(c => c.Where, "Підвал будинку"));

    [Fact]
    public void TheNote_InUkrainian_IsTheBoardsSentence()
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");

            Assert.Equal(BoardNote, Render().Find(".premises-alarm-note").TextContent.Trim());
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void TheNote_InEnglish_PromisesNoNotification()
    {
        var note = Render().Find(".premises-alarm-note").TextContent;

        Assert.Contains("quiet banner in the app", note);
        Assert.Contains("no notification", note);
        Assert.DoesNotContain("gets a notification", note);
    }
}

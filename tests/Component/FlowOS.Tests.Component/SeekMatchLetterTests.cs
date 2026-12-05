// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Xunit;

namespace FlowOS.Tests.Component;

// Board SeekMatchEmail (D52-X63q, #12147): the classes of a notice as rows, the request's term, «Записатися» and «Закрити запит».
public sealed class SeekMatchLetterTests
{
    private static readonly Dictionary<string, string> Parameters = new()
    {
        ["SeekClass1"] = "Yin by Maria",
        ["SeekWhen1"] = "wed 19:00",
        ["SeekPlaces1"] = "free",
        ["SeekClass2"] = "Hatha by Olena",
        ["SeekWhen2"] = "thu 08:00",
        ["Searched"] = "yin yoga",
        ["ValidUntil"] = "13 November",
        [NotificationParameterKeys.TargetRoute] = "/me/event/0f0e0d0c-0b0a-0908-0706-050403020100",
    };

    private static string Compose(Dictionary<string, string> parameters) =>
        TestEmailLetterComposer.Create(baseUrl: "https://flow.test")
            .Compose(SeekMatchNotificationHandler.TemplateKey, "subject", "body", parameters)!;

    [Fact]
    public void TheLetter_ListsEveryClassOfTheNotice_AndOffersToBookAndToCloseTheRequest()
    {
        var html = Compose(Parameters);

        Assert.Contains("Yin by Maria", html);
        Assert.Contains("Hatha by Olena", html);
        Assert.Contains("yin yoga", html);
        Assert.Contains("13 November", html);
        Assert.Contains("https://flow.test/me/event/0f0e0d0c-0b0a-0908-0706-050403020100", html);
        Assert.Contains("https://flow.test/me/requests", html);
        Assert.DoesNotContain("{", html.Split("</style>")[1]);
    }

    [Fact]
    public void WithoutADateOrADiscipline_TheLetterSaysNeither()
    {
        var parameters = new Dictionary<string, string>(Parameters);
        parameters.Remove("ValidUntil");
        parameters.Remove("Searched");

        var html = Compose(parameters);

        Assert.DoesNotContain("{ValidUntil}", html);
        Assert.DoesNotContain("yin yoga", html);
    }
}

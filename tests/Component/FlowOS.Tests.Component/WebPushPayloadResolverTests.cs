// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7454 / DEC-264 D22-P4 — the minimum a push carries: title, a line of what happened, a link, a tag. No person's name: the resolver reads
// only the shared template's output and the row's own parameters, never a recipient list.
public sealed class WebPushPayloadResolverTests
{
    private static NotificationRequest ARequest(Dictionary<string, string>? parameters = null) =>
        NotificationRequest.Create(
            null, NotificationChannel.WebPush, "attendance.class.closed", $"actor:{Guid.NewGuid()}", "corr-123",
            channelConfigured: true, duplicateRequest: false, parameters: parameters ?? []);

    private static WebPushPayloadResolver Resolver(string title = "Ранкова хатха", string body = "Заняття за 15 хв")
    {
        var templates = Substitute.For<IEmailTemplateResolver>();
        templates.Resolve(Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, string>?>()).Returns((title, body));
        return new WebPushPayloadResolver(templates);
    }

    [Fact]
    public void Title_And_Body_ComeFromTheSharedTemplate()
    {
        var payload = Resolver().Resolve(ARequest());

        Assert.Equal("Ранкова хатха", payload.Title);
        Assert.Equal("Заняття за 15 хв", payload.Body);
    }

    // D52-X30 (#11384): a handler that composed the sender and the start of the text passes them as PushTitle and PushBody, and the push says those, not the template.
    [Fact]
    public void ATitleAndALineGivenByTheHandler_WinOverTheTemplate()
    {
        var payload = Resolver().Resolve(ARequest(new()
        {
            [NotificationParameterKeys.PushTitle] = "Марія · Простір Дихання",
            [NotificationParameterKeys.PushBody] = "Завтра о 19:00 зал відкритий",
        }));

        Assert.Equal("Марія · Простір Дихання", payload.Title);
        Assert.Equal("Завтра о 19:00 зал відкритий", payload.Body);
    }

    [Theory]
    [InlineData(NotificationParameterKeys.PushTitle)]
    [InlineData(NotificationParameterKeys.PushBody)]
    public void OnlyOneOfThemGiven_TheTemplateSpeaks_SoNoPushHasATitleWithoutALine(string given)
    {
        var payload = Resolver().Resolve(ARequest(new() { [given] = "щось" }));

        Assert.Equal("Ранкова хатха", payload.Title);
        Assert.Equal("Заняття за 15 хв", payload.Body);
    }

    [Fact]
    public void Url_IsTheTargetRouteWhenGiven_ElseTheFeed()
    {
        Assert.Equal("/me/feed", Resolver().Resolve(ARequest()).Url);
        Assert.Equal("/calendar/42", Resolver().Resolve(ARequest(new() { [NotificationParameterKeys.TargetRoute] = "/calendar/42" })).Url);
    }

    [Fact]
    public void Tag_IsTheActionItemWhenGiven_ElseTheCorrelationKey()
    {
        Assert.Equal("corr-123", Resolver().Resolve(ARequest()).Tag);
        Assert.Equal("ai-7", Resolver().Resolve(ARequest(new() { [NotificationParameterKeys.ActionItemTag] = "ai-7" })).Tag);
    }

    // DEC-336 K-C3 / #10565 — «a second push for the same subject replaces the first»: two requests about one subject (one ActionItem,
    // different correlation keys) resolve to ONE tag, which the service worker hands the browser as the notification's tag; another
    // subject gets another tag, so the assertion fails for the subject and not because every tag is the same.
    [Fact]
    public void TwoRequestsOfOneSubject_ResolveToOneTag_AndAnotherSubjectToAnother()
    {
        string Tag(string actionItem, string correlation) => Resolver().Resolve(
            NotificationRequest.Create(
                null, NotificationChannel.WebPush, "attendance.class.closed", $"actor:{Guid.NewGuid()}", correlation,
                channelConfigured: true, duplicateRequest: false,
                parameters: new Dictionary<string, string> { [NotificationParameterKeys.ActionItemTag] = actionItem })).Tag;

        Assert.Equal(Tag("ai-7", "place-3"), Tag("ai-7", "place-2"));
        Assert.NotEqual(Tag("ai-7", "place-3"), Tag("ai-8", "place-3"));
    }

    [Fact]
    public void ThePayload_CarriesNothingButTheTemplateOutput_AndTheParams()
    {
        // A student's name is nowhere in the template output or the params, so it cannot appear in the push.
        var payload = Resolver(title: "Ранкова хатха", body: "Заняття завершено").Resolve(ARequest());

        var all = $"{payload.Title}|{payload.Body}|{payload.Url}|{payload.Tag}";
        Assert.DoesNotContain("Марія", all);
        Assert.DoesNotContain("@", all);
    }
}

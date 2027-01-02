// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7415 (boards SpacePropose / DeskSpacePropose) — the sheet «Запит на заняття» over /s, on the site and in the app (#14074). It hands over the teacher picked and the answers; a refusal is shown, not swallowed.
public sealed class StudioRequestSheetTests : FlowOSTestContext
{
    private static readonly Guid MariaActor = Guid.NewGuid();
    private static readonly Guid OlenaActor = Guid.NewGuid();
    private static readonly PlatformActorId Viewer = new(Guid.NewGuid());
    private static readonly SessionRequestRecipient Maria = new(Guid.NewGuid(), "Марія Бондар");

    private readonly ISpaceRequestSender _sender = Substitute.For<ISpaceRequestSender>();

    public StudioRequestSheetTests()
    {
        _sender.SendAsync(default!, default, default!, default).ReturnsForAnyArgs(true);
        Services.AddSingleton(_sender);
    }

    private static StudioPublicHome Home(params StudioPublicTeacher[] teachers) => new(
        "Простір Дихання", "demo", null, null, null, null, [], teachers, [], true, null, TenantId: Guid.NewGuid(), LogoRef: "logo.webp");

    private IRenderedComponent<StudioRequestSheet> RenderSheet(bool dateless = false, Func<Exception, bool>? failure = null, params SessionRequestRecipient[] whom) => Render<StudioRequestSheet>(p => p
        .Add(c => c.Home, Home()).Add(c => c.Slug, "demo").Add(c => c.Open, true).Add(c => c.ViewerId, Viewer).Add(c => c.MediaHost, "https://flowos.test")
        .Add(c => c.Recipients, whom.Length == 0 ? [Maria] : whom).Add(c => c.Dateless, dateless).Add(c => c.OnFailure, failure));

    private IReadOnlyList<SpaceRequestDraft> Sent => [.. _sender.ReceivedCalls().Select(c => (SpaceRequestDraft)c.GetArguments()[2]!)];

    [Fact]
    public void Send_HandsOverTheTeacherAndTheAnswers()
    {
        var cut = RenderSheet();

        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.Find("input[name='request-when']").Change("будні · вечір після 19:00");
        cut.FindAll("button[role='radio']")[1].Click();
        cut.Find(".srs-send").Click();

        Assert.Equal(new SpaceRequestDraft(Maria.Key, "Інь-йога", SessionRequestFormat.Online, When: "будні · вечір після 19:00"), Assert.Single(Sent));
        _sender.Received(1).SendAsync("demo", Viewer, Arg.Any<SpaceRequestDraft>(), Arg.Any<CancellationToken>());
        Assert.Contains("Марія Бондар", cut.Find(".srs-done").TextContent);
        Assert.Equal("https://flowos.test/media/logo.webp", cut.Find(".shs-mark-img").GetAttribute("src"));
    }

    // D52-X63l/n: with no date the sheet asks days and part of day, and the teacher gets the optional words.
    [Fact]
    public void Dateless_AsksDaysAndParts_AndSendsNothingWithoutThem()
    {
        var cut = RenderSheet(dateless: true);

        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.Find("textarea[name='request-note']").Input("болить коліно");
        Assert.False(cut.Find(".srs-send").HasAttribute("disabled"));
        cut.Find(".srs-send").Click();
        Assert.Empty(Sent);
        Assert.Contains("whc-err", cut.Markup);
        Assert.NotNull(cut.Find(".whc-days").GetAttribute("aria-describedby"));
        cut.FindAll(".whc-day")[0].Click();
        cut.FindAll(".whc-part")[2].Click();
        cut.Find(".srs-send").Click();

        Assert.Equal(new SpaceRequestDraft(Maria.Key, "Інь-йога", SessionRequestFormat.Hall, SeekDays.Monday, PartsOfDay.Evening, Words: "болить коліно"), Assert.Single(Sent));
        Assert.Empty(cut.FindAll("input[name='request-when']"));
    }

    [Fact]
    public void Send_WithNothingWritten_ShowsTheMissingWhatUnderTheField_AndSendsNothing()
    {
        var cut = RenderSheet();

        Assert.False(cut.Find(".srs-send").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".lf-msg"));

        cut.Find(".srs-send").Click();

        Assert.Empty(Sent);
        Assert.Single(cut.FindAll(".lf-msg"));

        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.Find(".srs-send").Click();

        Assert.Single(Sent);
    }

    public static TheoryData<string> Failures => ["refused", "gone", "network"];

    [Theory]
    [MemberData(nameof(Failures))]
    public void WhenTheRequestIsNotSent_TheSheetSaysWhy_AndKeepsWhatWasWritten(string failure)
    {
        if (failure == "gone")
            _sender.SendAsync(default!, default, default!, default).ReturnsForAnyArgs(false);
        else
            _sender.SendAsync(default!, default, default!, default).ThrowsAsyncForAnyArgs(
                failure == "refused" ? new InvalidOperationException(DomainErrorCodes.Relationships.TooManyOpenRequests) : new HttpRequestException("no network"));
        var cut = RenderSheet();

        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.Find(".srs-send").Click();

        Assert.NotEmpty(cut.Find("[role='alert']").TextContent);
        Assert.Empty(cut.FindAll(".srs-done"));
        Assert.Equal("Інь-йога", cut.Find("input[name='request-what']").GetAttribute("value"));
        Assert.False(cut.Find(".srs-send").HasAttribute("disabled"));
    }

    [Fact]
    public void AnEndedSession_IsTheHostsToAnswer()
    {
        _sender.SendAsync(default!, default, default!, default).ThrowsAsyncForAnyArgs(new HttpRequestException("signed out"));
        var told = new List<Exception>();
        var cut = RenderSheet(failure: e => { told.Add(e); return true; });

        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.Find(".srs-send").Click();

        Assert.Single(told);
        Assert.Empty(cut.FindAll("[role='alert']"));
    }

    [Fact]
    public async Task ASecondPress_WhileTheFirstIsOnItsWay_SendsNothing()
    {
        var answer = new TaskCompletionSource<bool>();
        _sender.SendAsync(default!, default, default!, default).ReturnsForAnyArgs(answer.Task);
        var cut = RenderSheet();
        cut.Find("input[name='request-what']").Change("Інь-йога");

        var first = cut.Find(".srs-send").ClickAsync(new());
        Assert.True(cut.Find(".srs-send").HasAttribute("disabled"));
        await cut.Find(".srs-send").ClickAsync(new());
        answer.SetResult(true);
        await first;

        Assert.Single(Sent);
    }

    // The app keeps the page under the sheet: opened again it asks for a new request, and one not sent yet is still there.
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "Інь-йога")]
    public void OpenedAgain_ItIsANewRequest_OnlyAfterOneWasSent(bool sent, string? what)
    {
        var cut = RenderSheet();
        cut.Find("input[name='request-what']").Change("Інь-йога");
        if (sent)
            cut.Find(".srs-send").Click();

        cut.Render(p => p.Add(c => c.Open, false));
        Assert.Equal(sent, cut.FindAll(".srs-done").Count == 1);
        cut.Render(p => p.Add(c => c.Open, true));

        Assert.Empty(cut.FindAll(".srs-done"));
        Assert.Equal(what ?? "", cut.Find("input[name='request-what']").GetAttribute("value") ?? "");
    }

    [Fact]
    public void Recipients_AreTheTeachersWithAnAccount_EachOnce_AndTheKeyIsNotTheAccount()
    {
        var olena = new StudioPublicTeacher(Guid.NewGuid(), "Олена Коваль", OlenaActor, null, "olena");
        var home = Home(new(Guid.NewGuid(), "Марія Бондар", MariaActor, null, "maria"), new(Guid.NewGuid(), "Без акаунта", null, null, null), olena)
            with
        { RentingTeachers = [olena with { Id = Guid.NewGuid() }] };

        var recipients = SessionRequestComposer.Recipients(home);

        Assert.Equal(["Марія Бондар", "Олена Коваль"], recipients.Select(r => r.Name));
        Assert.Equal([MariaActor, OlenaActor], recipients.Select(r => SessionRequestComposer.ActorOf(home, r.Key)));
        Assert.Equal(recipients, SessionRequestComposer.Recipients(home));
        Assert.DoesNotContain(recipients, r => r.Key == MariaActor || r.Key == OlenaActor);
        // In another space the same teacher has another key, and neither that key nor the account itself finds anybody.
        var other = home with { TenantId = Guid.NewGuid() };
        Assert.Null(SessionRequestComposer.ActorOf(other, recipients[0].Key));
        Assert.Null(SessionRequestComposer.ActorOf(home, MariaActor));
    }

    [Fact]
    public void NoAddressableTeacher_SaysSoAndOffersNoSendKey()
    {
        var cut = Render<StudioRequestSheet>(p => p.Add(c => c.Home, Home()).Add(c => c.Slug, "demo").Add(c => c.Open, true).Add(c => c.ViewerId, Viewer).Add(c => c.Recipients, []));

        Assert.NotEmpty(cut.Find(".srs-none").TextContent);
        Assert.Empty(cut.FindAll(".srs-send"));
    }

    [Fact]
    public void Note_JoinsTheFilledAnswers_AndIsCutToTheAggregatesLimit()
    {
        Assert.Equal("Інь-йога · У залі", SessionRequestComposer.Note("  Інь-йога ", " ", "У залі"));
        Assert.Equal(SessionInterestRequest.MaxNoteLength, SessionRequestComposer.Note(new string('я', 900), null, "Онлайн").Length);
    }
}

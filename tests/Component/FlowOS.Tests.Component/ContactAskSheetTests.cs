// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// «Запит контактів» (boards ContactAsk, DeskContactAsk, ContactAskTeacher; DEC-422, D52-V3): who asks, what can be opened, and the two answers of the dock.
public sealed class ContactAskSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Student = new(Guid.NewGuid());
    private static readonly ContactRequestId Request = ContactRequestId.New();

    private IContactAskAnswerClient SetUp(ContactAskerKind asker, ContactRequestStatus status = ContactRequestStatus.Open, string? phone = "+380 67 ••• 12 45", bool email = true, string name = "Простір Дихання")
    {
        var answers = Substitute.For<IContactAskAnswerClient>();
        var sheet = new ContactRequestSheet(Request, asker == ContactAskerKind.Space ? ContactAskerRef.Space(Guid.NewGuid()) : ContactAskerRef.Teacher(Guid.NewGuid()), new PlatformActorId(Guid.NewGuid()), null, status, new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero));
        answers.GetViewAsync(Student, Request, Arg.Any<CancellationToken>()).Returns(Task.FromResult(new ContactAskView(sheet, name, phone, email)));
        Services.AddSingleton(answers);
        return answers;
    }

    private IRenderedComponent<ContactAskSheet> Open() => Render<ContactAskSheet>(p => p.Add(c => c.Actor, Student).Add(c => c.RequestId, Request));

    private DockKey Key(IRenderedComponent<ContactAskSheet> cut, string icon)
    {
        cut.WaitForAssertion(() => Assert.Contains(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.IconName == icon));
        return Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.IconName == icon);
    }

    [Fact]
    public void ASpaceAsks_TheTitleNamesItAndTheLineSaysSpace_ThePhoneIsMasked()
    {
        SetUp(ContactAskerKind.Space);

        var cut = Open();

        cut.WaitForAssertion(() => Assert.Contains("Простір Дихання", cut.Find("[data-testid=contact-ask-title]").TextContent));
        Assert.Contains("+380 67 ••• 12 45", cut.Find("[data-channel=phone]").TextContent);
        Assert.Contains(cut.Find(".cas-what").TextContent, new[] { "Що відкрити простору", "What to open to the space" });
    }

    [Fact]
    public void ATeacherAsks_TheLineSaysTeacher()
    {
        SetUp(ContactAskerKind.Teacher, name: "Марія Бондар");

        var cut = Open();

        cut.WaitForAssertion(() => Assert.Contains("Марія Бондар", cut.Find("[data-testid=contact-ask-title]").TextContent));
        Assert.Contains(cut.Find(".cas-what").TextContent, new[] { "Що відкрити викладачу", "What to open to the teacher" });
    }

    [Fact]
    public void Open_SendsThePhoneOn_AndTheEmailOff_AsTheBoardDraws()
    {
        var answers = SetUp(ContactAskerKind.Space);
        var cut = Open();

        cut.InvokeAsync(() => Key(cut, "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => answers.Received(1).OpenAsync(Student, Request, true, false, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void TheEmailSwitch_OpensTheEmailToo()
    {
        var answers = SetUp(ContactAskerKind.Space);
        var cut = Open();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-channel=email] button")));

        cut.Find("[data-channel=email] button").Click();
        cut.InvokeAsync(() => Key(cut, "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => answers.Received(1).OpenAsync(Student, Request, true, true, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void NotNow_Declines_AndNothingIsOpened()
    {
        var answers = SetUp(ContactAskerKind.Space);
        var cut = Open();

        cut.InvokeAsync(() => Key(cut, "close").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => answers.Received(1).DeclineAsync(Student, Request, Arg.Any<CancellationToken>()));
        answers.DidNotReceiveWithAnyArgs().OpenAsync(default, default, default, default, default);
    }

    [Fact]
    public void ARequestThatIsNoLongerOpen_SaysSo_AndOffersNoKeys()
    {
        SetUp(ContactAskerKind.Space, status: ContactRequestStatus.Declined);

        var cut = Open();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=contact-ask-gone]")));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.IconName is "check" or "close");
    }

    [Fact]
    public void AFailedAnswer_ShowsTheErrorAndDoesNotClose()
    {
        var answers = SetUp(ContactAskerKind.Space);
        answers.OpenAsync(Student, Request, Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("relationships.contact_ask_not_open")));
        var closed = false;
        var cut = Render<ContactAskSheet>(p => p.Add(c => c.Actor, Student).Add(c => c.RequestId, Request).Add(c => c.OnAnswered, () => closed = true));

        cut.InvokeAsync(() => Key(cut, "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=contact-ask-error]")));
        Assert.False(closed);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// «Викладачі не бачать ваших контактів» (board ContactOpenOnce; DEC-422 item 7, D52-V4, D52-X7b): the one-time offer — who would see the contact, the two switches, and the dock «Не зараз» / «Показати».
public sealed class ContactOfferSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Person = new(Guid.NewGuid());

    private IContactOfferClient SetUp(bool pending = true, string? phone = "+380 67 ••• 12 45", bool email = true, params string[] teachers)
    {
        var offer = Substitute.For<IContactOfferClient>();
        offer.GetViewAsync(Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult(new ContactOfferView(pending, teachers, phone, email)));
        Services.AddSingleton(offer);
        return offer;
    }

    private IRenderedComponent<ContactOfferSheet> Open() => Render<ContactOfferSheet>(p => p.Add(c => c.Actor, Person));

    private DockKey Key(IRenderedComponent<ContactOfferSheet> cut, string icon)
    {
        cut.WaitForAssertion(() => Assert.Contains(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.IconName == icon));
        return Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.IconName == icon);
    }

    [Fact]
    public void TheSheetSaysTeachersCannotSeeTheContact_NamesTheFirstTwoTeachers_AndCountsTheRest()
    {
        SetUp(teachers: ["Олег Ткач", "Марія Бондар", "Ірина Шевчук", "Андрій Коваль"]);

        var cut = Open();

        cut.WaitForAssertion(() => Assert.Contains(cut.Find("[data-testid=contact-offer-title]").TextContent, new[] { "Викладачі не бачать ваших контактів", "Teachers cannot see your contact" }));
        var sees = cut.Find("[data-testid=contact-offer-sees]").TextContent;
        Assert.Contains("Олег Ткач", sees);
        Assert.Contains("Марія Бондар", sees);
        Assert.DoesNotContain("Ірина Шевчук", sees);
        Assert.Contains("2", sees);
        Assert.Contains("+380 67 ••• 12 45", cut.Find("[data-channel=phone]").TextContent);
    }

    [Fact]
    public void WithNoTeachersWithAnOpenChannel_ThereIsNoSeesLine()
    {
        SetUp();

        var cut = Open();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=contact-offer-title]")));
        Assert.Empty(cut.FindAll("[data-testid=contact-offer-sees]"));
    }

    [Fact]
    public void Show_SendsThePhoneOn_AndTheEmailOff_AsTheBoardDraws()
    {
        var offer = SetUp();
        var cut = Open();

        cut.InvokeAsync(() => Key(cut, "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => offer.Received(1).ShowAsync(Person, true, false, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void TheEmailSwitch_ShowsTheEmailToo()
    {
        var offer = SetUp();
        var cut = Open();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-channel=email] button")));

        cut.Find("[data-channel=email] button").Click();
        cut.InvokeAsync(() => Key(cut, "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => offer.Received(1).ShowAsync(Person, true, true, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void WithNoChannelSwitchedOn_ShowIsDisabled_BecauseShowingNothingIsNotNow()
    {
        SetUp();
        var cut = Open();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-channel=phone] button")));

        cut.Find("[data-channel=phone] button").Click();

        cut.WaitForAssertion(() => Assert.False(Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.IconName == "check").Enabled));
    }

    [Fact]
    public void NotNow_Declines_AndShowsNothing()
    {
        var offer = SetUp();
        var cut = Open();

        cut.InvokeAsync(() => Key(cut, "close").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => offer.Received(1).DeclineAsync(Person, Arg.Any<CancellationToken>()));
        offer.DidNotReceiveWithAnyArgs().ShowAsync(default, default, default, default);
    }

    [Fact]
    public void AnOfferAlreadyAnswered_SaysSo_AndOffersNoKeys()
    {
        SetUp(pending: false);

        var cut = Open();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=contact-offer-gone]")));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.IconName is "check" or "close");
    }

    [Fact]
    public void AFailedAnswer_ShowsTheError_AndDoesNotClose()
    {
        var offer = SetUp();
        offer.ShowAsync(Person, Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("relationships.contact_offer_not_pending")));
        var closed = false;
        var cut = Render<ContactOfferSheet>(p => p.Add(c => c.Actor, Person).Add(c => c.OnAnswered, () => closed = true));

        cut.InvokeAsync(() => Key(cut, "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=contact-offer-error]")));
        Assert.False(closed);
    }
}

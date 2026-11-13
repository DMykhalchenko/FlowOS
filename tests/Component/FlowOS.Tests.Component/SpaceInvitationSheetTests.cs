using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Access;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-257 (#9859, board AccessInviteReceive) — «Запрошення до адміністрування»: who invites and what the person will be able to do, one key «Прийняти», and an invitation that is no longer there.
public sealed class SpaceInvitationSheetTests : FlowOSTestContext
{
    private readonly ISpaceAccessClient _client = Substitute.For<ISpaceAccessClient>();
    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _actor = PlatformActorId.New();

    public SpaceInvitationSheetTests()
    {
        Services.AddSingleton(_client);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = Bunit.JSRuntimeMode.Loose;
    }

    private IRenderedComponent<SpaceInvitationSheet> RenderSheet(Action? onAnswered = null) => Render<SpaceInvitationSheet>(p => p
        .Add(c => c.Actor, _actor)
        .Add(c => c.Space, _space)
        .Add(c => c.OnAnswered, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => onAnswered?.Invoke())));

    private DockKey? AcceptKey() => Services.GetRequiredService<ShellDockState>().Current?.Keys?.SingleOrDefault();

    [Fact]
    public void AWaitingInvitation_NamesTheSpaceAndTheInviter_ListsWhatThePersonWillBeAbleToDo_AndHasOneKey()
    {
        _client.GetInvitationAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(new SpaceInvitationView("Простір Дихання", "Олена Коваль"));

        var cut = RenderSheet();

        cut.WaitForAssertion(() => Assert.Equal("Простір Дихання", cut.Find(".sis-eyebrow").TextContent));
        Assert.Contains("Олена Коваль", cut.Find(".sis-who").TextContent);
        Assert.Equal(4, cut.FindAll(".sis-line").Count);
        Assert.NotEmpty(cut.FindAll("[data-testid=space-invitation-withdraw-note]"));
        Assert.NotNull(AcceptKey());
        Assert.DoesNotContain("SpaceInvitation.", cut.Markup);
    }

    [Fact]
    public async Task Accepting_CallsTheClientOnce_AndTellsThePage()
    {
        _client.GetInvitationAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(new SpaceInvitationView("Простір Дихання", "Олена Коваль"));
        _client.AcceptInvitationAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Ok());
        var answered = 0;
        var cut = RenderSheet(() => answered++);
        cut.WaitForAssertion(() => Assert.NotNull(AcceptKey()));

        await cut.InvokeAsync(() => AcceptKey()!.OnClick.InvokeAsync());

        await _client.Received(1).AcceptInvitationAsync(_space, _actor, Arg.Any<CancellationToken>());
        Assert.Equal(1, answered);
    }

    [Fact]
    public async Task ARefusedAcceptance_KeepsTheSheet_AndSaysSo()
    {
        _client.GetInvitationAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(new SpaceInvitationView("Простір Дихання", "Олена Коваль"));
        _client.AcceptInvitationAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Fail("space_member.person_has_own_space"));
        var answered = 0;
        var cut = RenderSheet(() => answered++);
        cut.WaitForAssertion(() => Assert.NotNull(AcceptKey()));

        await cut.InvokeAsync(() => AcceptKey()!.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=space-invitation-error]")));
        Assert.DoesNotContain("UnexpectedError", cut.Find("[data-testid=space-invitation-error]").TextContent);
        Assert.NotEqual(Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>()["Common.UnexpectedError"].Value, cut.Find("[data-testid=space-invitation-error]").TextContent.Trim());
        Assert.Equal(0, answered);
    }

    [Fact]
    public void AnInvitationThatIsNoLongerThere_SaysSo_AndOffersNoKey()
    {
        _client.GetInvitationAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns((SpaceInvitationView?)null);

        var cut = RenderSheet();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=space-invitation-gone]")));
        Assert.Null(AcceptKey());
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Web.Access;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #13414 (boards PrivacyDeleteOwner*, OwnershipReceive) — the sheet of a person who alone owns a space, and the sheet of the administrator it is offered to.
public sealed class SpaceOwnershipSheetsTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Joined = new(2099, 6, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly ISpaceAccessClient _client = Substitute.For<ISpaceAccessClient>();
    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _actor = PlatformActorId.New();
    private readonly SpaceAccessPerson _anna = new(PlatformActorId.New(), "Анна Мельник", null, SpaceRole.Administrator, SpaceMemberStatus.Active, Joined, false);

    public SpaceOwnershipSheetsTests()
    {
        Services.AddSingleton(_client);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = Bunit.JSRuntimeMode.Loose;
    }

    private DockKey? Key() => Services.GetRequiredService<ShellDockState>().Current?.Keys?.SingleOrDefault();

    private IRenderedComponent<SpaceOwnerDeleteSheet> Owner(IReadOnlyList<SpaceAccessPerson> administrators, SpaceAccessPerson? offeredTo = null, Action? onDelete = null) =>
        Render<SpaceOwnerDeleteSheet>(p => p
            .Add(c => c.Actor, _actor)
            .Add(c => c.Space, new OwnedSpaceView(_space, "Простір Дихання", administrators, offeredTo, offeredTo is null ? null : Joined))
            .Add(c => c.OnDelete, EventCallback.Factory.Create(this, () => onDelete?.Invoke())));

    [Fact]
    public async Task NobodyIsChosenForTheOwner_AndTheKeySendsTheOfferOnlyToTheChosenOne()
    {
        _client.OfferOwnershipAsync(_space, _actor, _anna.ActorId, Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Ok());
        var cut = Owner([_anna]);
        Assert.False(Key()!.Enabled);
        Assert.False(cut.Find("input[type=radio]").HasAttribute("checked"));

        await cut.InvokeAsync(() => cut.Find("input[type=radio]").Change(true));

        Assert.True(Key()!.Enabled);
        await cut.InvokeAsync(() => Key()!.OnClick.InvokeAsync());
        await _client.Received(1).OfferOwnershipAsync(_space, _actor, _anna.ActorId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WithNoAdministrator_TheDeletionIsStillOffered_AndNothingCanBeHandedOver()
    {
        var deletions = 0;
        var cut = Owner([], onDelete: () => deletions++);

        Assert.NotEmpty(cut.FindAll("[data-testid=space-owner-no-admin]"));
        Assert.Empty(cut.FindAll("input[type=radio]"));
        await cut.InvokeAsync(() => cut.Find("[data-testid=space-owner-delete] button").Click());
        Assert.Equal(1, deletions);
    }

    [Fact]
    public async Task AWaitingOffer_HasNoKey_AndCanBeWithdrawn()
    {
        _client.WithdrawOwnershipAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Ok());
        var cut = Owner([_anna], offeredTo: _anna);
        Assert.Null(Key());

        await cut.InvokeAsync(() => cut.Find("[data-testid=space-owner-withdraw] button").Click());

        await _client.Received(1).WithdrawOwnershipAsync(_space, _actor, Arg.Any<CancellationToken>());
    }

    private IRenderedComponent<SpaceOwnershipSheet> Receive(Action? onAnswered = null) => Render<SpaceOwnershipSheet>(p => p
        .Add(c => c.Actor, _actor)
        .Add(c => c.Space, _space)
        .Add(c => c.OnAnswered, EventCallback.Factory.Create(this, () => onAnswered?.Invoke())));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheAdministratorSeesTheCardLineOnlyWithAPaidTariff_AndAccepts(bool paid)
    {
        _client.GetOwnershipOfferAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(new SpaceOwnershipOfferView("Простір Дихання", "Олена Коваль", paid));
        _client.AcceptOwnershipAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Ok());
        var answered = 0;
        var cut = Receive(() => answered++);
        cut.WaitForAssertion(() => Assert.NotNull(Key()));

        Assert.Equal(paid, cut.FindAll("[data-testid=space-ownership-card]").Count == 1);
        await cut.InvokeAsync(() => Key()!.OnClick.InvokeAsync());

        Assert.Equal(1, answered);
        Assert.DoesNotContain("SpaceOwnership.", cut.Markup);
    }

    [Fact]
    public async Task AnOfferWithdrawnWhileTheSheetWasOpen_SaysItIsGone_AndOffersNoKey()
    {
        _client.GetOwnershipOfferAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(new SpaceOwnershipOfferView("Простір Дихання", "Олена Коваль", false));
        _client.DeclineOwnershipAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Fail("space_member.ownership_not_offered"));
        var cut = Receive();
        cut.WaitForAssertion(() => Assert.NotNull(Key()));

        await cut.InvokeAsync(() => cut.Find("[data-testid=space-ownership-decline] button").Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=space-ownership-gone]")));
        Assert.Null(Key());
    }
}

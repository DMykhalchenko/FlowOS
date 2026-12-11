// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7486 layer 9 (D52-X15; boards StudentMergePick, StudentMergeConfirm): the pick — «Схожі», «Усі учні», the note under them — then the confirmation
// with one key, «Обʼєднати», which merges in the domain's roles (the card with an account stays) and hands the survivor to the host.
public sealed class ClientMergeSheetTests : FlowOSTestContext
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
    private readonly ClientDto _started = Dto("Олена", "К.", linked: false);

    public ClientMergeSheetTests()
    {
        Services.AddScoped(_ => _crm);
        Services.AddSingleton<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>(new SignedInOwner());
    }

    private static ClientDto Dto(string first, string last, bool linked) =>
        new(Guid.NewGuid(), first, last, null, null, "Active", true, false, LinkedActorId: linked ? Guid.NewGuid() : null);

    private void Offer(MergeCandidates candidates) =>
        _crm.GetMergeCandidatesAsync(Arg.Any<TenantId>(), _started.Id, Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(candidates);

    private IRenderedComponent<ClientMergeSheet> RenderSheet(Action<Guid>? onMerged = null) =>
        Render<ClientMergeSheet>(p => p
            .Add(c => c.TenantId, Tenant)
            .Add(c => c.StartedFrom, _started)
            .Add(c => c.OnMerged, EventCallback.Factory.Create<Guid>(this, id => onMerged?.Invoke(id))));

    [Fact]
    public void ThePick_ListsSimilarThenAll_WithTheNote_AndNoKeyInTheDock()
    {
        var linked = Dto("Олена", "Коваль", linked: true);
        var other = Dto("Оксана", "Ткач", linked: false);
        Offer(new MergeCandidates([new MergeCandidate(linked, MergeSimilarity.SamePhone, CandidateSurvives: true)], [new MergeCandidate(other, null, false)]));

        var cut = RenderSheet();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=client-merge-candidate]").Count));
        Assert.Equal(["Similar", "All students"], cut.FindAll(".cms-label").Select(l => l.TextContent));
        Assert.Contains("same phone", cut.FindAll(".cms-sub")[0].TextContent);
        // An account is a solid face, no account a dashed one (the boards' convention).
        Assert.Equal([false, true], cut.FindAll(".cms-face").Select(f => f.ClassList.Contains("cms-face--none")));
        Assert.NotEmpty(cut.FindAll(".cms-note"));
        Assert.Empty(Services.GetRequiredService<ShellDockState>().AllKeys());
    }

    [Fact]
    public async Task PickingACard_ShowsWhoStays_AndOneKeyMergesInTheDomainsRoles()
    {
        var linked = Dto("Олена", "Коваль", linked: true);
        Offer(new MergeCandidates([new MergeCandidate(linked, MergeSimilarity.SamePhone, CandidateSurvives: true)], []));
        _crm.MergeClientsAsync(Arg.Any<TenantId>(), linked.Id, _started.Id, Arg.Any<CancellationToken>()).Returns(linked);
        Guid? survivor = null;

        var cut = RenderSheet(id => survivor = id);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=client-merge-candidate]")));
        cut.Find("[data-testid=client-merge-candidate]").Click();

        Assert.Equal(["Stays", "Joins"], cut.FindAll(".cms-label").Select(l => l.TextContent));
        Assert.Equal(["Олена Коваль", "Олена К."], cut.FindAll(".cms-name").Select(n => n.TextContent));
        Assert.NotEmpty(cut.FindAll(".cms-irreversible"));
        var keys = Services.GetRequiredService<ShellDockState>().AllKeys();
        var merge = Assert.Single(keys);
        Assert.Equal("merge", merge.IconName);

        await cut.InvokeAsync(() => merge.OnClick.InvokeAsync());

        await _crm.Received(1).MergeClientsAsync(new TenantId(Tenant), linked.Id, _started.Id, Arg.Any<CancellationToken>());
        Assert.Equal(linked.Id, survivor);
    }

    [Fact]
    public async Task ARefusedMerge_SaysNothingChanged_AndHandsNoSurvivor()
    {
        var other = Dto("Оксана", "Ткач", linked: false);
        Offer(new MergeCandidates([], [new MergeCandidate(other, null, false)]));
        _crm.MergeClientsAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns<Task<ClientDto>>(_ => throw new InvalidOperationException("crm.merge_blocked_into_active"));
        Guid? survivor = null;

        var cut = RenderSheet(id => survivor = id);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=client-merge-candidate]")));
        cut.Find("[data-testid=client-merge-candidate]").Click();
        await cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().AllKeys().Single().OnClick.InvokeAsync());

        await _crm.Received(1).MergeClientsAsync(new TenantId(Tenant), _started.Id, other.Id, Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Contains("Nothing changed", cut.Find("[role=alert]").TextContent));
        Assert.Null(survivor);
    }

    [Fact]
    public async Task AViewerWhoIsNotTheOwnerOrAnAdministrator_MergesNothing()
    {
        Services.AddScoped<IClientNoteAccess>(_ => new DenyingAccess());
        var other = Dto("Оксана", "Ткач", linked: false);
        Offer(new MergeCandidates([], [new MergeCandidate(other, null, false)]));

        var cut = RenderSheet();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=client-merge-candidate]")));
        cut.Find("[data-testid=client-merge-candidate]").Click();
        await cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().AllKeys().Single().OnClick.InvokeAsync());

        await _crm.DidNotReceive().MergeClientsAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        Assert.NotEmpty(cut.FindAll("[role=alert]"));
    }

    private sealed class DenyingAccess : IClientNoteAccess
    {
        public Task<bool> CanAccessAsync(TenantId space, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? viewer, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}

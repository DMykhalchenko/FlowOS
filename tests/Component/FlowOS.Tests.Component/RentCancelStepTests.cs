// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #13161 — the teacher's «Скасувати оренду» (boards RentCancel, RentCancelNoLink; D18-T1…T5).
public sealed class RentCancelStepTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private readonly FakeCancelClient _client = new();

    [Fact]
    public void LateCancel_SaysWhatStaysOwed()
    {
        var cut = RenderStep(Preview(free: false, due: 52500));

        Assert.Contains("Still to pay", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("525", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void FreeCancel_NamesTheDeadline_AndNoSum()
    {
        var cut = RenderStep(Preview(free: true));

        Assert.DoesNotContain("Still to pay", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("until", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithinTheQuota_MovesOnlineOnTheProfilesLink()
    {
        var cut = RenderStep(Preview(link: "https://meet.example.org/a"));

        await ConfirmAsync(cut);

        Assert.Equal((RentalCancellationClassChoice.MoveOnline, "https://meet.example.org/a"), _client.Cancelled);
        Assert.Empty(cut.FindAll("input"));
    }

    [Fact]
    public async Task WithNoSavedLink_TheKeyWaitsForOne()
    {
        var cut = RenderStep(Preview(link: null));
        Assert.False(ConfirmKey().Enabled);

        await cut.InvokeAsync(() => cut.Find("input").Change(" https://meet.example.org/b "));
        Assert.True(ConfirmKey().Enabled);
        await ConfirmAsync(cut);

        Assert.Equal((RentalCancellationClassChoice.MoveOnline, "https://meet.example.org/b"), _client.Cancelled);
    }

    [Fact]
    public async Task QuotaTaken_DefaultsToCancellingTheClasses_AndOnlineLeadsToTheTariff()
    {
        var cut = RenderStep(Preview(fits: false, link: "https://meet.example.org/a"));

        await cut.InvokeAsync(() => cut.FindAll("[role=radio]")[1].Click());
        Assert.EndsWith(PremisesWizardSession.TariffHref, Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);

        await ConfirmAsync(cut);
        Assert.Equal((RentalCancellationClassChoice.CancelClasses, null), _client.Cancelled);
    }

    [Fact]
    public async Task NoClassInTheWindow_HasNoChoice()
    {
        var cut = RenderStep(Preview(classes: []));

        Assert.Empty(cut.FindAll("[role=radiogroup]"));
        await ConfirmAsync(cut);
        Assert.NotNull(_client.Cancelled);
    }

    [Fact]
    public async Task ARefusal_IsSaidInWords_AndTheStepStays()
    {
        _client.Refusal = "schedule.meeting_link_invalid";
        var cut = RenderStep(Preview(link: "https://meet.example.org/a"));

        await ConfirmAsync(cut);

        Assert.Single(cut.FindAll("[role=alert]"));
    }

    private DockKey ConfirmKey() =>
        Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Kind == DockKeyKind.Danger);

    private Task ConfirmAsync(IRenderedComponent<RentCancelStep> cut) => cut.InvokeAsync(() => ConfirmKey().OnClick.InvokeAsync());

    private IRenderedComponent<RentCancelStep> RenderStep(TeacherRentalCancellation preview)
    {
        Services.AddScoped<ITeacherRentalCancelClient>(_ => _client);
        return Render<RentCancelStep>(p => p
            .Add(c => c.Preview, preview)
            .Add(c => c.Actor, Teacher)
            .Add(c => c.HallName, "Chamber hall")
            .Add(c => c.StudioName, "Breathing Space")
            .Add(c => c.NowUtc, Now)
            .Add(c => c.OnCancelled, () => { })
            .Add(c => c.OnBack, () => { }));
    }

    private static TeacherRentalCancellation Preview(
        bool free = false, long due = 0, bool fits = true, string? link = null, IReadOnlyList<TeacherRentalClass>? classes = null) =>
        new(
            Guid.NewGuid(), Now.AddHours(3), Now.AddHours(4.5), Now.AddHours(-21), free, due,
            classes ?? [new TeacherRentalClass(Guid.NewGuid(), "Vinyasa", Now.AddHours(3), 6)], fits, link);

    private sealed class FakeCancelClient : ITeacherRentalCancelClient
    {
        public (RentalCancellationClassChoice, string?)? Cancelled { get; private set; }

        public string? Refusal { get; set; }

        public Task<TeacherRentalCancellation?> GetForLeaseAsync(PlatformActorId actor, Guid leaseId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherRentalCancellation?>(null);

        public Task<TeacherRentalCancellation?> GetForRequestAsync(PlatformActorId actor, Guid requestId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherRentalCancellation?>(null);

        public Task<bool> CancelAsync(
            PlatformActorId actor, Guid requestId, RentalCancellationClassChoice choice, string? meetingLink, CancellationToken cancellationToken)
        {
            if (Refusal is not null)
                throw new InvalidOperationException(Refusal);

            Cancelled = (choice, meetingLink);
            return Task.FromResult(true);
        }
    }
}

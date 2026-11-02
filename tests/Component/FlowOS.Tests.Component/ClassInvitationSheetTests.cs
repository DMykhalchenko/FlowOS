using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// DEC-394 (#9279; board StudentInviteReceive) — the student's answer to a teacher's invitation.
public sealed class ClassInvitationSheetTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 10, 0, 0, TimeSpan.Zero);
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly Guid _booking = Guid.NewGuid();
    private FakeClient _client = default!;

    private static ClassInvitationView View(Guid booking) =>
        new(booking, Guid.NewGuid(), "Вечірня віньяса", Now.AddDays(2), "Світлий зал", "Марія Бондар", SeatsTaken: 6, Capacity: 12, ExpiresAtUtc: Now.AddDays(1));

    private IRenderedComponent<ClassInvitationSheet> RenderSheet(ClassInvitationView? view, Action? answered = null)
    {
        _client = new FakeClient(view);
        Services.AddScoped<IClassInvitationClient>(_ => _client);
        return Render<ClassInvitationSheet>(ps => ps
            .Add(p => p.Actor, _student)
            .Add(p => p.BookingId, _booking)
            .Add(p => p.OnAnswered, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => answered?.Invoke())));
    }

    private void Press(IRenderedComponent<ClassInvitationSheet> cut, string label)
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == label));
        cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == label).OnClick.InvokeAsync());
    }

    [Fact]
    public void TheSheetNamesWhoInvites_TheTimeThePlaceAndTheHeldSeat()
    {
        var cut = RenderSheet(View(_booking));

        cut.WaitForAssertion(() => Assert.Contains("Марія Бондар", cut.Markup));
        Assert.Contains("Світлий зал", cut.Markup);
        Assert.NotEmpty(cut.FindAll("[data-testid=class-invitation-hold]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=class-invitation-when]"));
    }

    [Fact]
    public void AcceptingAnswersAtOnce_AndTellsThePageSoItCanTakeTheRowOff()
    {
        var answered = false;
        var cut = RenderSheet(View(_booking), () => answered = true);

        Press(cut, "Accept");

        cut.WaitForAssertion(() => Assert.True(answered));
        Assert.Equal("accept", _client.Answer);
    }

    [Fact]
    public void DecliningAnswersAtOnce()
    {
        var answered = false;
        var cut = RenderSheet(View(_booking), () => answered = true);

        Press(cut, "Decline");

        cut.WaitForAssertion(() => Assert.True(answered));
        Assert.Equal("decline", _client.Answer);
    }

    [Fact]
    public void AnInvitationThatIsNoLongerOpenSaysSo_AndOffersNoAnswer()
    {
        var cut = RenderSheet(view: null);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=class-invitation-gone]")));
        Assert.Empty(Services.GetRequiredService<ShellDockState>().Current!.Keys!);
    }

    [Fact]
    public void AFailedAnswerShowsAnErrorAndDoesNotTellThePage()
    {
        var answered = false;
        var cut = RenderSheet(View(_booking), () => answered = true);
        _client.Fail = true;

        Press(cut, "Accept");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=class-invitation-error]")));
        Assert.False(answered);
    }

    private sealed class FakeClient(ClassInvitationView? view) : IClassInvitationClient
    {
        public string? Answer { get; private set; }

        public bool Fail { get; set; }

        public Task<ClassInvitationView?> GetAsync(PlatformActorId student, Guid bookingId, CancellationToken cancellationToken) => Task.FromResult(view);

        public Task AcceptAsync(PlatformActorId student, Guid bookingId, CancellationToken cancellationToken) => Record("accept");

        public Task DeclineAsync(PlatformActorId student, Guid bookingId, CancellationToken cancellationToken) => Record("decline");

        private Task Record(string answer)
        {
            if (Fail)
                throw new InvalidOperationException("booking.class_is_full");

            Answer = answer;
            return Task.CompletedTask;
        }
    }
}

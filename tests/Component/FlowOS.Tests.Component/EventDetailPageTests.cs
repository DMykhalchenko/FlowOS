using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// T1a — the event-detail page renders the slot view + capacity + a state-based primary.
public sealed class EventDetailPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private void UseClient(EventDetailViewModel? model)
    {
        Services.AddScoped<IEventDetailClient>(_ => new FakeEventDetailClient(model));
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
    }

    [Fact]
    public void Free_RendersHeroCapacityAndBookPrimary()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen"));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        Assert.Contains("Ранкова Hatha", cut.Markup);
        Assert.Contains("My Studio", cut.Markup);
        Assert.Contains("Олена", cut.Markup);
        Assert.Contains("Записатися", cut.Markup);
        Assert.Contains("ev-cap-fill--50", cut.Markup);   // 4/8 = 50%
    }

    [Fact]
    public void Full_RendersWaitlistPrimary()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня Yin", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Марія", null, 6, 6, "BookingOpen"));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        Assert.Contains("Долучитись до черги", cut.Markup);
        Assert.DoesNotContain("Записатися", cut.Markup);
        Assert.Contains("ev-cap-fill--100", cut.Markup);
    }

    [Fact]
    public void Book_OpensPayTimingSheet()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen"));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));
        cut.Find(".ev-dk-prim").Click();

        Assert.Contains("ev-sheet", cut.Markup);
        Assert.Contains("Візит з абонемента", cut.Markup);
        Assert.Contains("Оплатити зараз", cut.Markup);
        Assert.Contains("Оплатити після", cut.Markup);
    }

    [Fact]
    public void Missing_RendersNotFound()
    {
        UseClient(null);

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, Guid.NewGuid()));

        Assert.Contains("не знайдено", cut.Markup);
    }

    private sealed class NullFollowClient : FlowOS.Web.Student.IFollowClient
    {
        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingStudioAsync(PlatformActorId student, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeEventDetailClient : IEventDetailClient
    {
        private readonly EventDetailViewModel? _model;
        public FakeEventDetailClient(EventDetailViewModel? model) => _model = model;
        public Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken ct) => Task.FromResult(_model);
        public Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, string email, BookingPayTiming timing, CancellationToken ct)
            => Task.FromResult(RegisterOutcome.Booked);
        public Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, string email, CancellationToken ct)
            => Task.FromResult(RegisterOutcome.Waitlisted);
        public Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult<Guid?>(null);
        public Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken ct)
            => Task.FromResult(CancelOutcome.Cancelled);
    }
}

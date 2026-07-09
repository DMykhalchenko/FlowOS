using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// T1a / #2004 — the event-detail renders the slot view + capacity + person-focus hero; the state-based
// primary lives on the contextual nav-dock (ShellDockState), not an in-page button row.
public sealed class EventDetailPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly FakeAttendanceAdminClient _attendanceClient = new();

    private void UseClient(EventDetailViewModel? model, Guid? myBooking = null)
    {
        Services.AddScoped<IEventDetailClient>(_ => new FakeEventDetailClient(model, myBooking));
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
    }

    private static ClaimsPrincipal HostUser(Guid actorId, Guid tenantId) => new(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, actorId.ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString()),
        ], "test"));

    [Fact]
    public void Free_RendersPersonFocusHeroCapacity_AndBookKeyOnDock()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        // Focus = the person: hero leads with the teacher, class is the sub-line (#1987).
        Assert.Equal("Олена", cut.Find(".ev-hero-title").TextContent.Trim());
        Assert.Contains("Ранкова Hatha", cut.Markup);
        Assert.Contains("My Studio", cut.Markup);
        Assert.Contains("ev-cap-fill--50", cut.Markup);   // 4/8 = 50%
        // «Записатися» is a contextual-dock key, not page markup.
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Записатися");
    }

    [Fact]
    public void Full_PutsWaitlistKeyOnDock_NotBook()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня Yin", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Марія", null, 6, 6, "BookingOpen", null, null));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Долучитись");
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Записатися");
        Assert.Contains("ev-cap-fill--100", cut.Markup);
    }

    [Fact]
    public async Task BookDockKey_OpensPayTimingSheet()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        var book = dock.Current!.Keys!.First(k => k.Label == "Записатися");
        await cut.InvokeAsync(() => book.OnClick());

        Assert.Contains("ev-sheet", cut.Markup);
        Assert.Contains("Візит з абонемента", cut.Markup);
        Assert.Contains("Оплатити зараз", cut.Markup);
        Assert.Contains("Оплатити після", cut.Markup);
    }

    // #2245 — a paid slot shows the UAH price row; a 0-price slot shows «Безкоштовно»; a null price
    // renders no price row at all.
    [Fact]
    public void Price_Paid_RendersUahAmount()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        Assert.Contains("ev-row--price", cut.Markup);
        Assert.Contains("250.00 UAH", cut.Markup);
        Assert.DoesNotContain("Безкоштовно", cut.Markup);
    }

    [Fact]
    public void Price_Zero_RendersFree()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Пробний клас", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 10, 0, "BookingOpen", null, 0));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        Assert.Contains("ev-row--price", cut.Markup);
        Assert.Contains("Безкоштовно", cut.Markup);
    }

    [Fact]
    public void Price_Null_RendersNoPriceRow()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        Assert.DoesNotContain("ev-row--price", cut.Markup);
    }

    // #2247 — a described slot renders the blurb paragraph; a slot with no description renders no ev-desc.
    [Fact]
    public void Description_Present_RendersBlurb()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null, "A gentle morning practice."));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        Assert.Contains("ev-desc", cut.Markup);
        Assert.Contains("A gentle morning practice.", cut.Markup);
    }

    [Fact]
    public void Description_Null_RendersNoBlurb()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        Assert.DoesNotContain("ev-desc", cut.Markup);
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
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeEventDetailClient : IEventDetailClient
    {
        private readonly EventDetailViewModel? _model;
        private readonly Guid? _myBooking;
        public FakeEventDetailClient(EventDetailViewModel? model, Guid? myBooking = null) { _model = model; _myBooking = myBooking; }
        public Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken ct) => Task.FromResult(_model);
        public Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, string email, BookingPayTiming timing, CancellationToken ct)
            => Task.FromResult(RegisterOutcome.Booked);
        public Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, string email, CancellationToken ct)
            => Task.FromResult(RegisterOutcome.Waitlisted);
        public Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult(_myBooking);
        public Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken ct)
            => Task.FromResult(CancelOutcome.Cancelled);
    }

    // #2276
    private sealed class FakeAttendanceAdminClient : FlowOS.Web.Attendance.IAttendanceAdminClient
    {
        public FlowOS.Web.Attendance.OpenOccurrenceResultKind NextResult { get; set; } = FlowOS.Web.Attendance.OpenOccurrenceResultKind.Opened;
        public int OpenCalls { get; private set; }

        public Task<FlowOS.Web.Attendance.AttendanceAdminResult> GetByBookingAsync(Guid tenantId, Guid bookingId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.AttendanceAdminResult> MarkAsync(Guid tenantId, Guid bookingId, FlowOS.Modules.Attendance.Application.Commands.AttendanceMark mark, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Attendance.OpenOccurrenceResult> OpenOccurrenceForSlotAsync(Guid tenantId, Guid slotId, Guid hostActorId, CancellationToken ct)
        {
            OpenCalls++;
            return Task.FromResult(NextResult switch
            {
                FlowOS.Web.Attendance.OpenOccurrenceResultKind.AlreadyOpen => FlowOS.Web.Attendance.OpenOccurrenceResult.AlreadyOpen(),
                FlowOS.Web.Attendance.OpenOccurrenceResultKind.SlotNotFound => FlowOS.Web.Attendance.OpenOccurrenceResult.SlotNotFound(),
                _ => FlowOS.Web.Attendance.OpenOccurrenceResult.Opened(Guid.NewGuid()),
            });
        }

        // #2277
        public FlowOS.Web.Attendance.SealOccurrenceResultKind NextSealResult { get; set; } = FlowOS.Web.Attendance.SealOccurrenceResultKind.Sealed;
        public int SealCalls { get; private set; }

        public Task<FlowOS.Web.Attendance.SealOccurrenceResult> SealOccurrenceForSlotAsync(Guid tenantId, Guid slotId, CancellationToken ct)
        {
            SealCalls++;
            return Task.FromResult(NextSealResult switch
            {
                FlowOS.Web.Attendance.SealOccurrenceResultKind.AlreadySealed => FlowOS.Web.Attendance.SealOccurrenceResult.AlreadySealed(),
                FlowOS.Web.Attendance.SealOccurrenceResultKind.NotOpen => FlowOS.Web.Attendance.SealOccurrenceResult.NotOpen(),
                FlowOS.Web.Attendance.SealOccurrenceResultKind.HasPendingParts => FlowOS.Web.Attendance.SealOccurrenceResult.HasPendingParts(),
                _ => FlowOS.Web.Attendance.SealOccurrenceResult.Sealed(),
            });
        }
    }

    // #2276 — the host-initiated ActOccurrence Open trigger, a minimal dock-key stopgap (full check-in
    // UX is #2278).
    [Fact]
    public void Host_OwnTenantClass_SeesStartClassKey()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetailPage>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Почати заняття"));
    }

    [Fact]
    public void NonHost_DoesNotSeeStartClassKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Почати заняття");
    }

    [Fact]
    public void HostOfOtherTenant_DoesNotSeeStartClassKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetailPage>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), Guid.NewGuid()))))
            .Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Почати заняття");
    }

    [Fact]
    public async Task StartClass_Opened_ShowsNotice()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextResult = FlowOS.Web.Attendance.OpenOccurrenceResultKind.Opened;

        var cut = Render<EventDetailPage>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Почати заняття"));
        var key = dock.Current!.Keys!.First(k => k.Label == "Почати заняття");
        await cut.InvokeAsync(() => key.OnClick());

        Assert.Equal(1, _attendanceClient.OpenCalls);
        Assert.Contains("розпочато", cut.Markup);
    }

    // #2277 — the host-initiated Seal trigger, alongside #2276's Open trigger.
    [Fact]
    public void Host_OwnTenantClass_SeesSealClassKey()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetailPage>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Завершити заняття"));
    }

    [Fact]
    public async Task SealClass_Sealed_ShowsNotice()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextSealResult = FlowOS.Web.Attendance.SealOccurrenceResultKind.Sealed;

        var cut = Render<EventDetailPage>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Завершити заняття"));
        var key = dock.Current!.Keys!.First(k => k.Label == "Завершити заняття");
        await cut.InvokeAsync(() => key.OnClick());

        Assert.Equal(1, _attendanceClient.SealCalls);
        Assert.Contains("завершено", cut.Markup);
    }

    [Fact]
    public async Task SealClass_NotOpen_ShowsFriendlyNotice_NotError()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextSealResult = FlowOS.Web.Attendance.SealOccurrenceResultKind.NotOpen;

        var cut = Render<EventDetailPage>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Завершити заняття"));
        var key = dock.Current!.Keys!.First(k => k.Label == "Завершити заняття");
        await cut.InvokeAsync(() => key.OnClick());

        Assert.Contains("ще не розпочато", cut.Markup);
    }

    [Fact]
    public async Task StartClass_AlreadyOpen_ShowsFriendlyNotice_NotError()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextResult = FlowOS.Web.Attendance.OpenOccurrenceResultKind.AlreadyOpen;

        var cut = Render<EventDetailPage>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Почати заняття"));
        var key = dock.Current!.Keys!.First(k => k.Label == "Почати заняття");
        await cut.InvokeAsync(() => key.OnClick());

        Assert.Contains("вже розпочато", cut.Markup);
    }

    // #2004 review — every event-dock state keeps a «Закрити» so the morphed dock is never a dead end.
    [Fact]
    public void Booked_DockHasCancelAndClose_NoDeadEnd()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null),
            myBooking: Guid.NewGuid());

        // Booked state needs an authenticated actor for the booking lookup to resolve.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<EventDetailPage>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(user)))
            .Add(p => p.SlotId, id));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Скасувати");
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Закрити");   // always a way back to the feed
    }

    [Fact]
    public void NotFound_DockIsCloseOnly_NoBookingKey()
    {
        UseClient(null);

        var cut = Render<EventDetailPage>(ps => ps.Add(p => p.SlotId, Guid.NewGuid()));

        Assert.Contains("не знайдено", cut.Markup);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Закрити");
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label is "Записатися" or "Скасувати" or "Долучитись");
    }
}

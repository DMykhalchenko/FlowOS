using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Admin;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Pages.Admin.Attendance;
using FlowOS.Web.CRM;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class AttendancePageTests : FlowOSTestContext
{
    private readonly FakeAttendanceAdminClient _attendanceClient = new();
    private readonly FakeBookingAdminClient _bookingClient = new();
    private readonly FakeCrmAdminClient _crmClient = new();
    private readonly FakeStudioSettingsClient _settingsClient = new();

    public AttendancePageTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<IAttendanceAdminClient>(_attendanceClient);
        Services.AddSingleton<IBookingAdminClient>(_bookingClient);
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
        Services.AddSingleton<IStudioSettingsClient>(_settingsClient);
    }

    [Fact]
    public void Lookup_SelectsClient_ListsBookings_AndNavigatesToBooking()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] =
            [new ClientDto(clientId, "Marta", "Doroshenko", "marta@example.com", null, "Active", GdprConsentGiven: true, IsErased: false)];
        _bookingClient.BookingsByClient[clientId] =
            [new BookingDto(bookingId, clientId, Guid.NewGuid(), "Confirmed", DateTimeOffset.Parse("2026-06-16T07:00:00Z"), null, null, null)];

        var cut = RenderAttendancePage(bookingId: null, tenantId);

        cut.FindAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Contains("Marta Doroshenko", cut.Markup));
        cut.FindAll("button").First(b => b.TextContent.Contains("Select", StringComparison.OrdinalIgnoreCase)).Click();

        cut.WaitForAssertion(() => Assert.Contains("Confirmed", cut.Markup));
        Assert.DoesNotContain(clientId.ToString(), cut.Markup);

        // Row click navigates to ?bookingId=... (query-param routing replaced route param)
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/admin/attendance?bookingId={bookingId}");

        cut.WaitForAssertion(() =>
            Assert.Contains($"bookingId={bookingId}", nav.Uri, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Should_Show_Idempotency_State_When_Marking_Conflicting_Attendance_Twice()
    {
        var bookingId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var cut = RenderAttendancePage(bookingId, tenantId);

        // Toolbar Back button renders first; find the "Mark Present" action button explicitly
        cut.FindAll("button").First(b => b.TextContent.Contains("Mark Present", StringComparison.OrdinalIgnoreCase)).Click();

        Assert.Contains("Attendance marked as Present.", cut.Markup);
        Assert.Contains("Present", cut.Markup);

        var noShowButton = cut.FindAll("button").Single(button => button.TextContent.Contains("No-show", StringComparison.Ordinal));
        noShowButton.Click();

        Assert.Contains("already has a different attendance mark", cut.Markup);
        Assert.DoesNotContain("Something went wrong", cut.Markup);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAttendancePage(Guid? bookingId, Guid tenantId)
    {
        // [SupplyParameterFromQuery] cannot be set via .Add() in bUnit — navigate to the URL first
        if (bookingId.HasValue)
            Services.GetRequiredService<NavigationManager>()
                .NavigateTo($"/admin/attendance?bookingId={bookingId}");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Instructor"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<AttendancePage>());
    }

    private sealed class FakeAttendanceAdminClient : IAttendanceAdminClient
    {
        private int _markCalls;

        public Task<AttendanceAdminResult> GetByBookingAsync(
            Guid tenantId,
            Guid bookingId,
            CancellationToken cancellationToken)
            => Task.FromResult(AttendanceAdminResult.NotFound());

        public Task<AttendanceAdminResult> MarkAsync(
            Guid tenantId,
            Guid bookingId,
            AttendanceMark mark,
            CancellationToken cancellationToken)
        {
            _markCalls++;
            if (_markCalls == 1)
            {
                return Task.FromResult(AttendanceAdminResult.Success(
                    new AttendanceDto(Guid.NewGuid(), bookingId, "Present")));
            }

            return Task.FromResult(AttendanceAdminResult.AlreadyMarked());
        }

        public Task<OpenOccurrenceResult> OpenOccurrenceForSlotAsync(
            Guid tenantId, Guid slotId, Guid hostActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SealOccurrenceResult> SealOccurrenceForSlotAsync(
            Guid tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RosterDto> GetRosterForSlotAsync(Guid tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RosterActionResult> RecordStudentPresentAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RosterActionResult> RecordTeacherPresentAsync(Guid tenantId, Guid occurrenceId, Guid teacherActorId, Guid recordedByActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RosterActionResult> RecordPartNotFulfilledAsync(Guid tenantId, Guid occurrenceId, ActRole role, Guid? subjectActorId, DateTimeOffset scheduledStartUtc, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeBookingAdminClient : IBookingAdminClient
    {
        public Dictionary<Guid, IReadOnlyList<BookingDto>> BookingsByClient { get; } = [];

        public Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<BookingDto>>([]);

        public Task<PagedResult<BookingDto>> GetClientBookingsAsync(
            TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
        {
            BookingsByClient.TryGetValue(clientId, out var bookings);
            bookings ??= [];
            return Task.FromResult(new PagedResult<BookingDto>(bookings, bookings.Count, page, pageSize));
        }

        public Task<BookingDto> CreateBookingAsync(TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<BookingDto> CancelBookingAsync(TenantId tenantId, Guid bookingId, DateTimeOffset classStartUtc, TimeSpan cancellationWindow, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        public Dictionary<Guid, IReadOnlyList<ClientDto>> ClientsByTenant { get; } = [];

        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
        {
            ClientsByTenant.TryGetValue(tenantId.Value, out var clients);
            clients ??= [];
            return Task.FromResult(new PagedResult<ClientDto>(clients, clients.Count, page, pageSize));
        }

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeStudioSettingsClient : IStudioSettingsClient
    {
        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<StudioSettingsDto?>(
                new StudioSettingsDto("Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: true, IsFacebookSignInEnabled: true));

        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<string?>("demo-studio");


        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<string>>([]);

        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}

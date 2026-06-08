using System.Security.Claims;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Attendance;
using FlowOS.Web.Components.Pages.Admin.Attendance;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class AttendancePageTests : FlowOSTestContext
{
    private readonly FakeAttendanceAdminClient _attendanceClient = new();

    public AttendancePageTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<IAttendanceAdminClient>(_attendanceClient);
    }

    [Fact]
    public void Should_Show_Idempotency_State_When_Marking_Conflicting_Attendance_Twice()
    {
        var bookingId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var cut = RenderAttendancePage(bookingId, tenantId);

        cut.Find("button").Click();

        Assert.Contains("Attendance marked as Present.", cut.Markup);
        Assert.Contains("Present", cut.Markup);

        var noShowButton = cut.FindAll("button").Single(button => button.TextContent.Contains("No-show", StringComparison.Ordinal));
        noShowButton.Click();

        Assert.Contains("already has a different attendance mark", cut.Markup);
        Assert.DoesNotContain("Something went wrong", cut.Markup);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAttendancePage(Guid bookingId, Guid tenantId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Instructor"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Instructor),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<AttendancePage>(page => page
                .Add(p => p.BookingId, bookingId)));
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
    }
}

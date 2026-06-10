using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Admin.Schedule;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class CreateSlotPageTests : FlowOSTestContext
{
    private readonly FakeScheduleAdminClient _scheduleClient = new();

    public CreateSlotPageTests()
    {
        Services.AddSingleton<IScheduleAdminClient>(_scheduleClient);
    }

    [Fact]
    public void Should_Show_Validation_Errors_When_Title_Is_Empty_On_Submit()
    {
        var cut = RenderPage();

        cut.Find("button[type=submit]").Click();

        Assert.Contains("Title is required", cut.Markup);
    }

    [Fact]
    public void Should_Preserve_Title_Value_When_Api_Returns_Error()
    {
        _scheduleClient.ThrowOnCreate = true;
        var cut = RenderPage();

        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("button[type=submit]").Click();

        var titleInput = cut.Find("input[name=slot-title]");
        Assert.Equal("Morning Flow", titleInput.GetAttribute("value"));
        Assert.Contains("unexpected error", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Should_Clear_Form_After_Successful_Create()
    {
        var cut = RenderPage();

        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("button[type=submit]").Click();

        Assert.Contains("created", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(string.Empty, cut.Find("input[name=slot-title]").GetAttribute("value") ?? string.Empty);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var tenantId = Guid.NewGuid();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Admin"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Instructor),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateSlotPage>());
    }

    private sealed class FakeScheduleAdminClient : IScheduleAdminClient
    {
        public bool ThrowOnCreate { get; set; }

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(
            TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ScheduleSlotDto>([], 0, page, pageSize));

        public Task<ScheduleSlotDto> CreateSlotAsync(
            TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc,
            int capacity, CancellationToken cancellationToken)
        {
            if (ThrowOnCreate)
                throw new InvalidOperationException("Unexpected error occurred.");

            return Task.FromResult(new ScheduleSlotDto(
                Guid.NewGuid(), title, startUtc, endUtc, capacity, "Draft"));
        }

        public Task<ScheduleSlotDto> OpenSlotAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ScheduleSlotDto> CancelSlotAsync(
            TenantId tenantId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<ClassAvailabilityDto?>(null);
    }
}

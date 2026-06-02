using FlowOS.Modules.Booking.Infrastructure;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Admin;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPlatformInfrastructure(builder.Configuration);
builder.Services.AddIntegrationsInfrastructure(builder.Configuration);
builder.Services.AddSchedulingInfrastructure(builder.Configuration);
builder.Services.AddBookingInfrastructure(builder.Configuration);
builder.Services.AddTenantIntegrationAdminAuthorization();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<PlatformDbContext>("platform-db", tags: ["ready", "deep"])
    .AddDbContextCheck<IntegrationsDbContext>("integrations-db", tags: ["ready", "deep"])
    .AddDbContextCheck<SchedulingDbContext>("scheduling-db", tags: ["ready", "deep"])
    .AddDbContextCheck<BookingDbContext>("booking-db", tags: ["ready", "deep"]);

var app = builder.Build();

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Container"))
{
    await using var scope = app.Services.CreateAsyncScope();

    await scope.ServiceProvider.GetRequiredService<PlatformDbContext>()
        .Database.MigrateAsync();

    await scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>()
        .Database.MigrateAsync();

    await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>()
        .Database.MigrateAsync();

    await scope.ServiceProvider.GetRequiredService<BookingDbContext>()
        .Database.MigrateAsync();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "FlowOS.Web");
app.MapTenantIntegrationAdminEndpoints();
app.MapScheduleEndpoints();
app.MapBookingEndpoints();

app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready", new()
{
    Predicate = check => check.Tags.Contains("ready")
});
app.MapHealthChecks("/health/deep", new()
{
    Predicate = check => check.Tags.Contains("deep")
});

app.Run();

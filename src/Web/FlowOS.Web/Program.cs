using FlowOS.Modules.Integrations.Infrastructure;
using FlowOS.Modules.Platform.Infrastructure;
using FlowOS.Web.Admin;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPlatformInfrastructure(builder.Configuration);
builder.Services.AddIntegrationsInfrastructure(builder.Configuration);
builder.Services.AddTenantIntegrationAdminAuthorization();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "FlowOS.Web");
app.MapTenantIntegrationAdminEndpoints();

app.Run();

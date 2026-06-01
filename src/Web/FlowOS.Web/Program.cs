using FlowOS.Modules.Platform.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPlatformInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "FlowOS.Web");

app.Run();

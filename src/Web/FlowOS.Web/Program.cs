var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapGet("/", () => "FlowOS.Web host placeholder for modular composition.");

app.Run();

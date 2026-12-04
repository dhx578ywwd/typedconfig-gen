using TypedConfig;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var settings = app.Configuration.GetAppConfig();

app.MapGet("/health", () => Results.Ok(new
{
    service = settings.Service.Name,
    maxConnections = settings.Service.MaxConnections,
    telemetry = settings.Telemetry.Enabled,
    exporters = settings.Telemetry.Exporters,
}));

app.Run();

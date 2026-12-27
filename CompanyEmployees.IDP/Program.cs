using CompanyEmployees.IDP;
using CompanyEmployees.IDP.InitialSeed;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

Log.Information("Starting up");

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((ctx, lc) => lc
        .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level}] {SourceContext}{NewLine}{Message:lj}{NewLine}{Exception}{NewLine}")
        .Enrich.FromLogContext()
        // Debug output stays on the console; the file only gets Information and above.
        .WriteTo.Async(sink => sink.File("logs/log-.txt", rollingInterval: RollingInterval.Day,
            restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Information))
        .ReadFrom.Configuration(ctx.Configuration));

    var app = builder
        .ConfigureServices(builder.Configuration)
        .ConfigurePipeline();

    await app.MigrateDatabaseAsync();
    await app.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Unhandled exception");
}
finally
{
    Log.Information("Shut down complete");
    Log.CloseAndFlush();
}

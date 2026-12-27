using CompanyEmployees.Extensions;
using CompanyEmployees.Presentation.Endpoints;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;

var builder = WebApplication.CreateSlimBuilder(args);
// The slim builder leaves HTTPS and IIS support out.
builder.WebHost.UseKestrelHttpsConfiguration().UseIISIntegration();

builder.Services.AddSerilog((services, logger) => logger
	.ReadFrom.Configuration(builder.Configuration)
	.ReadFrom.Services(services)
	.Enrich.FromLogContext()
	.WriteTo.Console()
	// Async so that requests never wait for the disk.
	.WriteTo.Async(sink => sink.File("logs/log-.txt", rollingInterval: RollingInterval.Day)));

builder.Services.ConfigureCors();
builder.Services.ConfigureRepositoryManager();
builder.Services.ConfigureServiceManager();
builder.Services.ConfigureSqlContext(builder.Configuration);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.ConfigureHttpJsonOptions(options =>
	options.SerializerOptions.TypeInfoResolverChain.Insert(0, ApiJsonContext.Default));

builder.Services.AddAuthentication("Bearer")
	.AddJwtBearer("Bearer", options =>
	{
		options.Authority = "https://localhost:5005";
		options.Audience = "companyemployeeapi";
	});
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseSerilogRequestLogging();
app.UseExceptionHandler(_ => { });

if (app.Environment.IsProduction())
	app.UseHsts();

app.UseHttpsRedirection();
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
	ForwardedHeaders = ForwardedHeaders.All
});

app.UseCors("CorsPolicy");

app.UseAuthentication();
app.UseAuthorization();

app.MapCompanyEndpoints();
app.MapEmployeeEndpoints();

app.Run();

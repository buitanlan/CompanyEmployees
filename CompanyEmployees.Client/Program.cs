using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CompanyEmployees.Client.Handlers;
using IdentityModel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    // Async so that requests never wait for the disk.
    .WriteTo.Async(sink => sink.File("logs/log-.txt", rollingInterval: RollingInterval.Day)));

builder.Services.AddAuthorization(authOpt =>
{
    authOpt.AddPolicy("CanCreateAndModifyData", policy =>
    {
        policy.RequireClaim(ClaimTypes.Role, "Administrator");
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("country", "USA");
    });
});

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient("APIClient", client => 
{ 
    client.BaseAddress = new Uri("https://localhost:5001/"); 
    client.DefaultRequestHeaders.Clear(); 
    client.DefaultRequestHeaders.Add(HeaderNames.Accept, "application/json"); 
}).AddHttpMessageHandler<BearerTokenHandler>();

builder.Services.AddHttpClient("IDPClient", client => 
{ 
    client.BaseAddress = new Uri("https://localhost:5005/"); 
    client.DefaultRequestHeaders.Clear(); 
    client.DefaultRequestHeaders.Add(HeaderNames.Accept, "application/json"); 
}); 

builder.Services.AddHttpClient("UserInfoClient")
    .AddHttpMessageHandler<BearerTokenHandler>();

JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
builder.Services.AddAuthentication(opt => 
{ 
    opt.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme; 
    opt.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme; 
}).AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, opt =>
{
    opt.AccessDeniedPath = "/Auth/AccessDenied";
}) 
.AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, opt => 
{ 
    opt.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme; 
    opt.Authority = "https://localhost:5005"; 
    opt.ClientId = "companyemployeeclient"; 
    opt.ResponseType = OpenIdConnectResponseType.Code; 
    opt.SaveTokens = true; 
    opt.ClientSecret = "CompanyEmployeeClientSecret"; 
    opt.UsePkce = true; 
    opt.GetClaimsFromUserInfoEndpoint = true;
    opt.ClaimActions.DeleteClaim("sid");
    opt.ClaimActions.DeleteClaim("idp");
    opt.Scope.Add("address");
    opt.Scope.Add("roles"); 
    opt.ClaimActions.MapUniqueJsonKey("role", "role");
    opt.Scope.Add("companyemployeeapi.scope");
    opt.Scope.Add("country");
    opt.ClaimActions.MapUniqueJsonKey("country", "country");
    opt.TokenValidationParameters = new TokenValidationParameters 
    { 
        RoleClaimType = JwtClaimTypes.Role 
    };
    opt.Scope.Add("offline_access");
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<BearerTokenHandler>();

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseSerilogRequestLogging();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

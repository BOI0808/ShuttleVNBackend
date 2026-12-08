using System.Text.Json.Serialization;
using dotenv.net;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Serilog;
using ShuttleVNBackend.Api;
using ShuttleVNBackend.Api.Extensions;
using ShuttleVNBackend.Api.HostedServices;
using ShuttleVNBackend.Api.Middlewares;
using ShuttleVNBackend.Api.Options;
using ShuttleVNBackend.Api.Services;
using ShuttleVNBackend.Application.Interfaces.Users;
using ShuttleVNBackend.Infrastructure.Persistence;

DotEnv.Load(new DotEnvOptions(
    overwriteExistingVars: false,
    probeForEnv: true,
    supportVariableExpansion: false));

var builder = WebApplication.CreateBuilder(args);
var avatarDirectory = Path.GetFullPath(
    builder.Configuration["AvatarStorage:Directory"] ?? "uploads/avatars",
    builder.Environment.ContentRootPath);
builder.Services.AddSingleton<IAvatarStorage>(services =>
    new LocalAvatarStorage(avatarDirectory, services.GetRequiredService<ILogger<LocalAvatarStorage>>()));

builder.Host.UseSerilog((context, config) =>
    config.ReadFrom.Configuration(context.Configuration));

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? [];

builder.Services.AddSwaggerGen();
builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter()
        );
    });

builder.Services.AddHealthChecks();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = CsrfTokenService.HeaderName;
    options.Cookie.Name = CsrfTokenService.AntiforgeryCookieName;
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.SameSite = SameSiteMode.Lax;
});
builder.Services.AddSingleton<CsrfTokenService>();
builder.Services.AddHostedService<PendingBookingExpiryService>();
builder.Services.AddAssistantRateLimit();
builder.Services.AddObservability(builder.Configuration);

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/auth/login";
        options.LogoutPath = "/auth/logout";
        options.Cookie.HttpOnly = true;
        options.Cookie.Name = "shuttlevn.auth";
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("CustomerOnly", policy => policy.RequireRole("Customer"))
    .AddPolicy("StaffOnly", policy => policy.RequireRole("Employee", "Admin"))
    .AddPolicy("AdminOnly", policy => policy.RequireClaim("IsAdmin", "true"));

builder.Services.Configure<AdminAccountOptions>(
    builder.Configuration.GetSection(AdminAccountOptions.SectionName));

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.UseSwagger(options => { options.RouteTemplate = "openapi/{documentName}.json"; });

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedFor
});

app.UseCors("Frontend");

app.UseHttpsRedirection();
Directory.CreateDirectory(avatarDirectory);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(avatarDirectory),
    RequestPath = LocalAvatarStorage.RequestPath,
    ContentTypeProvider = new FileExtensionContentTypeProvider(new Dictionary<string, string>
    {
        [".jpg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    }),
    OnPrepareResponse = context =>
    {
        context.Context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Context.Response.Headers.CacheControl = "no-cache";
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<CsrfProtectionMiddleware>();
app.UseRateLimiter();

app.MapControllers();

app.MapHealthChecks("/health");

if (app.Configuration.GetValue<bool>("Otel:Enabled")) app.MapPrometheusScrapingEndpoint();

await app.SeedAdminAccountAsync();

await app.RunAsync();

using Eterna.Application;
using Eterna.Application.Options;
using Eterna.Infrastructure;
using Eterna.Infrastructure.Persistence;
using Eterna.Web.Hosting;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// Evaluation database testing has an explicit opt-in and never dispatches email.
// Normalize effective intake options before startup validation and binding; hosted
// environment variables left over from private preview must not conflict with this mode.
if (builder.Configuration.GetValue<bool>("PublicLaunch:EvaluationEnabled")
    && builder.Configuration.GetValue<bool>("PublicLaunch:EvaluationStorageEnabled"))
{
    builder.Configuration["Contact:SubmissionsEnabled"] = "true";
    builder.Configuration["Contact:SendNotifications"] = "false";
}

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

builder.Services.Configure<CompanyOptions>(builder.Configuration.GetSection(CompanyOptions.SectionName));
builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection(SiteOptions.SectionName));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.SectionName));
builder.Services.Configure<ContactOptions>(builder.Configuration.GetSection(ContactOptions.SectionName));
builder.Services.Configure<RateLimitingOptions>(builder.Configuration.GetSection(RateLimitingOptions.SectionName));
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.ValueCountLimit = 32;
    options.ValueLengthLimit = 8 * 1024;
    options.MultipartBodyLengthLimit = 64 * 1024;
});

builder.Services.AddEternaForwardedHeaders(builder.Configuration);
PublicLaunchOptions.Validate(builder.Configuration, builder.Environment);
builder.Services.Configure<PublicLaunchOptions>(builder.Configuration.GetSection(PublicLaunchOptions.SectionName));
builder.Services.AddEternaPreviewAccess(builder.Configuration);

var cookieSecurePolicy = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
builder.Services.AddEternaDataProtection(builder.Configuration, builder.Environment);
builder.Services.AddEternaRateLimiting(builder.Configuration);
builder.Services.AddRazorPages(options =>
{
    options.Conventions.Add(new ContactRateLimitConvention());
    if (!builder.Environment.IsDevelopment())
    {
        options.Conventions.Add(new DesignSystemRouteConvention());
    }
});
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
});
builder.Services.Configure<CookieTempDataProviderOptions>(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
});

var app = builder.Build();

var autoInitializeInDevelopment = app.Configuration.GetValue<bool>(
    $"{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.AutoInitializeInDevelopment)}");
var persistDataProtectionKeysInDevelopment = app.Configuration.GetValue<bool>(
    $"{EternaDataProtectionOptions.SectionName}:{nameof(EternaDataProtectionOptions.PersistKeysToDatabaseInDevelopment)}");

if (app.Environment.IsDevelopment() && autoInitializeInDevelopment)
{
    try
    {
        var initializer = app.Services.GetRequiredService<IDatabaseInitializer>();
        await initializer.InitializeAsync(
            app.Services,
            initializeDataProtectionKeys: persistDataProtectionKeysInDevelopment);
    }
    catch (Exception exception)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Eterna.Startup");
        logger.LogError(
            "Development database initialization failed ({ExceptionType}). The site will start without a live database.",
            exception.GetType().Name);
    }
}

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}
else
{
    app.UseDeveloperExceptionPage();
}

app.UseEternaSecurityHeaders();
app.UseEternaPreviewAccess();
app.UseStatusCodePagesWithReExecute("/StatusCode", "?code={0}");

if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

var cacheStaticAssets = !app.Environment.IsDevelopment();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = staticFileContext =>
    {
        if (cacheStaticAssets && staticFileContext.Context.Response.Headers.CacheControl != "no-store")
        {
            staticFileContext.Context.Response.Headers.CacheControl = "public,max-age=604800";
        }
    }
});
app.UseRouting();
app.UseRateLimiter();
app.UseAntiforgery();
app.MapEternaHealthEndpoints();
app.MapRazorPages();

app.Run();

public partial class Program
{
}

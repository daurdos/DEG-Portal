using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using DegPortal.Api.Auth;
using DegPortal.Api.Data;
using DegPortal.Api.Endpoints;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Db")
    ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings__Db");
var edsUrl = builder.Configuration["Eds:Url"] ?? "http://eds:8090";

builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));
builder.Services.AddHttpClient("eds", c => { c.BaseAddress = new Uri(edsUrl); c.Timeout = TimeSpan.FromSeconds(5); });
builder.Services.AddHttpClient<EdsClient>(c => { c.BaseAddress = new Uri(edsUrl); c.Timeout = TimeSpan.FromSeconds(30); });

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Ключи шифрования cookie храним на томе, чтобы сессии переживали перезапуск
var keysDir = builder.Configuration["DataProtection:KeysDir"] ?? "/keys";
builder.Services.AddDataProtection()
    .SetApplicationName("deg-portal")
    .PersistKeysToFileSystem(new DirectoryInfo(keysDir));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "deg_session";
        o.Cookie.HttpOnly = true;
        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.ExpireTimeSpan = TimeSpan.FromDays(14);
        o.SlidingExpiration = true;
        // API: вместо редиректа на страницу входа - коды 401/403
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    });
builder.Services.AddAuthorization();

// Защита от подбора паролей: не больше 10 попыток входа в минуту с одного адреса
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("verify", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("sign", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

// За обратным прокси (Caddy) - доверяем его заголовкам X-Forwarded-*
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
#pragma warning disable ASPDEPR005 // KnownNetworks устарел в .NET 10, но работает
    o.KnownNetworks.Clear();
#pragma warning restore ASPDEPR005
    o.KnownProxies.Clear();
});

var app = builder.Build();

await Migrator.RunAsync(connectionString, app.Logger);

app.UseForwardedHeaders();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Проверка, что все части системы живы: бэкенд, база, сервис ЭЦП.
app.MapGet("/api/health", async (AppDbContext db, IHttpClientFactory http, CancellationToken ct) =>
{
    var dbOk = false;
    try { dbOk = await db.Database.CanConnectAsync(ct); } catch { /* база недоступна */ }

    var edsOk = false;
    try
    {
        using var resp = await http.CreateClient("eds").GetAsync("/health", ct);
        edsOk = resp.IsSuccessStatusCode;
    }
    catch { /* сервис ЭЦП недоступен */ }

    // Версия для людей (1.N, N - номер выкладки); если не задана - короткий хэш коммита
    var release = Environment.GetEnvironmentVariable("APP_RELEASE");
    var commit = Environment.GetEnvironmentVariable("APP_VERSION") ?? "dev";
    var version = string.IsNullOrWhiteSpace(release) ? commit[..Math.Min(7, commit.Length)] : release;
    var body = new { status = dbOk && edsOk ? "ok" : "degraded", backend = true, db = dbOk, eds = edsOk, version };
    return dbOk && edsOk ? Results.Ok(body) : Results.Json(body, statusCode: 503);
});

app.MapAuth();
app.MapMe();
app.MapAdmin();
app.MapCourses();
app.MapCertificates();

app.Run();

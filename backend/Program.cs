using DegPortal.Api.Data;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Db")
    ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings__Db");
var edsUrl = builder.Configuration["Eds:Url"] ?? "http://eds:8090";

builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));
builder.Services.AddHttpClient("eds", c =>
{
    c.BaseAddress = new Uri(edsUrl);
    c.Timeout = TimeSpan.FromSeconds(5);
});

// За обратным прокси (Caddy) — доверяем его заголовкам X-Forwarded-*
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
#pragma warning disable ASPDEPR005 // KnownNetworks устарел в .NET 10, но работает
    o.KnownNetworks.Clear();
#pragma warning restore ASPDEPR005
    o.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();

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

    var version = Environment.GetEnvironmentVariable("APP_VERSION") ?? "dev";
    var body = new { status = dbOk && edsOk ? "ok" : "degraded", backend = true, db = dbOk, eds = edsOk, version };
    return dbOk && edsOk ? Results.Ok(body) : Results.Json(body, statusCode: 503);
});

app.Run();

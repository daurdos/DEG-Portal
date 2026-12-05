using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using DegPortal.Api.Auth;
using DegPortal.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DegPortal.Api.Endpoints;

public static partial class AuthEndpoints
{
    public record RegisterRequest(string? FullName, string? Email, string? Password, bool Consent);
    public record LoginRequest(string? Email, string? Password);
    public record EdsLoginRequest(string? Nonce, string? Cms, bool Consent);
    public record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

    private static readonly PasswordHasher<User> Hasher = new();

    [GeneratedRegex(@"^\d{12}$")]
    private static partial Regex IinRegex();

    public static void MapAuth(this WebApplication app)
    {
        var g = app.MapGroup("/api/auth").RequireRateLimiting("auth");

        // ---------- Слушатели: почта + пароль ----------

        g.MapPost("/register", async (RegisterRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var fullName = req.FullName?.Trim() ?? "";
            var email = NormalizeEmail(req.Email);
            if (fullName.Length is < 5 or > 200) return Bad("Укажите ФИО полностью");
            if (email is null) return Bad("Укажите корректную почту");
            if (!PasswordOk(req.Password, out var pwError)) return Bad(pwError);
            if (!req.Consent) return Bad("Нужно согласие на обработку персональных данных");
            if (await db.Users.AnyAsync(u => u.Email == email)) return Results.Conflict(new { error = "Эта почта уже зарегистрирована" });

            var user = new User
            {
                FullName = fullName,
                Email = email,
                PdConsentAt = DateTimeOffset.UtcNow,
                LastLoginAt = DateTimeOffset.UtcNow,
            };
            user.PasswordHash = Hasher.HashPassword(user, req.Password!);
            db.Users.Add(user);
            Audit.Add(db, ctx, user, "user.register", "user", user.Id.ToString());
            await db.SaveChangesAsync();

            await AuthHelpers.SignInAsync(ctx, user, viaEds: false);
            return Results.Ok(user.ToDto(false));
        });

        g.MapPost("/login", async (LoginRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var email = NormalizeEmail(req.Email);
            var user = email is null ? null : await db.Users.FirstOrDefaultAsync(u => u.Email == email);
            if (user?.PasswordHash is null || string.IsNullOrEmpty(req.Password))
                return Results.Json(new { error = "Неверная почта или пароль" }, statusCode: 401);

            var check = Hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password);
            if (check == PasswordVerificationResult.Failed)
            {
                Audit.Add(db, ctx, user, "user.login_failed", "user", user.Id.ToString());
                await db.SaveChangesAsync();
                return Results.Json(new { error = "Неверная почта или пароль" }, statusCode: 401);
            }
            if (check == PasswordVerificationResult.SuccessRehashNeeded)
                user.PasswordHash = Hasher.HashPassword(user, req.Password);

            user.LastLoginAt = DateTimeOffset.UtcNow;
            Audit.Add(db, ctx, user, "user.login", "user", user.Id.ToString(), "password");
            await db.SaveChangesAsync();

            await AuthHelpers.SignInAsync(ctx, user, viaEds: false);
            return Results.Ok(user.ToDto(false));
        });

        // ---------- Сотрудники: ЭЦП через NCALayer ----------

        g.MapPost("/eds/challenge", async (AppDbContext db) =>
        {
            await db.AuthChallenges.Where(c => c.ExpiresAt < DateTimeOffset.UtcNow.AddMinutes(-10)).ExecuteDeleteAsync();
            var nonce = "deg-portal-login:" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            db.AuthChallenges.Add(new AuthChallenge { Nonce = nonce, ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(2) });
            await db.SaveChangesAsync();
            return Results.Ok(new { nonce });
        });

        g.MapPost("/eds/login", async (EdsLoginRequest req, AppDbContext db, EdsClient eds,
            IConfiguration cfg, HttpContext ctx) =>
        {
            if (string.IsNullOrEmpty(req.Nonce) || string.IsNullOrEmpty(req.Cms)) return Bad("Нет подписи");

            var challenge = await db.AuthChallenges.FirstOrDefaultAsync(c => c.Nonce == req.Nonce);
            if (challenge is null || challenge.Used || challenge.ExpiresAt < DateTimeOffset.UtcNow)
                return Results.Json(new { error = "Время на подпись истекло, попробуйте ещё раз" }, statusCode: 401);
            challenge.Used = true;
            await db.SaveChangesAsync();

            var v = await eds.VerifyAsync(req.Cms, req.Nonce, ctx.RequestAborted);
            if (!v.Valid || v.Iin is null || !IinRegex().IsMatch(v.Iin))
            {
                Audit.Add(db, ctx, null, "eds.login_failed", details: v.Error);
                await db.SaveChangesAsync();
                return Results.Json(new { error = v.Error ?? "Подпись не прошла проверку" }, statusCode: 401);
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Iin == v.Iin);
            var isNew = user is null;
            if (user is null)
            {
                if (!req.Consent) return Bad("Нужно согласие на обработку персональных данных");
                user = new User { FullName = v.FullName ?? "Без имени", Iin = v.Iin, PdConsentAt = DateTimeOffset.UtcNow };
                db.Users.Add(user);
            }

            // Данные из сертификата - главные
            if (!string.IsNullOrWhiteSpace(v.FullName)) user.FullName = v.FullName;
            user.Bin = v.Bin;
            user.OrganizationName = v.OrganizationName;
            user.LastLoginAt = DateTimeOffset.UtcNow;

            // Суперадмины задаются ИИН в настройках сервера (ADMIN_IINS через запятую)
            var adminIins = (cfg["ADMIN_IINS"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (adminIins.Contains(v.Iin) && !user.IsAdmin)
            {
                user.IsAdmin = true;
                Audit.Add(db, ctx, user, "role.admin_bootstrap", "user", user.Id.ToString());
            }

            Audit.Add(db, ctx, user, isNew ? "user.register_eds" : "user.login", "user", user.Id.ToString(), "eds");
            await db.SaveChangesAsync();

            await AuthHelpers.SignInAsync(ctx, user, viaEds: true);
            return Results.Ok(new { user = user.ToDto(true), isNew });
        });

        // ---------- Общее ----------

        g.MapPost("/logout", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok();
        });

        app.MapGet("/api/auth/me", async (AppDbContext db, HttpContext ctx) =>
        {
            var user = await ctx.CurrentUserAsync(db);
            return user is null ? Results.Unauthorized() : Results.Ok(user.ToDto(ctx.User.ViaEds()));
        });

        g.MapPost("/change-password", async (ChangePasswordRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var user = await ctx.CurrentUserAsync(db);
            if (user is null) return Results.Unauthorized();
            if (user.PasswordHash is null) return Bad("У этой учётной записи нет пароля");
            if (!user.MustChangePassword &&
                Hasher.VerifyHashedPassword(user, user.PasswordHash, req.CurrentPassword ?? "") == PasswordVerificationResult.Failed)
                return Bad("Текущий пароль неверный");
            if (!PasswordOk(req.NewPassword, out var pwError)) return Bad(pwError);

            user.PasswordHash = Hasher.HashPassword(user, req.NewPassword!);
            user.MustChangePassword = false;
            Audit.Add(db, ctx, user, "user.password_changed", "user", user.Id.ToString());
            await db.SaveChangesAsync();
            return Results.Ok(user.ToDto(ctx.User.ViaEds()));
        }).RequireAuthorization();
    }

    internal static string? NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        email = email.Trim().ToLowerInvariant();
        if (email.Length > 200) return null;
        try { return new MailAddress(email).Address == email && email.Contains('.') ? email : null; }
        catch (FormatException) { return null; }
    }

    internal static bool PasswordOk(string? pw, out string error)
    {
        error = "";
        if (pw is null || pw.Length < 8) { error = "Пароль - не короче 8 символов"; return false; }
        if (pw.Length > 128) { error = "Слишком длинный пароль"; return false; }
        if (!pw.Any(char.IsLetter) || !pw.Any(char.IsDigit)) { error = "В пароле нужны и буквы, и цифры"; return false; }
        return true;
    }

    internal static IResult Bad(string error) => Results.BadRequest(new { error });

    internal static PasswordHasher<User> PasswordHasher => Hasher;
}

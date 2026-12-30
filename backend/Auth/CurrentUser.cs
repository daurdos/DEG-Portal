using System.Security.Claims;
using DegPortal.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace DegPortal.Api.Auth;

public static class Policies
{
    public const string Admin = "admin";
    public const string Staff = "staff"; // вошёл по ЭЦП
}

public static class AuthHelpers
{
    public const string ClaimEds = "eds";

    /// <summary>Выдать сессионную cookie. viaEds - вход был по ЭЦП.</summary>
    public static Task SignInAsync(HttpContext ctx, User user, bool viaEds)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.FullName),
        };
        if (viaEds) claims.Add(new Claim(ClaimEds, "1"));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
        return ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
            new AuthenticationProperties { IsPersistent = true });
    }

    public static Guid? UserId(this ClaimsPrincipal p) =>
        Guid.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static bool ViaEds(this ClaimsPrincipal p) => p.HasClaim(ClaimEds, "1");

    /// <summary>Текущий пользователь из базы (роли всегда свежие) или null.</summary>
    public static async Task<User?> CurrentUserAsync(this HttpContext ctx, AppDbContext db)
    {
        var id = ctx.User.UserId();
        return id is null ? null : await db.Users.FindAsync([id.Value], ctx.RequestAborted);
    }

    /// <summary>Руководство портала: админ или генеральный директор - доступ к админке.</summary>
    public static bool IsManager(this User u) => u.IsAdmin || u.IsDirector;

    /// <summary>Суперадмин - админ, чей ИИН указан в настройках сервера (ADMIN_IINS).</summary>
    public static bool IsSuperAdmin(this User u) =>
        u.IsAdmin && u.Iin is not null &&
        (Environment.GetEnvironmentVariable("ADMIN_IINS") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(u.Iin);

    /// <summary>
    /// Доступ к админке. Админ и директор - только после входа по ЭЦП,
    /// суперадмин - ещё и по почте с паролем. Подписание сертификатов - всегда только по ЭЦП.
    /// </summary>
    public static bool CanManage(this User u, bool viaEds) => u.IsManager() && (viaEds || u.IsSuperAdmin());

    public static object ToDto(this User u, bool viaEds) => new
    {
        u.Id,
        u.FullName,
        u.Email,
        hasEds = u.Iin != null,
        iinMasked = u.Iin == null ? null : u.Iin[..4] + "••••" + u.Iin[^2..],
        u.Bin,
        u.OrganizationName,
        u.IsAdmin,
        isSuperAdmin = u.IsSuperAdmin(),
        isManager = u.IsManager(),
        canManage = u.CanManage(viaEds),
        u.IsDirector,
        teacherStatus = u.TeacherStatus.ToString(),
        u.MustChangePassword,
        viaEds,
    };
}

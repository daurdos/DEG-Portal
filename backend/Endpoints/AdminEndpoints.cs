using System.Security.Cryptography;
using DegPortal.Api.Auth;
using DegPortal.Api.Certificates;
using DegPortal.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DegPortal.Api.Endpoints;

public static class AdminEndpoints
{
    public record TeacherDecision(bool Approve);
    public record RolesRequest(bool? IsAdmin, bool? IsDirector);
    public record FullNameRequest(string? FullName);

    public static void MapAdmin(this WebApplication app)
    {
        // Админка: админ или генеральный директор после входа по ЭЦП; суперадмин - и по паролю
        var g = app.MapGroup("/api/admin").RequireAuthorization()
            .AddEndpointFilter(async (ctx, next) =>
            {
                var http = ctx.HttpContext;
                var db = http.RequestServices.GetRequiredService<AppDbContext>();
                var user = await http.CurrentUserAsync(db);
                if (user is null) return Results.Unauthorized();
                if (!user.CanManage(http.User.ViaEds())) return Results.Json(new { error = "Нет доступа" }, statusCode: 403);
                http.Items["admin"] = user;
                return await next(ctx);
            });

        g.MapGet("/users", async (string? q, string? filter, AppDbContext db) =>
        {
            var query = db.Users.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var s = q.Trim().ToLower();
                query = query.Where(u => u.FullName.ToLower().Contains(s)
                    || (u.Email != null && u.Email.Contains(s))
                    || (u.Iin != null && u.Iin.Contains(s)));
            }
            query = filter switch
            {
                "pending" => query.Where(u => u.TeacherStatus == TeacherStatus.Pending),
                "teachers" => query.Where(u => u.TeacherStatus == TeacherStatus.Approved),
                "staff" => query.Where(u => u.Iin != null),
                "listeners" => query.Where(u => u.Email != null),
                _ => query,
            };
            var users = await query.OrderByDescending(u => u.CreatedAt).Take(500).ToListAsync();
            return Results.Ok(users.Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.Iin, // админ видит ИИН целиком
                u.Bin,
                u.OrganizationName,
                u.IsAdmin,
                u.IsDirector,
                teacherStatus = u.TeacherStatus.ToString(),
                u.CreatedAt,
                u.LastLoginAt,
            }));
        });

        g.MapPost("/users/{id:guid}/teacher", async (Guid id, TeacherDecision req, AppDbContext db, HttpContext ctx) =>
        {
            var admin = (User)ctx.Items["admin"]!;
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (user.Iin is null) return AuthEndpoints.Bad("Преподаватель должен входить по ЭЦП");

            user.TeacherStatus = req.Approve ? TeacherStatus.Approved : TeacherStatus.Rejected;
            Audit.Add(db, ctx, admin, req.Approve ? "teacher.approved" : "teacher.rejected", "user", user.Id.ToString(), user.FullName);
            await db.SaveChangesAsync();
            return Results.Ok();
        });

        g.MapPost("/users/{id:guid}/roles", async (Guid id, RolesRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var admin = (User)ctx.Items["admin"]!;
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (user.Iin is null && (req.IsAdmin == true || req.IsDirector == true))
                return AuthEndpoints.Bad("Роли сотрудников - только для входящих по ЭЦП");
            if (user.Id == admin.Id && req.IsAdmin == false)
                return AuthEndpoints.Bad("Нельзя снять права администратора с самого себя");
            // Админов и генерального директора назначает и снимает только суперадмин
            if ((req.IsDirector is not null || req.IsAdmin is not null) && !admin.IsSuperAdmin())
                return Results.Json(new { error = "Назначать админов и генерального директора может только суперадмин" }, statusCode: 403);

            if (req.IsAdmin is bool a && a != user.IsAdmin)
            {
                user.IsAdmin = a;
                Audit.Add(db, ctx, admin, a ? "role.admin_granted" : "role.admin_revoked", "user", user.Id.ToString(), user.FullName);
            }
            if (req.IsDirector is bool d && d != user.IsDirector)
            {
                user.IsDirector = d;
                Audit.Add(db, ctx, admin, d ? "role.director_granted" : "role.director_revoked", "user", user.Id.ToString(), user.FullName);
            }
            await db.SaveChangesAsync();
            return Results.Ok();
        });

        // Слушатель забыл пароль: админ выдаёт временный, при входе слушатель обязан сменить
        g.MapPost("/users/{id:guid}/reset-password", async (Guid id, AppDbContext db, HttpContext ctx) =>
        {
            var admin = (User)ctx.Items["admin"]!;
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (user.Email is null) return AuthEndpoints.Bad("У пользователя нет входа по почте");
            // Иначе обычный админ мог бы сбросить пароль суперадмину и войти под ним
            if (user.IsManager() && !admin.IsSuperAdmin())
                return Results.Json(new { error = "Сбросить пароль администратору может только суперадмин" }, statusCode: 403);

            var temp = TempPassword();
            user.PasswordHash = AuthEndpoints.PasswordHasher.HashPassword(user, temp);
            user.MustChangePassword = true;
            Audit.Add(db, ctx, admin, "user.password_reset", "user", user.Id.ToString(), user.FullName);
            await db.SaveChangesAsync();
            return Results.Ok(new { temporaryPassword = temp });
        });

        // Админ исправляет ФИО слушателя (у вошедших по ЭЦП ФИО берётся из сертификата)
        g.MapPut("/users/{id:guid}/fullname", async (Guid id, FullNameRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var admin = (User)ctx.Items["admin"]!;
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (user.Iin is not null) return AuthEndpoints.Bad("ФИО берётся из сертификата ЭЦП");
            var fullName = req.FullName?.Trim() ?? "";
            if (fullName.Length is < 5 or > 200) return AuthEndpoints.Bad("Укажите ФИО полностью");
            Audit.Add(db, ctx, admin, "user.fullname_changed", "user", user.Id.ToString(), $"{user.FullName} → {fullName}");
            user.FullName = fullName;
            await CertificateService.UpdateUnsignedNamesAsync(db, user.Id, fullName);
            await db.SaveChangesAsync();
            return Results.Ok();
        });

        g.MapGet("/audit", async (int? take, AppDbContext db) =>
        {
            var n = Math.Clamp(take ?? 200, 1, 1000);
            var rows = await db.AuditLog.AsNoTracking().OrderByDescending(a => a.Id).Take(n).ToListAsync();
            return Results.Ok(rows);
        });
    }

    private static string TempPassword()
    {
        const string letters = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ";
        const string digits = "23456789";
        var chars = new char[10];
        for (var i = 0; i < 8; i++) chars[i] = letters[RandomNumberGenerator.GetInt32(letters.Length)];
        for (var i = 8; i < 10; i++) chars[i] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        return new string(chars);
    }
}

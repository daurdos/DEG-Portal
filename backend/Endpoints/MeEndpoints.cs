using DegPortal.Api.Auth;
using DegPortal.Api.Certificates;
using DegPortal.Api.Data;

namespace DegPortal.Api.Endpoints;

public static class MeEndpoints
{
    public record ProfileRequest(string? FullName);

    public static void MapMe(this WebApplication app)
    {
        var g = app.MapGroup("/api/me").RequireAuthorization();

        // Слушатель может исправить своё ФИО. У вошедших по ЭЦП ФИО берётся из сертификата.
        g.MapPut("/profile", async (ProfileRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var user = await ctx.CurrentUserAsync(db);
            if (user is null) return Results.Unauthorized();
            if (user.Iin is not null) return AuthEndpoints.Bad("ФИО берётся из сертификата ЭЦП и не меняется вручную");
            var fullName = req.FullName?.Trim() ?? "";
            if (fullName.Length is < 5 or > 200) return AuthEndpoints.Bad("Укажите ФИО полностью");

            Audit.Add(db, ctx, user, "user.fullname_changed", "user", user.Id.ToString(), $"{user.FullName} → {fullName}");
            user.FullName = fullName;
            await CertificateService.UpdateUnsignedNamesAsync(db, user.Id, fullName);
            await db.SaveChangesAsync();
            return Results.Ok(user.ToDto(ctx.User.ViaEds()));
        });

        // Заявка «Я преподаватель» - только для вошедших по ЭЦП
        g.MapPost("/teacher-request", async (AppDbContext db, HttpContext ctx) =>
        {
            var user = await ctx.CurrentUserAsync(db);
            if (user is null) return Results.Unauthorized();
            if (!ctx.User.ViaEds() || user.Iin is null) return AuthEndpoints.Bad("Заявку можно подать только после входа по ЭЦП");
            if (user.TeacherStatus is TeacherStatus.Pending or TeacherStatus.Approved)
                return Results.Ok(user.ToDto(true));

            user.TeacherStatus = TeacherStatus.Pending;
            Audit.Add(db, ctx, user, "teacher.requested", "user", user.Id.ToString());
            await db.SaveChangesAsync();
            return Results.Ok(user.ToDto(true));
        });
    }
}

using System.Text;
using DegPortal.Api.Auth;
using DegPortal.Api.Certificates;
using DegPortal.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DegPortal.Api.Endpoints;

public static class CourseEndpoints
{
    public record CourseRequest(
        string? Title, string? Language, int Hours, DateOnly? StartDate, DateOnly? EndDate, decimal? Price,
        string? Description, string? Syllabus, string? Plan, string? Schedule, bool IsPublished, bool EnrollmentOpen);
    public record TeachersRequest(List<Guid>? UserIds);
    public record EnrollmentUpdate(EnrollmentStatus? Status, bool? IsPaid);
    public record TeacherMark(EnrollmentStatus Status);

    private static readonly string[] Languages = ["kk", "ru", "en"];

    // ---------- Представления ----------

    private static object CourseSummary(Course c, Enrollment? my = null) => new
    {
        c.Id, c.Index, c.Title, c.Language, c.Hours, c.StartDate, c.EndDate, c.Price,
        c.IsPublished, c.EnrollmentOpen,
        teachers = c.Teachers.Where(t => t.User != null).Select(t => new { t.UserId, t.User!.FullName }),
        myEnrollment = my is null ? null : new { my.Id, status = my.Status.ToString(), my.IsPaid },
    };

    private static object CourseFull(Course c, Enrollment? my = null) => new
    {
        c.Id, c.Index, c.Title, c.Language, c.Hours, c.StartDate, c.EndDate, c.Price,
        c.Description, c.Syllabus, c.Plan, c.Schedule, c.IsPublished, c.EnrollmentOpen,
        teachers = c.Teachers.Where(t => t.User != null).Select(t => new { t.UserId, t.User!.FullName }),
        myEnrollment = my is null ? null : new { my.Id, status = my.Status.ToString(), my.IsPaid },
    };

    private static object EnrollmentRow(Enrollment e) => new
    {
        e.Id,
        e.UserId,
        fullName = e.User!.FullName,
        email = e.User.Email,
        hasEds = e.User.Iin != null,
        status = e.Status.ToString(),
        e.IsPaid,
        e.CreatedAt,
        e.StatusChangedAt,
    };

    public static void MapCourses(this WebApplication app)
    {
        // ---------- Каталог (видят все) ----------

        app.MapGet("/api/courses", async (AppDbContext db, HttpContext ctx) =>
        {
            var me = await ctx.CurrentUserAsync(db);
            var courses = await db.Courses.AsNoTracking()
                .Where(c => c.IsPublished)
                .Include(c => c.Teachers).ThenInclude(t => t.User)
                .OrderBy(c => c.StartDate == null).ThenBy(c => c.StartDate).ThenBy(c => c.Index)
                .ToListAsync();
            var mine = me is null
                ? new Dictionary<Guid, Enrollment>()
                : await db.Enrollments.AsNoTracking().Where(e => e.UserId == me.Id).ToDictionaryAsync(e => e.CourseId);
            return Results.Ok(courses.Select(c => CourseSummary(c, mine.GetValueOrDefault(c.Id))));
        });

        // Архив: курсы, проведённые до запуска портала (по историческим сертификатам)
        app.MapGet("/api/courses/archive", async (AppDbContext db) =>
        {
            var rows = await db.Certificates.AsNoTracking()
                .Where(c => c.Status == CertificateStatus.Historical)
                .GroupBy(c => new { c.CourseTitle, c.StartDate, c.EndDate })
                .Select(g => new { g.Key.CourseTitle, g.Key.StartDate, g.Key.EndDate, hoursMin = g.Min(x => x.Hours), hours = g.Max(x => x.Hours), graduates = g.Count() })
                .ToListAsync();
            return Results.Ok(rows.OrderByDescending(r => r.StartDate).Select(r => new
            {
                title = r.CourseTitle,
                r.StartDate,
                r.EndDate,
                r.hoursMin,
                r.hours,
                r.graduates,
            }));
        });

        app.MapGet("/api/courses/{id:guid}", async (Guid id, AppDbContext db, HttpContext ctx) =>
        {
            var me = await ctx.CurrentUserAsync(db);
            var c = await db.Courses.AsNoTracking()
                .Include(x => x.Teachers).ThenInclude(t => t.User)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var canSeeDraft = me is not null && (me.IsManager() || c.Teachers.Any(t => t.UserId == me.Id));
            if (!c.IsPublished && !canSeeDraft) return Results.NotFound();
            var my = me is null ? null : await db.Enrollments.AsNoTracking().FirstOrDefaultAsync(e => e.CourseId == id && e.UserId == me.Id);
            return Results.Ok(CourseFull(c, my));
        });

        // ---------- Слушатель ----------

        app.MapPost("/api/courses/{id:guid}/enroll", async (Guid id, AppDbContext db, HttpContext ctx) =>
        {
            var me = await ctx.CurrentUserAsync(db);
            if (me is null) return Results.Unauthorized();
            var c = await db.Courses.FindAsync(id);
            if (c is null || !c.IsPublished) return Results.NotFound();
            if (!c.EnrollmentOpen) return AuthEndpoints.Bad("Запись на этот курс закрыта");
            if (await db.CourseTeachers.AnyAsync(t => t.CourseId == id && t.UserId == me.Id))
                return AuthEndpoints.Bad("Вы преподаёте этот курс");
            if (await db.Enrollments.AnyAsync(e => e.CourseId == id && e.UserId == me.Id))
                return AuthEndpoints.Bad("Вы уже записаны на этот курс");

            var en = new Enrollment { CourseId = id, UserId = me.Id };
            db.Enrollments.Add(en);
            Audit.Add(db, ctx, me, "enrollment.applied", "course", c.Index, c.Title);
            await db.SaveChangesAsync();
            return Results.Ok(new { en.Id, status = en.Status.ToString(), en.IsPaid });
        }).RequireAuthorization();

        app.MapDelete("/api/courses/{id:guid}/enroll", async (Guid id, AppDbContext db, HttpContext ctx) =>
        {
            var me = await ctx.CurrentUserAsync(db);
            if (me is null) return Results.Unauthorized();
            var en = await db.Enrollments.Include(e => e.Course).FirstOrDefaultAsync(e => e.CourseId == id && e.UserId == me.Id);
            if (en is null) return Results.NotFound();
            if (en.Status != EnrollmentStatus.Applied) return AuthEndpoints.Bad("Вы уже зачислены - для отмены обратитесь к администратору");
            db.Enrollments.Remove(en);
            Audit.Add(db, ctx, me, "enrollment.cancelled", "course", en.Course!.Index, en.Course.Title);
            await db.SaveChangesAsync();
            return Results.Ok();
        }).RequireAuthorization();

        app.MapGet("/api/me/enrollments", async (AppDbContext db, HttpContext ctx) =>
        {
            var me = await ctx.CurrentUserAsync(db);
            if (me is null) return Results.Unauthorized();
            var list = await db.Enrollments.AsNoTracking()
                .Where(e => e.UserId == me.Id)
                .Include(e => e.Course)
                .OrderByDescending(e => e.CreatedAt)
                .ToListAsync();
            return Results.Ok(list.Select(e => new
            {
                e.Id, status = e.Status.ToString(), e.IsPaid, e.CreatedAt,
                course = new { e.Course!.Id, e.Course.Index, e.Course.Title, e.Course.StartDate, e.Course.EndDate, e.Course.Hours },
            }));
        }).RequireAuthorization();

        // ---------- Преподаватель (вход по ЭЦП, роль подтверждена) ----------

        var teach = app.MapGroup("/api/teacher").RequireAuthorization()
            .AddEndpointFilter(async (ctx, next) =>
            {
                var http = ctx.HttpContext;
                var db = http.RequestServices.GetRequiredService<AppDbContext>();
                var user = await http.CurrentUserAsync(db);
                if (user is null) return Results.Unauthorized();
                if (!http.User.ViaEds() || (user.TeacherStatus != TeacherStatus.Approved && !user.IsAdmin))
                    return Results.Json(new { error = "Нет доступа" }, statusCode: 403);
                http.Items["user"] = user;
                return await next(ctx);
            });

        teach.MapGet("/courses", async (AppDbContext db, HttpContext ctx) =>
        {
            var me = (User)ctx.Items["user"]!;
            var courses = await db.Courses.AsNoTracking()
                .Where(c => c.Teachers.Any(t => t.UserId == me.Id))
                .Include(c => c.Teachers).ThenInclude(t => t.User)
                .OrderByDescending(c => c.StartDate)
                .ToListAsync();
            var ids = courses.Select(c => c.Id).ToList();
            var counts = await db.Enrollments.Where(e => ids.Contains(e.CourseId))
                .GroupBy(e => e.CourseId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n);
            return Results.Ok(courses.Select(c => new { course = CourseSummary(c), listeners = counts.GetValueOrDefault(c.Id) }));
        });

        teach.MapGet("/courses/{id:guid}/enrollments", async (Guid id, AppDbContext db, HttpContext ctx) =>
        {
            var me = (User)ctx.Items["user"]!;
            if (!await db.CourseTeachers.AnyAsync(t => t.CourseId == id && t.UserId == me.Id)) return Results.NotFound();
            var list = await db.Enrollments.AsNoTracking().Where(e => e.CourseId == id)
                .Include(e => e.User).OrderBy(e => e.User!.FullName).ToListAsync();
            return Results.Ok(list.Select(EnrollmentRow));
        });

        // Преподаватель отмечает итог: завершил / не завершил (только у зачисленных)
        teach.MapPost("/enrollments/{id:guid}/status", async (Guid id, TeacherMark req, AppDbContext db, HttpContext ctx) =>
        {
            var me = (User)ctx.Items["user"]!;
            var en = await db.Enrollments.Include(e => e.Course).Include(e => e.User).FirstOrDefaultAsync(e => e.Id == id);
            if (en is null || !await db.CourseTeachers.AnyAsync(t => t.CourseId == en.CourseId && t.UserId == me.Id))
                return Results.NotFound();
            if (req.Status is not (EnrollmentStatus.Completed or EnrollmentStatus.NotCompleted or EnrollmentStatus.Enrolled))
                return AuthEndpoints.Bad("Недопустимый статус");
            if (en.Status is EnrollmentStatus.Applied or EnrollmentStatus.Rejected)
                return AuthEndpoints.Bad("Слушатель ещё не зачислен");

            Audit.Add(db, ctx, me, "enrollment.status", "enrollment", en.Id.ToString(),
                $"{en.User!.FullName}, {en.Course!.Index}: {en.Status} → {req.Status}");
            en.Status = req.Status;
            en.StatusChangedAt = DateTimeOffset.UtcNow;
            await CertificateService.SyncForEnrollmentAsync(db, ctx, me, en);
            await db.SaveChangesAsync();
            return Results.Ok(EnrollmentRow(en));
        });

        // ---------- Админ ----------

        var admin = app.MapGroup("/api/admin").RequireAuthorization()
            .AddEndpointFilter(async (ctx, next) =>
            {
                var http = ctx.HttpContext;
                var db = http.RequestServices.GetRequiredService<AppDbContext>();
                var user = await http.CurrentUserAsync(db);
                if (user is null) return Results.Unauthorized();
                if (!user.IsManager() || !http.User.ViaEds()) return Results.Json(new { error = "Нет доступа" }, statusCode: 403);
                http.Items["admin"] = user;
                return await next(ctx);
            });

        admin.MapGet("/courses", async (AppDbContext db) =>
        {
            var courses = await db.Courses.AsNoTracking()
                .Include(c => c.Teachers).ThenInclude(t => t.User)
                .OrderByDescending(c => c.Index).ToListAsync();
            var counts = await db.Enrollments.GroupBy(e => new { e.CourseId, e.Status })
                .Select(g => new { g.Key.CourseId, g.Key.Status, n = g.Count() }).ToListAsync();
            return Results.Ok(courses.Select(c => new
            {
                course = CourseSummary(c),
                stats = Enum.GetValues<EnrollmentStatus>().ToDictionary(
                    s => s.ToString(),
                    s => counts.Where(x => x.CourseId == c.Id && x.Status == s).Sum(x => x.n)),
            }));
        });

        admin.MapGet("/courses/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var c = await db.Courses.AsNoTracking().Include(x => x.Teachers).ThenInclude(t => t.User).FirstOrDefaultAsync(x => x.Id == id);
            return c is null ? Results.NotFound() : Results.Ok(CourseFull(c));
        });

        admin.MapPost("/courses", async (CourseRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var adminUser = (User)ctx.Items["admin"]!;
            if (Validate(req) is { } error) return AuthEndpoints.Bad(error);

            var year = (req.StartDate ?? DateOnly.FromDateTime(DateTime.UtcNow)).Year;
            var prefix = $"DEG-{year}-";
            var last = await db.Courses.Where(c => c.Index.StartsWith(prefix)).Select(c => c.Index).ToListAsync();
            var next = last.Select(i => int.TryParse(i[prefix.Length..], out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1;

            var c = new Course { Index = $"{prefix}{next:D4}", Title = req.Title!.Trim() };
            Apply(c, req);
            db.Courses.Add(c);
            Audit.Add(db, ctx, adminUser, "course.created", "course", c.Index, c.Title);
            await db.SaveChangesAsync();
            return Results.Ok(new { c.Id, c.Index });
        });

        admin.MapPut("/courses/{id:guid}", async (Guid id, CourseRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var adminUser = (User)ctx.Items["admin"]!;
            var c = await db.Courses.FindAsync(id);
            if (c is null) return Results.NotFound();
            if (Validate(req) is { } error) return AuthEndpoints.Bad(error);
            Apply(c, req);
            c.Title = req.Title!.Trim();
            Audit.Add(db, ctx, adminUser, "course.updated", "course", c.Index, c.Title);
            await db.SaveChangesAsync();
            return Results.Ok();
        });

        admin.MapDelete("/courses/{id:guid}", async (Guid id, AppDbContext db, HttpContext ctx) =>
        {
            var adminUser = (User)ctx.Items["admin"]!;
            var c = await db.Courses.FindAsync(id);
            if (c is null) return Results.NotFound();
            if (await db.Enrollments.AnyAsync(e => e.CourseId == id))
                return AuthEndpoints.Bad("На курс уже записались - удалить нельзя. Снимите курс с публикации.");
            db.Courses.Remove(c);
            Audit.Add(db, ctx, adminUser, "course.deleted", "course", c.Index, c.Title);
            await db.SaveChangesAsync();
            return Results.Ok();
        });

        admin.MapPut("/courses/{id:guid}/teachers", async (Guid id, TeachersRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var adminUser = (User)ctx.Items["admin"]!;
            var c = await db.Courses.Include(x => x.Teachers).FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var ids = (req.UserIds ?? []).Distinct().ToList();
            var teachers = await db.Users.Where(u => ids.Contains(u.Id) && u.TeacherStatus == TeacherStatus.Approved).ToListAsync();
            if (teachers.Count != ids.Count) return AuthEndpoints.Bad("Можно назначить только подтверждённых преподавателей");

            db.CourseTeachers.RemoveRange(c.Teachers.Where(t => !ids.Contains(t.UserId)));
            foreach (var uid in ids.Where(uid => c.Teachers.All(t => t.UserId != uid)))
                db.CourseTeachers.Add(new CourseTeacher { CourseId = c.Id, UserId = uid });
            Audit.Add(db, ctx, adminUser, "course.teachers", "course", c.Index, string.Join(", ", teachers.Select(t => t.FullName)));
            await db.SaveChangesAsync();

            // Состав преподавателей поменялся - возможно, у каких-то черновиков теперь собраны все подписи
            var drafts = await db.Certificates.Include(x => x.Signatures)
                .Where(x => x.CourseId == c.Id && x.Status == CertificateStatus.Draft).ToListAsync();
            foreach (var d in drafts) await CertificateService.TryIssueAsync(db, ctx, adminUser, d);
            await db.SaveChangesAsync();
            return Results.Ok();
        });

        admin.MapGet("/courses/{id:guid}/enrollments", async (Guid id, AppDbContext db) =>
        {
            var list = await db.Enrollments.AsNoTracking().Where(e => e.CourseId == id)
                .Include(e => e.User).OrderBy(e => e.CreatedAt).ToListAsync();
            return Results.Ok(list.Select(EnrollmentRow));
        });

        // Выгрузка списка слушателей курса - CSV, открывается в Excel
        admin.MapGet("/courses/{id:guid}/enrollments.csv", async (Guid id, AppDbContext db) =>
        {
            var c = await db.Courses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var list = await db.Enrollments.AsNoTracking().Where(e => e.CourseId == id)
                .Include(e => e.User).OrderBy(e => e.User!.FullName).ToListAsync();
            var sb = new StringBuilder();
            sb.AppendLine("ФИО;Почта;Статус;Оплачено;Записался;Статус изменён");
            foreach (var e in list)
                sb.AppendLine(string.Join(';',
                    Csv(e.User!.FullName), Csv(e.User.Email ?? ""), StatusRu(e.Status), e.IsPaid ? "да" : "нет",
                    e.CreatedAt.ToOffset(TimeSpan.FromHours(5)).ToString("dd.MM.yyyy HH:mm"),
                    e.StatusChangedAt.ToOffset(TimeSpan.FromHours(5)).ToString("dd.MM.yyyy HH:mm")));
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"{c.Index}-slushateli.csv");
        });

        admin.MapPost("/enrollments/{id:guid}", async (Guid id, EnrollmentUpdate req, AppDbContext db, HttpContext ctx) =>
        {
            var adminUser = (User)ctx.Items["admin"]!;
            var en = await db.Enrollments.Include(e => e.Course).Include(e => e.User).FirstOrDefaultAsync(e => e.Id == id);
            if (en is null) return Results.NotFound();
            var changes = new List<string>();
            if (req.Status is { } s && s != en.Status)
            {
                changes.Add($"{en.Status} → {s}");
                en.Status = s;
                en.StatusChangedAt = DateTimeOffset.UtcNow;
            }
            if (req.IsPaid is { } p && p != en.IsPaid)
            {
                changes.Add(p ? "оплачено" : "не оплачено");
                en.IsPaid = p;
            }
            if (changes.Count > 0)
            {
                Audit.Add(db, ctx, adminUser, "enrollment.updated", "enrollment", en.Id.ToString(),
                    $"{en.User!.FullName}, {en.Course!.Index}: {string.Join(", ", changes)}");
                await CertificateService.SyncForEnrollmentAsync(db, ctx, adminUser, en);
                await db.SaveChangesAsync();
            }
            return Results.Ok(EnrollmentRow(en));
        });
    }

    private static string? Validate(CourseRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Title) || r.Title.Trim().Length < 3) return "Укажите название курса";
        if (r.Language is null || !Languages.Contains(r.Language)) return "Укажите язык курса";
        if (r.Hours is < 1 or > 10000) return "Укажите количество часов";
        if (r.StartDate is { } s && r.EndDate is { } e && e < s) return "Дата окончания раньше даты начала";
        if (r.Price is < 0) return "Цена не может быть отрицательной";
        return null;
    }

    private static void Apply(Course c, CourseRequest r)
    {
        c.Language = r.Language!;
        c.Hours = r.Hours;
        c.StartDate = r.StartDate;
        c.EndDate = r.EndDate;
        c.Price = r.Price;
        c.Description = r.Description?.Trim() ?? "";
        c.Syllabus = r.Syllabus?.Trim() ?? "";
        c.Plan = r.Plan?.Trim() ?? "";
        c.Schedule = r.Schedule?.Trim() ?? "";
        c.IsPublished = r.IsPublished;
        c.EnrollmentOpen = r.EnrollmentOpen;
    }

    private static string Csv(string s) => s.Contains(';') || s.Contains('"') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;

    internal static string StatusRu(EnrollmentStatus s) => s switch
    {
        EnrollmentStatus.Applied => "записан",
        EnrollmentStatus.Enrolled => "зачислен",
        EnrollmentStatus.Completed => "завершил",
        EnrollmentStatus.NotCompleted => "не завершил",
        EnrollmentStatus.Rejected => "отклонён",
        _ => s.ToString(),
    };
}

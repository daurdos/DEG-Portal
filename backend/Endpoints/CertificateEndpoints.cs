using DegPortal.Api.Auth;
using DegPortal.Api.Certificates;
using DegPortal.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DegPortal.Api.Endpoints;

public static class CertificateEndpoints
{
    public record SignItem(Guid CertificateId, string? Cms);
    public record SignRequest(SignerRole Role, List<SignItem>? Items);
    public record RevokeRequest(string? Reason);
    public record HistoricalItem(string? Number, string? FullName, string? CourseTitle, int Hours,
        DateOnly? StartDate, DateOnly? EndDate, DateOnly? IssueDate, string? Language);
    public record HistoricalRequest(List<HistoricalItem>? Items);

    private static object SignatureDto(CertificateSignature s) => new
    {
        s.Id,
        role = s.Role.ToString(),
        s.SignerUserId,
        s.SignerName,
        s.SignerBin,
        s.SignerOrg,
        s.SignedAt,
        s.HasTimestamp,
    };

    private static object CertDto(Certificate c) => new
    {
        c.Id,
        c.Number,
        c.HasPrintedNumber,
        c.FullName,
        c.CourseTitle,
        c.CourseIndex,
        c.CourseId,
        c.Hours,
        c.StartDate,
        c.EndDate,
        c.Language,
        status = c.Status.ToString(),
        c.IssueDate,
        c.IssuedAt,
        c.RevokedAt,
        c.RevokeReason,
        signatures = c.Signatures.OrderBy(s => s.Role).ThenBy(s => s.SignedAt).Select(SignatureDto),
    };

    public static void MapCertificates(this WebApplication app)
    {
        // ================= Подписание (преподаватели и директор, вход по ЭЦП) =================

        var sign = app.MapGroup("/api/sign").RequireAuthorization()
            .AddEndpointFilter(async (ctx, next) =>
            {
                var http = ctx.HttpContext;
                var db = http.RequestServices.GetRequiredService<AppDbContext>();
                var user = await http.CurrentUserAsync(db);
                if (user is null) return Results.Unauthorized();
                if (!http.User.ViaEds() || user.Iin is null || (user.TeacherStatus != TeacherStatus.Approved && !user.IsDirector))
                    return Results.Json(new { error = "Подписывать могут преподаватели и директор после входа по ЭЦП" }, statusCode: 403);
                http.Items["user"] = user;
                return await next(ctx);
            });

        // Сколько сертификатов ждут моей подписи - по курсам и ролям
        sign.MapGet("/pending", async (AppDbContext db, HttpContext ctx) =>
        {
            var me = (User)ctx.Items["user"]!;
            var result = new List<object>();

            if (me.TeacherStatus == TeacherStatus.Approved)
            {
                var rows = await db.Certificates.AsNoTracking()
                    .Where(c => c.Status == CertificateStatus.Draft && c.CourseId != null
                        && db.CourseTeachers.Any(t => t.CourseId == c.CourseId && t.UserId == me.Id)
                        && !c.Signatures.Any(s => s.SignerUserId == me.Id && s.Role == SignerRole.Teacher))
                    .GroupBy(c => new { c.CourseId, c.CourseIndex, c.CourseTitle })
                    .Select(g => new { g.Key.CourseId, g.Key.CourseIndex, g.Key.CourseTitle, count = g.Count() })
                    .ToListAsync();
                result.AddRange(rows.Select(r => new { role = "Teacher", r.CourseId, r.CourseIndex, r.CourseTitle, r.count }));
            }
            if (me.IsDirector)
            {
                var rows = await db.Certificates.AsNoTracking()
                    .Where(c => c.Status == CertificateStatus.Draft && !c.Signatures.Any(s => s.Role == SignerRole.Director))
                    .GroupBy(c => new { c.CourseId, c.CourseIndex, c.CourseTitle })
                    .Select(g => new { g.Key.CourseId, g.Key.CourseIndex, g.Key.CourseTitle, count = g.Count() })
                    .ToListAsync();
                result.AddRange(rows.Select(r => new { role = "Director", r.CourseId, r.CourseIndex, r.CourseTitle, r.count }));
            }
            return Results.Ok(result);
        });

        // Черновики курса, которые я могу подписать в этой роли (с текстом для подписи)
        sign.MapGet("/pending/{courseId:guid}", async (Guid courseId, SignerRole role, AppDbContext db, HttpContext ctx) =>
        {
            var me = (User)ctx.Items["user"]!;
            if (!await CanSign(db, me, role, courseId)) return Results.Json(new { error = "Нет доступа" }, statusCode: 403);
            var list = await db.Certificates.AsNoTracking().Include(c => c.Signatures)
                .Where(c => c.CourseId == courseId && c.Status == CertificateStatus.Draft)
                .Where(c => role == SignerRole.Director
                    ? !c.Signatures.Any(s => s.Role == SignerRole.Director)
                    : !c.Signatures.Any(s => s.SignerUserId == me.Id && s.Role == SignerRole.Teacher))
                .OrderBy(c => c.FullName)
                .ToListAsync();
            return Results.Ok(list.Select(c => new
            {
                c.Id,
                c.Number,
                c.FullName,
                c.DataText,
                signedBy = c.Signatures.Select(s => s.SignerName),
            }));
        });

        // Принять подписи пачкой
        sign.MapPost("", async (SignRequest req, AppDbContext db, EdsClient eds, IConfiguration cfg, HttpContext ctx) =>
        {
            var me = (User)ctx.Items["user"]!;
            var items = req.Items ?? [];
            if (items.Count == 0) return AuthEndpoints.Bad("Нечего подписывать");
            if (items.Count > 200) return AuthEndpoints.Bad("Не больше 200 сертификатов за раз");
            var orgBin = cfg["DEG_BIN"]; // если задан - директор должен подписывать ключом именно этой организации

            var results = new List<object>();
            foreach (var item in items)
            {
                var c = await db.Certificates.Include(x => x.Signatures).FirstOrDefaultAsync(x => x.Id == item.CertificateId);
                string? error = null;
                if (c is null || c.Status != CertificateStatus.Draft) error = "Сертификат не ждёт подписи";
                else if (!await CanSign(db, me, req.Role, c.CourseId)) error = "Нет права подписывать этот сертификат";
                else if (req.Role == SignerRole.Director && c.Signatures.Any(s => s.Role == SignerRole.Director)) error = "Директор уже подписал";
                else if (c.Signatures.Any(s => s.SignerUserId == me.Id && s.Role == req.Role)) error = "Вы уже подписали";
                else if (string.IsNullOrEmpty(item.Cms)) error = "Нет подписи";

                if (error is null)
                {
                    var v = await eds.VerifyAsync(item.Cms!, c!.DataText, ctx.RequestAborted, purpose: "sign");
                    if (!v.Valid) error = v.Error ?? "Подпись не прошла проверку";
                    else if (v.Iin != me.Iin) error = "Подпись сделана чужим ключом - нужен ваш ключ ЭЦП";
                    // Суперадмин может подписать за директора и личным ключом (решение владельца)
                    else if (req.Role == SignerRole.Director && v.Bin is null && !me.IsSuperAdmin())
                        error = "Директор подписывает ключом юридического лица (с БИН)";
                    else if (req.Role == SignerRole.Director && !string.IsNullOrEmpty(orgBin) && v.Bin != orgBin)
                        error = "Ключ юрлица другой организации";
                    else
                    {
                        db.CertificateSignatures.Add(new CertificateSignature
                        {
                            CertificateId = c.Id,
                            SignerUserId = me.Id,
                            Role = req.Role,
                            SignerName = v.FullName ?? me.FullName,
                            SignerIin = v.Iin!,
                            SignerBin = v.Bin,
                            SignerOrg = v.OrganizationName,
                            Cms = item.Cms!,
                            SignedAt = v.SignedAt ?? DateTimeOffset.UtcNow,
                            HasTimestamp = v.HasTimestamp,
                            CertSerial = v.Serial ?? "",
                            CertNotAfter = v.NotAfter,
                        });
                        Audit.Add(db, ctx, me, req.Role == SignerRole.Director ? "certificate.signed_director" : "certificate.signed_teacher",
                            "certificate", c.Number, c.FullName);
                        await db.SaveChangesAsync();
                        // перечитать подписи и проверить, все ли собраны
                        await db.Entry(c).Collection(x => x.Signatures).LoadAsync();
                        var issued = await CertificateService.TryIssueAsync(db, ctx, me, c);
                        await db.SaveChangesAsync();
                        results.Add(new { item.CertificateId, ok = true, issued, c.Number });
                        continue;
                    }
                }
                results.Add(new { item.CertificateId, ok = false, error });
            }
            return Results.Ok(results);
        }).RequireRateLimiting("sign");

        // ================= Публичная проверка =================

        // Какие бывают номера - подсказка на странице проверки (примеры по курсам)
        app.MapGet("/api/verify/formats", async (AppDbContext db) =>
        {
            var list = await db.Certificates.AsNoTracking()
                .Where(c => c.HasPrintedNumber && c.Status != CertificateStatus.Draft)
                .Select(c => new { c.Number, c.CourseTitle, c.StartDate })
                .ToListAsync();
            var groups = list
                .Select(c => new { c.Number, c.CourseTitle, c.StartDate, Prefix = PrefixOf(c.Number) })
                .GroupBy(c => c.Prefix)
                .Select(g => new
                {
                    prefix = g.Key,
                    example = g.OrderBy(x => x.Number).First().Number,
                    course = g.GroupBy(x => x.CourseTitle).OrderByDescending(x => x.Count()).First().Key,
                    yearFrom = g.Min(x => x.StartDate)?.Year,
                    yearTo = g.Max(x => x.StartDate)?.Year,
                    count = g.Count(),
                })
                .OrderByDescending(x => x.yearTo)
                .ToList();
            var withoutNumber = await db.Certificates.AsNoTracking()
                .Where(c => !c.HasPrintedNumber && c.Status != CertificateStatus.Draft)
                .Select(c => c.StartDate).ToListAsync();
            return Results.Ok(new
            {
                formats = groups,
                withoutNumber = new
                {
                    count = withoutNumber.Count,
                    yearFrom = withoutNumber.Min()?.Year,
                    yearTo = withoutNumber.Max()?.Year,
                },
            });
        });

        // Старые сертификаты без номера - проверка по полному ФИО (точное совпадение)
        app.MapGet("/api/verify/by-name", async (string? fullName, AppDbContext db) =>
        {
            var key = CertificateService.NameKey(fullName ?? "");
            if (key.Split(' ').Length < 2) return AuthEndpoints.Bad("Введите фамилию и имя полностью, как в сертификате");
            var list = await db.Certificates.AsNoTracking()
                .Where(c => !c.HasPrintedNumber && c.Status != CertificateStatus.Draft && c.NameKey == key)
                .OrderBy(c => c.StartDate).ToListAsync();
            return Results.Ok(list.Select(c => new
            {
                status = c.Status.ToString(),
                c.FullName,
                c.CourseTitle,
                c.Hours,
                c.StartDate,
                c.EndDate,
                c.IssueDate,
                c.RevokedAt,
                c.RevokeReason,
            }));
        }).RequireRateLimiting("verify");

        app.MapGet("/api/verify/{number}", async (string number, AppDbContext db, EdsClient eds, HttpContext ctx) =>
        {
            var c = await FindByNumberAsync(db, number);
            if (c is null || c.Status == CertificateStatus.Draft)
                return Results.Json(new { error = "Сертификат с таким номером не найден" }, statusCode: 404);

            var signatures = new List<object>();
            foreach (var s in c.Signatures.OrderBy(s => s.Role).ThenBy(s => s.SignedAt))
            {
                var v = await eds.VerifyAsync(s.Cms, c.DataText, ctx.RequestAborted, purpose: "recheck");
                signatures.Add(new
                {
                    role = s.Role.ToString(),
                    s.SignerName,
                    s.SignerOrg,
                    s.SignerBin,
                    s.SignedAt,
                    s.HasTimestamp,
                    valid = v.Valid && v.Iin == s.SignerIin,
                });
            }

            // ИИН и почта не показываются
            return Results.Ok(new
            {
                c.Number,
                c.HasPrintedNumber,
                status = c.Status.ToString(),
                c.FullName,
                c.CourseTitle,
                c.CourseIndex,
                c.Hours,
                c.StartDate,
                c.EndDate,
                c.Language,
                c.IssuedAt,
                c.IssueDate,
                c.RevokedAt,
                c.RevokeReason,
                signatures,
            });
        }).RequireRateLimiting("verify");

        // ================= Мои сертификаты и PDF =================

        app.MapGet("/api/me/certificates", async (AppDbContext db, HttpContext ctx) =>
        {
            var me = await ctx.CurrentUserAsync(db);
            if (me is null) return Results.Unauthorized();
            var list = await db.Certificates.AsNoTracking().Include(c => c.Signatures)
                .Where(c => c.UserId == me.Id).OrderByDescending(c => c.CreatedAt).ToListAsync();
            return Results.Ok(list.Select(CertDto));
        }).RequireAuthorization();

        app.MapGet("/api/certificates/{id:guid}/pdf", async (Guid id, AppDbContext db, HttpContext ctx) =>
        {
            var me = await ctx.CurrentUserAsync(db);
            if (me is null) return Results.Unauthorized();
            var c = await db.Certificates.AsNoTracking().Include(x => x.Signatures).FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            if (c.UserId != me.Id && !(me.IsManager() && ctx.User.ViaEds())) return Results.NotFound();
            if (c.Status != CertificateStatus.Valid) return AuthEndpoints.Bad("PDF доступен только для действительного сертификата");
            var course = c.CourseId is null ? null
                : await db.Courses.Where(x => x.Id == c.CourseId).Select(x => new { x.PartnerLogo, x.TitleEn }).FirstOrDefaultAsync();
            var pdf = CertificatePdf.Generate(c, c.Signatures, course?.PartnerLogo, course?.TitleEn);
            return Results.File(pdf, "application/pdf", $"{c.Number}.pdf");
        }).RequireAuthorization();

        // Образец PDF с выдуманными данными - посмотреть макет на любом языке
        app.MapGet("/api/certificates/sample.pdf", (string? lang) =>
        {
            var language = lang is "kk" or "en" ? lang : "ru";
            var c = new Certificate
            {
                Number = "DEG-2027-0001-0017",
                FullName = language == "en" ? "Aigerim Akhmetova" : "Ахметова Айгерим Сериковна",
                CourseTitle = language switch
                {
                    "kk" => "Педагог жұмысындағы цифрлық құралдар",
                    "en" => "Digital tools in teaching",
                    _ => "Цифровые инструменты в работе педагога",
                },
                CourseIndex = "DEG-2027-0001",
                Hours = 72,
                StartDate = new DateOnly(2027, 2, 3),
                EndDate = new DateOnly(2027, 3, 14),
                Language = language,
                Status = CertificateStatus.Valid,
                IssuedAt = new DateTimeOffset(2027, 3, 15, 10, 0, 0, TimeSpan.FromHours(5)),
            };
            var sigs = new List<CertificateSignature>
            {
                new() { Role = SignerRole.Teacher, SignerName = "Иванов Алексей Петрович", SignerIin = "000000000000", Cms = "", CertSerial = "", SignedAt = c.IssuedAt.Value.AddDays(-1) },
                new() { Role = SignerRole.Teacher, SignerName = "Сапарова Динара Каировна", SignerIin = "000000000000", Cms = "", CertSerial = "", SignedAt = c.IssuedAt.Value.AddDays(-1) },
                new() { Role = SignerRole.Director, SignerName = "Генеральный директор (образец)", SignerIin = "000000000000", SignerBin = "000000000000", Cms = "", CertSerial = "", SignedAt = c.IssuedAt.Value },
            };
            return Results.File(CertificatePdf.Generate(c, sigs), "application/pdf", $"obrazec-{language}.pdf");
        }).RequireRateLimiting("verify");

        // ================= Админ =================

        var admin = app.MapGroup("/api/admin/certificates").RequireAuthorization()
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

        admin.MapGet("", async (string? status, string? q, Guid? courseId, AppDbContext db) =>
        {
            var query = db.Certificates.AsNoTracking().Include(c => c.Signatures).AsQueryable();
            if (Enum.TryParse<CertificateStatus>(status, out var st)) query = query.Where(c => c.Status == st);
            if (courseId is not null) query = query.Where(c => c.CourseId == courseId);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var s = q.Trim().ToLower();
                query = query.Where(c => c.FullName.ToLower().Contains(s) || c.Number.ToLower().Contains(s) || c.CourseTitle.ToLower().Contains(s));
            }
            var list = await query.OrderByDescending(c => c.CreatedAt).Take(1000).ToListAsync();

            // для черновиков - кого ещё ждём
            var teacherNames = await db.CourseTeachers.AsNoTracking().Include(t => t.User)
                .Select(t => new { t.CourseId, t.UserId, t.User!.FullName }).ToListAsync();
            return Results.Ok(list.Select(c => new
            {
                cert = CertDto(c),
                waitingFor = c.Status != CertificateStatus.Draft
                    ? new List<string>()
                    : teacherNames.Where(t => t.CourseId == c.CourseId
                            && !c.Signatures.Any(s => s.SignerUserId == t.UserId && s.Role == SignerRole.Teacher))
                        .Select(t => t.FullName)
                        .Concat(c.Signatures.Any(s => s.Role == SignerRole.Director) ? Array.Empty<string>() : new[] { "Генеральный директор" })
                        .ToList(),
            }));
        });

        admin.MapPost("/{id:guid}/revoke", async (Guid id, RevokeRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var adminUser = (User)ctx.Items["admin"]!;
            var c = await db.Certificates.FindAsync(id);
            if (c is null) return Results.NotFound();
            if (c.Status == CertificateStatus.Revoked) return AuthEndpoints.Bad("Уже отозван");
            if (c.Status == CertificateStatus.Draft) return AuthEndpoints.Bad("Черновик нельзя отозвать - смените статус слушателя");
            var reason = req.Reason?.Trim();
            if (string.IsNullOrEmpty(reason)) return AuthEndpoints.Bad("Укажите причину отзыва");
            c.Status = CertificateStatus.Revoked;
            c.RevokedAt = DateTimeOffset.UtcNow;
            c.RevokeReason = reason;
            Audit.Add(db, ctx, adminUser, "certificate.revoked", "certificate", c.Number, reason);
            await db.SaveChangesAsync();
            return Results.Ok();
        });

        // Исторические сертификаты (выданы до запуска системы) - без ЭЦП
        admin.MapPost("/historical", async (HistoricalRequest req, AppDbContext db, HttpContext ctx) =>
        {
            var adminUser = (User)ctx.Items["admin"]!;
            var items = req.Items ?? [];
            if (items.Count == 0) return AuthEndpoints.Bad("Нет данных");
            var errors = new List<string>();
            var numbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var line = $"Строка {i + 1}";
                // Номер может отсутствовать (старые сертификаты) - тогда проверка только по ФИО
                if (!string.IsNullOrWhiteSpace(it.Number) && !numbers.Add(it.Number.Trim())) errors.Add($"{line}: номер повторяется");
                if (string.IsNullOrWhiteSpace(it.FullName)) errors.Add($"{line}: нет ФИО");
                if (string.IsNullOrWhiteSpace(it.CourseTitle)) errors.Add($"{line}: нет названия курса");
                if (it.Language is not null && it.Language is not ("kk" or "ru" or "en")) errors.Add($"{line}: язык должен быть kk, ru или en");
            }
            var existing = await db.Certificates.Where(c => numbers.Contains(c.Number)).Select(c => c.Number).ToListAsync();
            errors.AddRange(existing.Select(n => $"Номер {n} уже есть в реестре"));
            if (errors.Count > 0) return Results.BadRequest(new { error = string.Join("; ", errors.Take(20)) });

            foreach (var it in items)
            {
                var printed = !string.IsNullOrWhiteSpace(it.Number);
                var c = new Certificate
                {
                    Number = printed ? it.Number!.Trim() : $"БН-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}",
                    HasPrintedNumber = printed,
                    NameKey = CertificateService.NameKey(it.FullName!),
                    FullName = it.FullName!.Trim(),
                    CourseTitle = it.CourseTitle!.Trim(),
                    Hours = it.Hours,
                    StartDate = it.StartDate,
                    EndDate = it.EndDate,
                    IssueDate = it.IssueDate,
                    Language = it.Language ?? "ru",
                    Status = CertificateStatus.Historical,
                };
                db.Certificates.Add(c);
            }
            Audit.Add(db, ctx, adminUser, "certificate.historical_imported", details: $"{items.Count} шт.");
            await db.SaveChangesAsync();
            return Results.Ok(new { imported = items.Count });
        });
    }

    /// <summary>«DTE-021» → «DTE»; «DEG-2027-0001-0017» → «DEG».</summary>
    private static string PrefixOf(string number)
    {
        var i = number.IndexOf('-');
        return i > 0 ? number[..i] : number;
    }

    private static readonly System.Text.RegularExpressions.Regex ShortCode = new(@"^([A-ZА-Я]+)-?0*(\d+)$");

    /// <summary>
    /// Поиск по номеру без строгости: регистр, пробелы, дефис и ведущие нули не важны
    /// (dte21, DTE-021, DTE 0021 - один и тот же номер).
    /// </summary>
    private static async Task<Certificate?> FindByNumberAsync(AppDbContext db, string raw)
    {
        var number = System.Text.RegularExpressions.Regex.Replace(raw.Trim().ToUpperInvariant(), @"\s+", "");
        var exact = await db.Certificates.AsNoTracking().Include(x => x.Signatures)
            .FirstOrDefaultAsync(x => x.Number.ToUpper() == number);
        if (exact is not null) return exact;

        var m = ShortCode.Match(number);
        if (!m.Success) return null;
        var prefix = m.Groups[1].Value + "-";
        var value = long.Parse(m.Groups[2].Value);
        var candidates = await db.Certificates.AsNoTracking().Include(x => x.Signatures)
            .Where(x => x.HasPrintedNumber && x.Number.ToUpper().StartsWith(prefix)).ToListAsync();
        var hits = candidates.Where(x =>
        {
            var mm = ShortCode.Match(x.Number.ToUpperInvariant());
            return mm.Success && mm.Groups[1].Value + "-" == prefix && long.TryParse(mm.Groups[2].Value, out var v) && v == value;
        }).ToList();
        return hits.Count == 1 ? hits[0] : null;
    }

    private static async Task<bool> CanSign(AppDbContext db, User me, SignerRole role, Guid? courseId) => role switch
    {
        SignerRole.Director => me.IsDirector,
        SignerRole.Teacher => me.TeacherStatus == TeacherStatus.Approved && courseId is not null
            && await db.CourseTeachers.AnyAsync(t => t.CourseId == courseId && t.UserId == me.Id),
        _ => false,
    };
}

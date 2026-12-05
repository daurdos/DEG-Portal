using System.Text.Encodings.Web;
using System.Text.Json;
using DegPortal.Api.Auth;
using DegPortal.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DegPortal.Api.Certificates;

/// <summary>
/// Жизненный цикл сертификата:
/// слушатель «завершил» → черновик с номером → подписи всех преподавателей курса и директора → «действителен».
/// </summary>
public static class CertificateService
{
    private static readonly JsonSerializerOptions DataJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // кириллица без \\u-кодов - текст читаем глазами
        WriteIndented = false,
    };

    /// <summary>ФИО для поиска: строчные, ё→е, одинарные пробелы.</summary>
    public static string NameKey(string fullName) =>
        System.Text.RegularExpressions.Regex.Replace(fullName.Trim().ToLowerInvariant().Replace('ё', 'е'), @"\s+", " ");

    /// <summary>Текст, который подписывают ЭЦП. Меняется, только пока нет ни одной подписи.</summary>
    public static string BuildDataText(Certificate c) => JsonSerializer.Serialize(new
    {
        type = "DEG-certificate",
        issuer = "Digital Experts Group",
        number = c.Number,
        fullName = c.FullName,
        course = c.CourseTitle,
        courseIndex = c.CourseIndex,
        hours = c.Hours,
        startDate = c.StartDate?.ToString("yyyy-MM-dd"),
        endDate = c.EndDate?.ToString("yyyy-MM-dd"),
        language = c.Language,
        verifyUrl = $"https://portal.digitalexgroup.kz/verify/{c.Number}",
    }, DataJson);

    /// <summary>
    /// Привести сертификат в соответствие со статусом записи. Вызывать до SaveChanges.
    /// enrollment должен быть загружен вместе с Course и User.
    /// </summary>
    public static async Task SyncForEnrollmentAsync(AppDbContext db, HttpContext ctx, User actor, Enrollment en)
    {
        var cert = await db.Certificates.Include(c => c.Signatures).FirstOrDefaultAsync(c => c.EnrollmentId == en.Id);

        if (en.Status == EnrollmentStatus.Completed)
        {
            if (cert is not null) return;
            var course = en.Course!;
            var prefix = course.Index + "-";
            var numbers = await db.Certificates.Where(c => c.CourseId == course.Id).Select(c => c.Number).ToListAsync();
            numbers.AddRange(db.Certificates.Local.Where(c => c.CourseId == course.Id).Select(c => c.Number));
            var next = numbers.Select(n => n.StartsWith(prefix) && int.TryParse(n[prefix.Length..], out var x) ? x : 0)
                .DefaultIfEmpty(0).Max() + 1;

            cert = new Certificate
            {
                Number = $"{prefix}{next:D4}",
                EnrollmentId = en.Id,
                CourseId = course.Id,
                UserId = en.UserId,
                FullName = en.User!.FullName,
                CourseTitle = course.Title,
                CourseIndex = course.Index,
                Hours = course.Hours,
                StartDate = course.StartDate,
                EndDate = course.EndDate,
                Language = course.Language,
                Status = CertificateStatus.Draft,
            };
            cert.DataText = BuildDataText(cert);
            cert.NameKey = NameKey(cert.FullName);
            db.Certificates.Add(cert);
            Audit.Add(db, ctx, actor, "certificate.prepared", "certificate", cert.Number, cert.FullName);
        }
        else if (cert is { Status: CertificateStatus.Draft } && cert.Signatures.Count == 0)
        {
            // Итог отменили до первой подписи - черновик больше не нужен
            db.Certificates.Remove(cert);
            Audit.Add(db, ctx, actor, "certificate.draft_removed", "certificate", cert.Number, cert.FullName);
        }
    }

    /// <summary>ФИО поменяли - обновить черновики, которые ещё никто не подписал.</summary>
    public static async Task UpdateUnsignedNamesAsync(AppDbContext db, Guid userId, string fullName)
    {
        var drafts = await db.Certificates.Include(c => c.Signatures)
            .Where(c => c.UserId == userId && c.Status == CertificateStatus.Draft).ToListAsync();
        foreach (var c in drafts.Where(c => c.Signatures.Count == 0))
        {
            c.FullName = fullName;
            c.NameKey = NameKey(fullName);
            c.DataText = BuildDataText(c);
        }
    }

    /// <summary>Какие подписи ещё нужны. Преподаватели - текущий состав курса.</summary>
    public static async Task<(List<Guid> missingTeachers, bool missingDirector)> MissingAsync(AppDbContext db, Certificate c)
    {
        var teacherIds = c.CourseId is null
            ? new List<Guid>()
            : await db.CourseTeachers.Where(t => t.CourseId == c.CourseId).Select(t => t.UserId).ToListAsync();
        var signedTeachers = c.Signatures.Where(s => s.Role == SignerRole.Teacher).Select(s => s.SignerUserId).ToHashSet();
        var missingTeachers = teacherIds.Where(id => !signedTeachers.Contains(id)).ToList();
        var missingDirector = c.Signatures.All(s => s.Role != SignerRole.Director);
        return (missingTeachers, missingDirector);
    }

    /// <summary>Если собраны все подписи - сертификат становится действительным.</summary>
    public static async Task<bool> TryIssueAsync(AppDbContext db, HttpContext ctx, User? actor, Certificate c)
    {
        if (c.Status != CertificateStatus.Draft) return false;
        var (missingTeachers, missingDirector) = await MissingAsync(db, c);
        if (missingTeachers.Count > 0 || missingDirector) return false;

        c.Status = CertificateStatus.Valid;
        c.IssuedAt = DateTimeOffset.UtcNow;
        Audit.Add(db, ctx, actor, "certificate.issued", "certificate", c.Number, c.FullName);
        return true;
    }
}

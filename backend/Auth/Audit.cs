using DegPortal.Api.Data;

namespace DegPortal.Api.Auth;

/// <summary>Запись в журнал действий. Сохраняется вместе с остальными изменениями (SaveChanges).</summary>
public static class Audit
{
    public static void Add(AppDbContext db, HttpContext ctx, User? actor, string action,
        string? targetType = null, string? targetId = null, string? details = null)
    {
        db.AuditLog.Add(new AuditEntry
        {
            ActorId = actor?.Id,
            ActorName = actor?.FullName,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Details = details,
            Ip = ctx.Connection.RemoteIpAddress?.ToString(),
        });
    }
}

namespace DegPortal.Api.Data;

public enum TeacherStatus
{
    None = 0,
    Pending = 1,
    Approved = 2,
    Rejected = 3,
}

/// <summary>
/// Пользователь портала.
/// Слушатель входит по почте и паролю (Email + PasswordHash).
/// Сотрудник/преподаватель/директор/админ входит по ЭЦП (Iin из сертификата).
/// У одного человека могут быть оба способа входа.
/// </summary>
public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string FullName { get; set; }

    public string? Email { get; set; }
    public string? PasswordHash { get; set; }
    /// <summary>Пароль выдан админом — при входе обязан сменить.</summary>
    public bool MustChangePassword { get; set; }

    public string? Iin { get; set; }
    public string? Bin { get; set; }
    public string? OrganizationName { get; set; }

    public bool IsAdmin { get; set; }
    public bool IsDirector { get; set; }
    public TeacherStatus TeacherStatus { get; set; } = TeacherStatus.None;

    public DateTimeOffset? PdConsentAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }
}

/// <summary>Одноразовая строка для входа по ЭЦП (живёт 2 минуты).</summary>
public class AuthChallenge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Nonce { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public bool Used { get; set; }
}

/// <summary>Журнал действий: кто, когда, что сделал.</summary>
public class AuditEntry
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ActorId { get; set; }
    public string? ActorName { get; set; }
    public required string Action { get; set; }
    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public string? Details { get; set; }
    public string? Ip { get; set; }
}

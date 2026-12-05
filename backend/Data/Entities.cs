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

/// <summary>Курс. Индекс DEG-ГГГГ-NNNN ставится автоматически при создании.</summary>
public class Course
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Index { get; set; }
    public required string Title { get; set; }
    /// <summary>Язык курса (и сертификата): kk, ru, en.</summary>
    public string Language { get; set; } = "ru";
    public int Hours { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public decimal? Price { get; set; }
    public string Description { get; set; } = "";
    public string Syllabus { get; set; } = "";
    public string Plan { get; set; } = "";
    public string Schedule { get; set; } = "";
    public bool IsPublished { get; set; }
    public bool EnrollmentOpen { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<CourseTeacher> Teachers { get; set; } = [];
    public List<Enrollment> Enrollments { get; set; } = [];
}

public class CourseTeacher
{
    public Guid CourseId { get; set; }
    public Course? Course { get; set; }
    public Guid UserId { get; set; }
    public User? User { get; set; }
}

public enum EnrollmentStatus
{
    Applied = 0,      // записался, ждёт зачисления
    Enrolled = 1,     // зачислен
    Completed = 2,    // завершил
    NotCompleted = 3, // не завершил
    Rejected = 4,     // отклонён
}

/// <summary>Запись слушателя на курс.</summary>
public class Enrollment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CourseId { get; set; }
    public Course? Course { get; set; }
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Applied;
    public bool IsPaid { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset StatusChangedAt { get; set; } = DateTimeOffset.UtcNow;
}

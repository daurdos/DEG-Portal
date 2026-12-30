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
    /// <summary>Пароль выдан админом - при входе обязан сменить.</summary>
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
    /// <summary>Логотип партнёра на сертификатах курса: имя файла из Certificates/Logos (например, ruse). null - только DEG.</summary>
    public string? PartnerLogo { get; set; }
    /// <summary>Название на английском - для двуязычного сертификата совместного курса.</summary>
    public string? TitleEn { get; set; }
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

public enum CertificateStatus
{
    Draft = 0,      // подготовлен, собираются подписи
    Valid = 1,      // все подписи есть - действителен
    Revoked = 2,    // отозван
    Historical = 3, // выдан до запуска системы, без ЭЦП
}

/// <summary>
/// Сертификат. Данные курса и ФИО копируются в момент подготовки, чтобы
/// подписанный документ не менялся, если потом поменяют курс или профиль.
/// DataText - ровно тот текст, который подписывают преподаватели и директор.
/// </summary>
public class Certificate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Number { get; set; }
    public Guid? EnrollmentId { get; set; }
    public Guid? CourseId { get; set; }
    public Guid? UserId { get; set; }
    public required string FullName { get; set; }
    public required string CourseTitle { get; set; }
    public string? CourseIndex { get; set; }
    public int Hours { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string Language { get; set; } = "ru";
    public CertificateStatus Status { get; set; }
    public string DataText { get; set; } = "";
    /// <summary>Номер напечатан на сертификате. false - старый сертификат без номера (номер внутренний, проверка по ФИО).</summary>
    public bool HasPrintedNumber { get; set; } = true;
    /// <summary>ФИО для поиска: строчные буквы, ё→е, одинарные пробелы.</summary>
    public string? NameKey { get; set; }
    /// <summary>Дата выдачи для исторических сертификатов.</summary>
    public DateOnly? IssueDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? IssuedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokeReason { get; set; }

    public List<CertificateSignature> Signatures { get; set; } = [];
}

public enum SignerRole
{
    Teacher = 0,
    Director = 1,
}

public class CertificateSignature
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CertificateId { get; set; }
    public Certificate? Certificate { get; set; }
    public Guid SignerUserId { get; set; }
    public SignerRole Role { get; set; }
    public required string SignerName { get; set; }
    public required string SignerIin { get; set; }
    public string? SignerBin { get; set; }
    public string? SignerOrg { get; set; }
    public required string Cms { get; set; }
    public DateTimeOffset SignedAt { get; set; }
    public bool HasTimestamp { get; set; }
    public required string CertSerial { get; set; }
    public DateTimeOffset? CertNotAfter { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

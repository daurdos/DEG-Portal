using Microsoft.EntityFrameworkCore;

namespace DegPortal.Api.Data;

/// <summary>
/// База портала. Схема создаётся SQL-миграциями из Data/Sql (см. Migrator),
/// здесь — только отображение таблиц на классы. Имена таблиц и колонок
/// в SQL пишутся в кавычках ровно как здесь.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<AuthChallenge> AuthChallenges => Set<AuthChallenge>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseTeacher> CourseTeachers => Set<CourseTeacher>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Certificate> Certificates => Set<Certificate>();
    public DbSet<CertificateSignature> CertificateSignatures => Set<CertificateSignature>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.Iin).IsUnique();
        });

        b.Entity<AuthChallenge>(e =>
        {
            e.ToTable("AuthChallenges");
            e.HasIndex(x => x.Nonce).IsUnique();
        });

        b.Entity<AuditEntry>(e =>
        {
            e.ToTable("AuditLog");
            e.Property(x => x.Id).UseIdentityAlwaysColumn();
        });

        b.Entity<Course>(e =>
        {
            e.ToTable("Courses");
            e.HasIndex(x => x.Index).IsUnique();
            e.Property(x => x.Price).HasPrecision(12, 2);
        });

        b.Entity<CourseTeacher>(e =>
        {
            e.ToTable("CourseTeachers");
            e.HasKey(x => new { x.CourseId, x.UserId });
            e.HasOne(x => x.Course).WithMany(c => c.Teachers).HasForeignKey(x => x.CourseId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<Enrollment>(e =>
        {
            e.ToTable("Enrollments");
            e.HasIndex(x => new { x.CourseId, x.UserId }).IsUnique();
            e.HasOne(x => x.Course).WithMany(c => c.Enrollments).HasForeignKey(x => x.CourseId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<Certificate>(e =>
        {
            e.ToTable("Certificates");
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.EnrollmentId).IsUnique();
        });

        b.Entity<CertificateSignature>(e =>
        {
            e.ToTable("CertificateSignatures");
            e.HasOne(x => x.Certificate).WithMany(c => c.Signatures).HasForeignKey(x => x.CertificateId);
            e.HasIndex(x => new { x.CertificateId, x.SignerUserId, x.Role }).IsUnique();
        });
    }
}

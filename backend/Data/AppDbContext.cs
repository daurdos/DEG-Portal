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
    }
}

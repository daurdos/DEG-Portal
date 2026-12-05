using Microsoft.EntityFrameworkCore;

namespace DegPortal.Api.Data;

/// <summary>
/// База портала. Таблицы (пользователи, курсы, сертификаты, подписи, журнал)
/// добавляются на шагах 2–4.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
}

using System.Reflection;
using Npgsql;

namespace DegPortal.Api.Data;

/// <summary>
/// Простые SQL-миграции: файлы Data/Sql/NNN_*.sql (встроены в сборку)
/// применяются по порядку один раз; применённые пишутся в "__Migrations".
/// Каждый файл — в своей транзакции; одновременный запуск защищён advisory lock.
/// </summary>
public static class Migrator
{
    public static async Task RunAsync(string connectionString, ILogger log, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await OpenWithRetryAsync(conn, log, ct);

        await Exec(conn, null, "SELECT pg_advisory_lock(727001)", ct);
        try
        {
            await Exec(conn, null, """
                CREATE TABLE IF NOT EXISTS "__Migrations" (
                    "Name" text PRIMARY KEY,
                    "AppliedAt" timestamptz NOT NULL DEFAULT now()
                )
                """, ct);

            var applied = new HashSet<string>();
            await using (var cmd = new NpgsqlCommand("""SELECT "Name" FROM "__Migrations" """, conn))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct)) applied.Add(r.GetString(0));

            var asm = Assembly.GetExecutingAssembly();
            var scripts = asm.GetManifestResourceNames()
                .Where(n => n.Contains(".Data.Sql.") && n.EndsWith(".sql"))
                .Select(n => (Resource: n, Name: n[(n.IndexOf(".Data.Sql.", StringComparison.Ordinal) + 10)..]))
                .OrderBy(x => x.Name, StringComparer.Ordinal)
                .ToList();

            foreach (var (resource, name) in scripts)
            {
                if (applied.Contains(name)) continue;
                using var reader = new StreamReader(asm.GetManifestResourceStream(resource)!);
                var sql = await reader.ReadToEndAsync(ct);

                await using var tx = await conn.BeginTransactionAsync(ct);
                await Exec(conn, tx, sql, ct);
                await using (var ins = new NpgsqlCommand("""INSERT INTO "__Migrations" ("Name") VALUES (@n)""", conn, tx))
                {
                    ins.Parameters.AddWithValue("n", name);
                    await ins.ExecuteNonQueryAsync(ct);
                }
                await tx.CommitAsync(ct);
                log.LogInformation("Migration applied: {Name}", name);
            }
        }
        finally
        {
            await Exec(conn, null, "SELECT pg_advisory_unlock(727001)", ct);
        }
    }

    private static async Task OpenWithRetryAsync(NpgsqlConnection conn, ILogger log, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { await conn.OpenAsync(ct); return; }
            catch (Exception ex) when (attempt < 30 && ex is NpgsqlException or System.Net.Sockets.SocketException)
            {
                log.LogWarning("Database not ready (attempt {Attempt}): {Message}", attempt, ex.Message);
                await Task.Delay(2000, ct);
            }
        }
    }

    private static async Task Exec(NpgsqlConnection conn, NpgsqlTransaction? tx, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

using System.Reflection;
using Dapper;

namespace DataAccess;

/// <summary>
/// Applies the numbered .sql files in Migrations/ in order, once each, recording what ran.
/// Safe to call on every start.
/// </summary>
public sealed class DatabaseInitializer(Database database)
{
    private const string MigrationPrefix = "DataAccess.Migrations.";

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken);

        await connection.ExecuteAsync(
            """
            create table if not exists schema_migrations (
                id         text        primary key,
                applied_at timestamptz not null default now()
            );
            """);

        var applied = (await connection.QueryAsync<string>("select id from schema_migrations"))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (id, sql) in LoadMigrations())
        {
            if (applied.Contains(id))
            {
                continue;
            }

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await connection.ExecuteAsync(sql, transaction: transaction);
            await connection.ExecuteAsync(
                "insert into schema_migrations (id) values (@id)",
                new { id },
                transaction);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private static IEnumerable<(string Id, string Sql)> LoadMigrations()
    {
        var assembly = Assembly.GetExecutingAssembly();

        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(MigrationPrefix, StringComparison.Ordinal)
                           && name.EndsWith(".sql", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .Select(name =>
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                using var reader = new StreamReader(stream);
                return (Id: name[MigrationPrefix.Length..], Sql: reader.ReadToEnd());
            })
            .ToList();
    }
}

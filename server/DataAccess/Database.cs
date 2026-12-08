using Npgsql;

namespace DataAccess;

/// <summary>
/// Hands out connections to the game database. Npgsql pools underneath, so opening one per
/// hub action is cheap.
/// </summary>
public sealed class Database(NpgsqlDataSource dataSource)
{
    public ValueTask<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken = default) =>
        dataSource.OpenConnectionAsync(cancellationToken);
}

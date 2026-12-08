using DataAccess;

namespace API;

/// <summary>
/// Rooms outlive their players now that state is in Postgres, so something has to sweep up the
/// ones nobody came back to.
/// </summary>
public sealed class StaleRoomCleanup(
    Database database,
    GameRepository repository,
    ILogger<StaleRoomCleanup> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan KeepFor = TimeSpan.FromHours(12);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            try
            {
                await using var connection = await database.OpenAsync(stoppingToken);
                var removed = await repository.DeleteStaleRoomsAsync(connection, KeepFor);

                if (removed > 0)
                {
                    logger.LogInformation("Cleaned up {Count} abandoned room(s).", removed);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception e)
            {
                // A failed sweep is not worth taking the server down for; try again next tick.
                logger.LogWarning(e, "Stale room cleanup failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

using System.Threading.Channels;
using API.Hubs;
using DataAccess.Games.Prompter;
using Microsoft.AspNetCore.SignalR;

namespace API.Games.Prompter.Generation;

/// <summary>
/// Runs the slow part of Prompter — the writer and the illustrator — off the hub call and outside
/// any room lock, then lands the result in a short transaction of its own and broadcasts it.
///
/// Jobs live in memory. If the server restarts mid-generation the job is gone, and the entry is
/// settled as failed (with a free retry) the next time its room loads — see
/// <see cref="PrompterGameService.GenerationGiveUp"/>.
/// </summary>
public sealed class PrompterGenerationWorker(
    IServiceProvider services,
    IHubContext<PrompterHub> hub,
    IIdeaWriter writer,
    IFightWriter fightWriter,
    IIllustrator illustrator,
    ILogger<PrompterGenerationWorker> logger) : BackgroundService, IPrompterGenerationQueue
{
    /// <summary>How many generations run at once across all rooms.</summary>
    private const int Parallelism = 8;

    /// <summary>Writer and illustrator together. Well inside the give-up window.</summary>
    private static readonly TimeSpan JobTimeout = TimeSpan.FromMinutes(3);

    private readonly Channel<GenerationJob> _jobs = Channel.CreateUnbounded<GenerationJob>();

    public void Enqueue(GenerationJob job) => _jobs.Writer.TryWrite(job);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Parallel.ForEachAsync(
            _jobs.Reader.ReadAllAsync(stoppingToken),
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = stoppingToken },
            async (job, token) =>
            {
                try
                {
                    await RunAsync(job, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    // Shutting down; the give-up rule settles the entry later.
                }
                catch (Exception e)
                {
                    // One bad job must never stop the loop for everyone else.
                    logger.LogError(e, "Generation job {Target} {Id}/{Generation} crashed.", job.Target, job.Id, job.Generation);
                }
            });

    private async Task RunAsync(GenerationJob job, CancellationToken stoppingToken)
    {
        // Resolved here rather than injected: the game service depends on this queue.
        var game = services.GetRequiredService<PrompterGameService>();

        if (job.Target == GenerationTarget.Fight)
        {
            await RunFightAsync(game, job, stoppingToken);
            return;
        }

        // Also waits for the transaction that queued the job to commit, since it takes the room lock.
        var request = await game.BeginGenerationAsync(job);
        if (request is null)
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(JobTimeout);

        var outcome = await GenerateAsync(request, timeout.Token, stoppingToken);

        var result = await game.CompleteGenerationAsync(job, outcome);
        if (result.Ok)
        {
            await RoomHubBase.BroadcastAsync(hub.Clients, result.Room!, PrompterStateMapper.For);
        }
    }

    private async Task RunFightAsync(PrompterGameService game, GenerationJob job, CancellationToken stoppingToken)
    {
        var request = await game.BeginFightAsync(job);
        if (request is null)
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(JobTimeout);

        FightOutcome outcome;
        try
        {
            var fight = await fightWriter.WriteAsync(request, timeout.Token);

            GeneratedImage? image = null;
            try
            {
                image = await illustrator.DrawAsync(fight.ImagePrompt, timeout.Token);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                // The fight still goes ahead on its story alone.
                FailureMessage(e, "");
            }

            outcome = new FightOutcome(fight, image, null);
        }
        catch (Exception e) when (!stoppingToken.IsCancellationRequested)
        {
            outcome = new FightOutcome(null, null, FailureMessage(e, "The fight could not be written. Try again."));
        }

        var result = await game.CompleteFightAsync(job, outcome);
        if (result.Ok)
        {
            await RoomHubBase.BroadcastAsync(hub.Clients, result.Room!, PrompterStateMapper.For);
        }
    }

    private async Task<GenerationOutcome> GenerateAsync(
        GenerationRequest request,
        CancellationToken token,
        CancellationToken stoppingToken)
    {
        GeneratedIdea? idea = null;
        string imagePrompt;

        if (request.Kind == GenerationKind.Full)
        {
            try
            {
                idea = await writer.WriteAsync(request, token);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                return new GenerationOutcome(null, null, FailureMessage(e, "The idea machine is having a moment. Try again."));
            }

            imagePrompt = idea.ImagePrompt;
        }
        else if (request.ExistingImagePrompt is { } existing)
        {
            imagePrompt = existing;
        }
        else
        {
            return new GenerationOutcome(null, null, "There was nothing to draw. Try again.");
        }

        try
        {
            var image = await illustrator.DrawAsync(imagePrompt, token);
            return new GenerationOutcome(idea, image, null);
        }
        catch (Exception e) when (!stoppingToken.IsCancellationRequested)
        {
            // The idea still stands; only the picture is missing, and it can be retried on its own.
            return new GenerationOutcome(idea, null, FailureMessage(e, "The picture did not come out. Try again."));
        }
    }

    private string FailureMessage(Exception e, string fallback)
    {
        switch (e)
        {
            case GenerationFailedException failed:
                return failed.Message;
            case OperationCanceledException:
                logger.LogWarning("A generation step timed out.");
                return "That took too long. Try again.";
            default:
                logger.LogError(e, "A generation step failed unexpectedly.");
                return fallback;
        }
    }
}

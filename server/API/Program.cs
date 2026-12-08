using System.Text.Json;
using API;
using API.Games.Impostor;
using API.Games.Procent;
using API.Games.Prompter;
using API.Games.Prompter.Generation;
using Anthropic;
using DataAccess;
using DataAccess.Games.Impostor;
using DataAccess.Games.Procent;
using DataAccess.Games.Prompter;
using DataAccess.Rooms;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

const string DevCorsPolicy = "dev-client";

// SignalR needs an explicit origin (not "*") because the client sends credentials.
var allowedOrigins = builder.Configuration.GetSection("AllowedClientOrigins").Get<string[]>()
                     ?? ["http://localhost:5173", "http://127.0.0.1:5173"];

builder.Services.AddCors(options =>
{
    options.AddPolicy(DevCorsPolicy, policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials());
});

builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        // Pin the casing so the TypeScript contracts match what actually goes on the wire.
        options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    });

// Kept out of the repo: `dotnet user-secrets set "ConnectionStrings:GameDb" "..."`,
// or set ConnectionStrings__GameDb in the environment.
var connectionString = builder.Configuration.GetConnectionString("GameDb")
                       ?? throw new InvalidOperationException(
                           "No GameDb connection string. Set it with dotnet user-secrets or the "
                           + "ConnectionStrings__GameDb environment variable.");

builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());
builder.Services.AddSingleton<Database>();
builder.Services.AddSingleton<GameRepository>();
builder.Services.AddSingleton<DatabaseInitializer>();
builder.Services.AddHostedService<StaleRoomCleanup>();

// Shared by every game: rooms, seats, tokens, the host, and the locked-transaction plumbing.
builder.Services.AddSingleton<GameRules>();
builder.Services.AddSingleton<RoomSessionService>();

// One service + one hub per game. Adding a game: see docs/ADDING_A_GAME.md.
builder.Services.AddSingleton<ProcentGameService>();
builder.Services.AddSingleton<ImpostorRepository>();
builder.Services.AddSingleton<ImpostorGameService>();
builder.Services.AddSingleton<PrompterRepository>();
builder.Services.AddSingleton<PrompterGameService>();

// Prompter's AI calls run on a background worker, off the hub call and outside the room lock.
builder.Services.AddSingleton<PrompterGenerationWorker>();
builder.Services.AddSingleton<IPrompterGenerationQueue>(sp => sp.GetRequiredService<PrompterGenerationWorker>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<PrompterGenerationWorker>());

// Prompter:Generator = fake swaps in stand-ins that need no keys and cost nothing — for the smoke
// tests and for trying the game offline. Otherwise the keys, kept out of the repo like the
// connection string: Anthropic:ApiKey (or ANTHROPIC_API_KEY) and Gemini:ApiKey.
if (string.Equals(builder.Configuration["Prompter:Generator"], "fake", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IIdeaWriter, FakeIdeaWriter>();
    builder.Services.AddSingleton<IFightWriter, FakeFightWriter>();
    builder.Services.AddSingleton<IIllustrator, FakeIllustrator>();
}
else
{
    builder.Services.AddSingleton(sp =>
    {
        var key = sp.GetRequiredService<IConfiguration>()["Anthropic:ApiKey"];
        return string.IsNullOrWhiteSpace(key)
            ? new AnthropicClient { Timeout = TimeSpan.FromSeconds(90), MaxRetries = 1 }
            : new AnthropicClient { ApiKey = key, Timeout = TimeSpan.FromSeconds(90), MaxRetries = 1 };
    });
    builder.Services.AddSingleton<IIdeaWriter, ClaudeIdeaWriter>();
    builder.Services.AddSingleton<IFightWriter, ClaudeFightWriter>();
    builder.Services.AddHttpClient<IIllustrator, GeminiIllustrator>(http => http.Timeout = TimeSpan.FromSeconds(90));
}

var app = builder.Build();

// Each game's rules depend on RoomSessionService, which needs to find them by game id — so they
// register themselves here rather than through the container, which would be a cycle.
var gameRules = app.Services.GetRequiredService<GameRules>();
gameRules.Register(app.Services.GetRequiredService<ProcentGameService>());
gameRules.Register(app.Services.GetRequiredService<ImpostorGameService>());
gameRules.Register(app.Services.GetRequiredService<PrompterGameService>());

await app.Services.GetRequiredService<DatabaseInitializer>().MigrateAsync();

app.UseCors(DevCorsPolicy);

app.MapGet("/", () => "QuickProcentGame API");

// The landing page's two questions: what can I play, and which game is this code for?
app.MapGet("/api/games", () => GameCatalog.All);
app.MapGet("/api/rooms/{code}", async (string code, RoomSessionService sessions) =>
    await sessions.LookupAsync(code) is { } summary ? Results.Ok(summary) : Results.NotFound());

app.MapHub<ProcentHub>($"/hubs/{GameCatalog.Procent}");
app.MapHub<ImpostorHub>($"/hubs/{GameCatalog.Impostor}");
app.MapHub<PrompterHub>($"/hubs/{GameCatalog.Prompter}");

// Prompter's pictures. Kept out of the SignalR state, which is re-sent on every action. The id is
// a random GUID only handed to players once the picture is theirs or has been shown, and a
// picture never changes once written, so it can be cached for good.
app.MapGet($"{PrompterStateMapper.ImageRoute}/{{id:guid}}", async (
    Guid id,
    PrompterRepository prompter,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (await prompter.LoadImageAsync(id, cancellationToken) is not { } image)
    {
        return Results.NotFound();
    }

    http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    return Results.File(image.Data, image.MimeType);
});

app.Run();

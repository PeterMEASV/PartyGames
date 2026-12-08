using System.Text.Json;
using API;
using API.Games.Impostor;
using API.Games.Procent;
using DataAccess;
using DataAccess.Games.Impostor;
using DataAccess.Games.Procent;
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

var app = builder.Build();

// Each game's rules depend on RoomSessionService, which needs to find them by game id — so they
// register themselves here rather than through the container, which would be a cycle.
var gameRules = app.Services.GetRequiredService<GameRules>();
gameRules.Register(app.Services.GetRequiredService<ProcentGameService>());
gameRules.Register(app.Services.GetRequiredService<ImpostorGameService>());

await app.Services.GetRequiredService<DatabaseInitializer>().MigrateAsync();

app.UseCors(DevCorsPolicy);

app.MapGet("/", () => "QuickProcentGame API");

// The landing page's two questions: what can I play, and which game is this code for?
app.MapGet("/api/games", () => GameCatalog.All);
app.MapGet("/api/rooms/{code}", async (string code, RoomSessionService sessions) =>
    await sessions.LookupAsync(code) is { } summary ? Results.Ok(summary) : Results.NotFound());

app.MapHub<ProcentHub>($"/hubs/{GameCatalog.Procent}");
app.MapHub<ImpostorHub>($"/hubs/{GameCatalog.Impostor}");

app.Run();

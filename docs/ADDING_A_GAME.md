# Adding a game

The room layer is shared. A new game does **not** re-implement rooms, seats, resume tokens, the
host, the lobby door, reconnects or broadcasting — it inherits all of that and writes only its own
rules and screens.

**Copy The Impostor, not Quick Procent.** Procent came first and still keeps its state in fields on
the shared `Room`; everything since keeps it in `room.GameState`. The Impostor is the current shape.

## What you get for free

| Concern | Where it lives | You do |
| --- | --- | --- |
| Room codes, create/join/resume/leave/disconnect | `RoomSessionService` | nothing |
| Seats, 32-byte resume tokens, taken-over tabs | `RoomSessionService` | nothing |
| Host assignment and succession | `RoomSessionService` | nothing |
| One-transaction-per-action with a row lock | `RoomSessionService.InRoomAsync` / `AsHost` / `AsHostInLobby` | build your rules on these |
| Per-player broadcast, error/session/left events | `RoomHubBase` | nothing |
| Hub connect, resume, reconnect, expiry (client) | `shared/useRoomConnection.ts` | pass your hub URL |
| The name + create/join screen, and the invited-by-code variant | `shared/JoinScreen.tsx` | pass two callbacks |
| An emoji picker, and grapheme-safe string splitting | `shared/EmojiPicker.tsx`, `shared/graphemes.ts` | use them if your game takes emoji |
| Per-tab seat storage | `shared/session.ts` | pass your own key |
| Landing page, code routing, "you still have a seat" | `src/app/`, `src/games/registry.ts` | one registry entry |
| Abandoned-room cleanup | `StaleRoomCleanup` | nothing |

## The nine steps

Say the game is called **Tug** (`tug`).

### 1. Add it to the catalogue

`server/DataAccess/GameCatalog.cs` — one `GameInfo`. This is what the landing page shows and what
`/api/games` returns. Set `Available: false` while you build it; the card renders disabled.

### 2. Add your tables

A migration in `server/DataAccess/Migrations/` (next number). Rooms and players already exist.
Keep your state in **your own tables**, not new columns on `rooms` — `rooms` carries only what
every game needs (code, game, phase, host, current/total rounds).

> **Dapper gotchas.** A Postgres array read back into a record parameter fails — Dapper sees
> `System.Array`. Select it as `array_to_string(col, ',')` and split (writing arrays is fine).
> And `count(*)` is `bigint`: cast it `count(*)::int` or your `int` property will not bind.

### 3. Write the state class

`server/DataAccess/Games/Tug/TugState.cs` — whatever your game keeps per room. It rides on
`Room.GameState` as an opaque payload; the shared layer never looks inside.

### 4. Write the rules

`server/DataAccess/Games/Tug/TugGameService.cs`, implementing `IGameRules`:

```csharp
public sealed class TugGameService(
    RoomSessionService sessions,
    GameRepository rooms,
    TugRepository repository) : IGameRules
{
    public string GameId => GameCatalog.Tug;

    // Called after every load of a room for this game. Hydrate your own state onto it.
    public async Task LoadStateAsync(NpgsqlConnection c, NpgsqlTransaction t, Room room) =>
        room.GameState = await repository.LoadStateAsync(c, t, room);

    public Task OnJoinedAsync(...) => Task.CompletedTask;        // someone took a seat
    public Task OnPlayerRemovedAsync(...) => Task.CompletedTask; // someone left or was kicked

    // Your own actions, each wrapped in the shared locking plumbing:
    public Task<GameResult> PullAsync(string connectionId, int force) =>
        sessions.InRoomAsync(connectionId, async (c, t, room, me) =>
        {
            if (room.Phase != RoomPhase.Playing) return GameResult.Fail("Not now.");
            // ... mutate, persist, then:
            return GameResult.Success(room);
        });

    public static TugState StateOf(Room room) =>
        room.GameState as TugState ?? throw new InvalidOperationException("No tug state loaded.");
}
```

Return `GameResult.Fail` for anything the player is not allowed to do — the hub turns it into a
`gameError` on that caller only. Never throw for a rule violation.

`LoadStateAsync` must cope with a **brand new room** that has no rows yet: return sensible
defaults, because it runs during `CreateRoom` too.

### 5. Write the per-player view

`server/API/Games/Tug/TugContracts.cs` — DTOs plus a mapper `For(Room room, string connectionId)`.

**This is the security boundary.** It is the one place that decides what a given player may see.
If your game has hidden information, filter it here and nowhere else. The Impostor's mapper is
worth reading: it withholds the prompt from one player for one stage, and withholds who the
impostor is from everybody until the reveal — both in the same function, a few lines apart.

If a number appears both in the scoring and on the reveal screen, put the formula in one static
class that both call (see `ImpostorScoring`), so the two can never drift.

### 6. Write the hub

`server/API/Games/Tug/TugHub.cs`:

```csharp
public sealed class TugHub(RoomSessionService sessions, TugGameService game) : RoomHubBase(sessions)
{
    protected override IGameRules Rules => game;
    protected override object MapState(Room room, string connectionId) => TugStateMapper.For(room, connectionId);

    public async Task Pull(int force) => await Apply(await game.PullAsync(Context.ConnectionId, force));
}
```

### 7. Wire it up

`server/API/Program.cs` — three lines:

```csharp
builder.Services.AddSingleton<TugGameService>();          // with the container
gameRules.Register(app.Services.GetRequiredService<TugGameService>());  // after Build()
app.MapHub<TugHub>($"/hubs/{GameCatalog.Tug}");
```

The registration is separate from the container because each game's rules depend on
`RoomSessionService`, which needs to look them up by game id — wiring that through DI would be a
cycle.

### 8. Build the client

`procentGame/src/games/tug/` — mirror `impostor/`:

- `game/types.ts` — mirrors your DTOs
- `game/session.ts` — `createSessionStore('tug.session')`, its **own** key
- `game/useTugConnection.ts` — wraps `useRoomConnection` with your hub URL and turns `invoke`
  into your typed actions
- `TugApp.tsx` — takes `{ initialCode?: string }`, renders `JoinScreen` or your room screen
- `components/` — your screens

**Give each answer shape the input it deserves.** A free-text box for a number invites "about 7";
for emoji on a desktop it is close to unusable. The Impostor sends the answer *format* alongside
the prompt and switches the control on it — digits-only box, emoji picker, or a row of player
names. Send the format, do not infer it from the wording.

### 9. Register it

`procentGame/src/games/registry.ts` — one entry. The landing page and the router pick it up from
there; nothing else in the shell needs to change.

```ts
{ id: 'tug', path: '/tug', name: 'Tug', tagline: '…', Component: TugApp, getSession: loadTugSession }
```

## Testing

Copy `procentGame/scripts/impostor-smoke.mjs`: it connects real clients to the hub and plays whole
games. Point it at `/hubs/tug`. The checks worth stealing verbatim are the ones that assert **a
player is not sent what they must not see** — those are the ones that catch a bad mapper.

If your game has a random element (The Impostor picks its impostor at random), **run the suite
several times** — different runs take different paths, and a test that assumes "the host is not the
impostor" will pass four times out of five.

`scripts/live-check.mjs` is game-agnostic apart from its hub path, and is the fastest way to prove
broadcasts reach other players on a deployment.

## Things that will bite you

- **A code belongs to one game.** Joining a Procent code through the Tug hub is refused, and vice
  versa. That is deliberate; do not work around it.
- **One API machine only.** SignalR broadcasts do not cross processes. Scaling out needs a Redis
  backplane first — see the README.
- **`sessionStorage`, not `localStorage`**, for the resume token: a tab is a player. Use a distinct
  key per game.
- **The catalogue is the source of truth for availability**; the client registry is only how to
  render it. A game in the registry but not the catalogue shows as unavailable when the API is
  reachable.
- **Restart the Vite dev server** after moving files around. Its module graph goes stale and you
  get a blank page with a confusing "does not provide an export named …" in the console.

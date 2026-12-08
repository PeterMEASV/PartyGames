# Friendship Games

A small platform for party games that a group joins with a four-letter code. The landing page
lists what is on offer; each game owns its own screens, rules and hub, on top of a shared room
layer that handles codes, seats, resume tokens, hosts and reconnects once for everybody.

**Two games so far: Quick Procent and The Impostor.** Adding another is a documented recipe —
see [docs/ADDING_A_GAME.md](docs/ADDING_A_GAME.md).

## The Impostor

A bluffing game for 3–12 people. Everyone in the room is asked the same question — *who is most
likely to*, *how many*, *three emoji for* — except **one player, picked fresh at random each
round**, who never sees it. They are told only what shape the answer takes ("a number", "three
emoji") and have to write something that does not give them away.

All the answers go up at once, with names. The question is revealed to everyone at that point, the
impostor included, so they can argue their corner. Then everyone votes, the impostor included.

**Scoring.** An innocent who points at the impostor scores 100 — even if the room outvotes them.
The impostor scores 100 for surviving the vote, plus 25 for every innocent who pointed elsewhere.
They are caught only if they are the *unique* top vote: a tie means the room never settled, and
they walk.

The role is drawn at random every round with no memory, so the same person can get it twice in a
row. That is deliberate — rotating "whoever has not had it yet" would let the room work out the
answer by elimination near the end of a game.

Six prompt packs (Most likely to, By the numbers, Emoji, Confessions, Favourites, and an adult
**Unhinged** set that is off by default), all host-switchable, same as Procent's.

Each prompt declares the *shape* of its answer, and the input follows: a digits-only box for "how
many", a picker for "three emoji" (emoji are miserable to type on a desktop), and a row of player
names for "who is most likely to". The impostor gets the same control as everyone else — it is
driven by the format they are told, not by the question they cannot see.

Text and number prompts also declare a **subject**, and that is what the impostor is shown: "a
food", "a number of hours", "an age in years". Enough to be in the right ballpark — otherwise they
answer a food question with a film, or say 400 when everyone else says 6 — but never a paraphrase
of the question itself.

## Quick Procent

A party guessing game for 2–12 people. Each round gets a spectrum — *"How cozy is this game?"*, where
0 is very cozy and 100 is pure rage bait. The server rolls a secret number on that spectrum and shows
it to the **clue giver** only. They reply with a single keyword ("Stardew Valley"). Everyone else,
who never saw the number, guesses where on the spectrum that keyword sits. Points scale with how
close the guess lands.

### Two ways to play

**Free-for-all.** Everyone in one group. One clue giver, everyone else guesses, and the clue giver
rotates by seat each round. Guessers earn points for their own guess; the clue giver earns the
*average* of what their guessers earned — a clue that lands for everyone pays as well as guessing
it yourself. At the end: a leaderboard with each player's score and their single best guess.

**Teams.** Pairs compete. Every round, every team gets the *same* theme and the *same* secret
number, so it's a fair fight. Within each team one player gives the clue and the other guesses,
alternating each round. Clues stay private to the team while the round is live; at the reveal
everyone sees every team's clue and guess. Needs an even number of players, at least four.

The **host** (whoever created the room) picks the mode and the number of rounds, chooses which
**question packs** are in the draw — nine of them, each switchable on its own; everything is on by
default except **Unhinged**, the adult set (sex, drinking, bad decisions), and at least one pack
must stay on — then starts the game, advances between rounds, and can remove people from the
lobby. Every spectrum shows which pack it came from. If the host leaves, the lowest seat
inherits. Teams are formed by seat order; the host can shuffle them and anyone can move themselves
into a team with an open seat.

## Running it

### The database

State lives in Postgres (a Neon instance during development). The connection string is **not** in
the repo — it is read from configuration under `ConnectionStrings:GameDb`. Set it once per machine
with user secrets:

```bash
dotnet user-secrets set "ConnectionStrings:GameDb" "Host=...;Database=...;Username=...;Password=...;SSL Mode=Require" --project server/API
```

Or export `ConnectionStrings__GameDb` in the environment instead. The API refuses to start without
one. Schema migrations in `server/DataAccess/Migrations/` are applied automatically on startup, once
each, tracked in a `schema_migrations` table — add the next numbered `.sql` file to change the
schema.

### The two processes

```bash
dotnet run --project server/API --launch-profile http
```

```bash
npm --prefix procentGame run dev
```

Open http://localhost:5173 and pick a game. One player creates a room and reads out the four-letter
code; the rest just type the code on the landing page — it is looked up (`GET /api/rooms/{code}`),
they are taken to the right game, and shown a screen that only offers to join *that* room. A tab is
a player, so two tabs in the same browser are two players.

To try it alone, fill the room with bots that play whatever the round asks of them:

```bash
node procentGame/scripts/bots.mjs <ROOM CODE> 3
```

The client talks to `http://localhost:5161` by default. Point it elsewhere with `VITE_API_URL`.

## Deploying to Fly.io

Two apps, one per directory. Each has a `Dockerfile` and a `fly.toml`. App names are global on
Fly, so first change `app` in both `fly.toml` files to names nobody has taken, then keep the two
in step: `server/fly.toml` names the client's origin under `AllowedClientOrigins__0`, and
`procentGame/fly.toml` names the API under `[build.args] VITE_API_URL`.

**API** — from `server/`:

```bash
fly launch --copy-config --no-deploy
```

```bash
fly secrets set ConnectionStrings__GameDb="Host=...;Database=...;Username=...;Password=...;SSL Mode=Require"
```

```bash
fly deploy
```

**Client** — from `procentGame/`:

```bash
fly launch --copy-config --no-deploy
```

```bash
fly deploy
```

What the configs decide for you: both listen on 8080 with TLS terminated by Fly; region `lhr`
to sit next to a Neon database in `eu-west-2`; the API keeps one machine always running because
SignalR holds a socket per player; the client is static files behind nginx and can scale to zero.

**Do not scale the API past one machine** without adding a SignalR backplane (Redis) — players
in the same room must land on the same process. Everything else already lives in Postgres.

`fly launch` creates **two** machines by default, and the count is not something `fly.toml` can
pin. The symptom is unmistakable: the game only updates when you reload the page (a reload
re-reads Postgres; live broadcasts never cross machines). After launching the API, run:

```bash
fly scale count 1 -a friendship-game-server
```

The client also connects with `skipNegotiation` over WebSockets only, so a single connection can
never be split between two servers by a load balancer.

To confirm broadcasts work on a deployment (thirty seconds, no browser):

```bash
node procentGame/scripts/live-check.mjs https://friendship-game-server.fly.dev
```

Build the images locally the same way Fly does:

```bash
docker build -t quick-procent-api server
```

```bash
docker build -t quick-procent --build-arg VITE_API_URL=http://localhost:8080 procentGame
```

## Quick Procent: how a round flows

The room is in one of `Lobby`, `Playing`, `Reveal`, `Finished`. Within `Playing`, what each player
sees depends on their group:

| You are… | …and | You see |
| --- | --- | --- |
| the clue giver | haven't sent a clue | theme + **the secret number**, a clue box |
| the clue giver | have sent it | theme + number + your clue, how many guesses are in |
| a guesser | your group's clue isn't in | theme only |
| a guesser | the clue is in | theme + clue + a slider |
| a guesser | you've locked in | your guess, how many are still to come |

Once every group's clue is in and every guesser has guessed, the round reveals: the value, every
group's clue, every guess with its distance and points. The host moves to the next round. After
the last one, the leaderboard. While someone is away the round waits for them; the host can **skip**
whoever is missing (an absent guesser scores nothing that round; a group whose absent giver never
sent a clue sits it out).

## Quick Procent: scoring

Distance `d` between guess and answer, in
[`server/DataAccess/Scoring.cs`](server/DataAccess/Scoring.cs):

```
points = max( 100 × (1 − d/50)² ,  50 − d )     for d < 50;  0 otherwise
```

The quadratic makes nailing it worth far more than being close; the linear floor guarantees every
single point closer is worth strictly more, right out to 49. Some values:

| Off by | 0 | 1 | 2 | 5 | 10 | 20 | 30 | 40 | 49 | 50+ |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Points | 100 | 96 | 92 | 81 | 64 | 36 | 20 | 10 | 1 | 0 |

The reveal also shows a verdict — Bullseye, Nailed it, Close… — which is flavour; the points come
from the curve.

**Catch-up.** When a round starts, anyone who is 100+ points behind a strict majority of the
*other* players (teams, in Teams mode) gets **×1.5** on whatever they earn that round — their
guess, or their clue-giver average. It is decided from the standings at that moment and fixed for
the round, and it shows as a ×1.5 mark next to them so nobody wonders where 150 came from. One
runaway leader does not trigger it; the field pulling away does.

## Layout

Shared platform code and per-game code are kept apart, so a second game is additive:

```
docs/ADDING_A_GAME.md       The recipe: what a new game writes vs. inherits
procentGame/                Vite + React 19 + TypeScript client
  src/App.tsx               The shell's router: landing page + one route per game
  src/app/                  Landing page and the two REST calls it makes
  src/games/registry.ts     Game id → route, copy and component
  src/games/procent/        Quick Procent: its hub hook, types, session and screens
  src/games/impostor/       The Impostor: the same shape
  src/shared/               Any game can use these: the hub connection, the seat store,
                            the join screen, Count, Burst
  scripts/smoke.mjs         End-to-end: Quick Procent, free-for-all and teams
  scripts/impostor-smoke.mjs End-to-end: The Impostor, including what each player may see
  scripts/restart-check.mjs End-to-end: a game survives the API being killed
  scripts/bots.mjs          Bots that fill a room so one person can play
  scripts/live-check.mjs    Two clients: is a join pushed live? (catches the multi-machine trap)
  Dockerfile, nginx.conf    Static build served by nginx on 8080
  fly.toml                  Fly app for the client
server/
  Dockerfile, fly.toml      Published API on 8080; Fly app for the API
  API/
    Hubs/RoomHubBase.cs     Shared hub: join, resume, leave, disconnect, broadcast
    Games/Procent/          Quick Procent's hub and its per-player DTOs + mapper
    Games/Impostor/         The Impostor's hub and its per-player DTOs + mapper
    StaleRoomCleanup.cs     Sweeps rooms nobody came back to
    Program.cs              Wiring, /api/games, /api/rooms/{code}, one MapHub per game
  DataAccess/
    GameCatalog.cs          The list of games the server hosts
    Rooms/                  RoomSessionService (shared room layer), IGameRules, GameRules
    Games/Procent/          Quick Procent's rules
    Games/Impostor/         The Impostor's rules, prompts and scoring
    GameRepository.cs       Every SQL statement
    Scoring.cs              The curve
    Migrations/             Numbered schema files, applied on startup
```

### The seam

Shared, once, for every game: room codes, seats, 32-byte resume tokens, host assignment and
succession, the lobby door, disconnect handling, per-player broadcast, and the
one-transaction-with-a-row-lock plumbing that every rule runs inside.

Per game: its settings and state, its rules, its per-player view (the mapper — **the one place
that decides what a player may see**), its hub methods, and its screens. A game plugs into the
shared layer through `IGameRules` — three hooks: hydrate your state onto a loaded room, on join,
on player removed — and builds its actions on `RoomSessionService.InRoomAsync` / `AsHost` /
`AsHostInLobby`. Its own state rides on `Room.GameState`, which the shared layer treats as opaque.

A room belongs to exactly one game (`rooms.game`), each game's hub is at `/hubs/{id}`, and a code
from one game cannot be joined through another's hub.

### The data model

`rooms` hold the mode, round budget and host. `players` sit in a room with a seat, a score and,
in Teams, a `team_id`. Each `round` has one theme and one value. A `clue` row exists per group per
round from the moment the round starts — it records who the giver is, then later the clue itself
and what the giver earned (`team_id` is null in free-for-all). A `guess` row per guesser per round
carries the guess and its points; a null guess is a skipped absent player.

### Keeping the number secret

The value is generated server-side and stored on the `rounds` row. `RoomStateMapper.For` builds a
**separate payload per player** and is the single place that decides whether `secretValue` is
populated — clue givers always, everyone else only once revealed — and, in Teams, which clue you
can see (your own group's, until the reveal). The guesser's client never receives either.

### Keeping your seat

Creating or joining a room mints a 32-byte token, stored on the `players` row and sent only to that
player over their own connection. The browser keeps it in `sessionStorage` and presents it via
`Resume` on every fresh socket, so a reload, a dropped connection or a server restart all put you
back in the same seat. A second tab is a second player. If the same token turns up on two
connections, the newest wins and the older one is told (`takenOver`). Only **Leave room** (or being
removed by the host) gives the seat up, which deletes the token.

### Verifying all of that

Against a running API:

```bash
node procentGame/scripts/smoke.mjs
```

```bash
node procentGame/scripts/impostor-smoke.mjs
```

The Impostor picks its impostor at random, so run its suite a few times — different runs take
different paths through the rules.

And to prove nothing lives in server memory — run `setup`, kill and restart the API, then `verify`:

```bash
node procentGame/scripts/restart-check.mjs setup
```

## Known limits

Rooms cap at 12 players and 30 rounds. Teams are pairs only. The clue giver in free-for-all is
chosen by seat order, so if the round count isn't a multiple of the player count some people give
one more clue than others (the lobby says so). Abandoned rooms are swept after 12 hours.

The theme catalogue (about 130 spectra in
[`server/DataAccess/Themes.cs`](server/DataAccess/Themes.cs)) is compiled in rather than stored
in the database. A room never repeats a theme until it has played every one, so a 30-round game
is always 30 different spectra.
